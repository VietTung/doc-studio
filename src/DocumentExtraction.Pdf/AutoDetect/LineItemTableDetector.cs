using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Regions;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// How much evidence backs a detected table. These are labels over the evidence, not accuracy figures:
    /// <list type="bullet">
    /// <item><c>High</c>: at least 80% of the rows that could be checked by arithmetic pass, and at least one passing
    /// row has a quantity other than 1. (With quantity 1 the unit price equals the line total, so the row would also
    /// pass with those two columns swapped.)</item>
    /// <item><c>Medium</c>: a header with core fields and item rows, but the arithmetic couldn't be checked, mostly
    /// fails, or passes only on quantity-1 rows.</item>
    /// <item><c>Low</c>: a header with core fields, and no item rows under it.</item>
    /// </list>
    /// </summary>
    public enum DetectionConfidence { None, Low, Medium, High }

    /// <summary>How a table's line items are printed.</summary>
    public enum TableLayout
    {
        /// <summary>Field names across the top, one row per item.</summary>
        Horizontal,
        /// <summary>Field names down the left, one column per item (<see cref="TransposedTableDetector"/>).</summary>
        Transposed,
        /// <summary>A description and an amount per item, with the quantity and rate inside the description or not at all
        /// (<see cref="ServiceBlockDetector"/>).</summary>
        ServiceBlock,
    }

    /// <summary>One column of a detected line-items table. X and Right are PDF points (bottom-left origin).</summary>
    /// <param name="Header">The header text as printed, lines of a two-line header joined with a space.</param>
    /// <param name="Field">The line-item field this column was assigned to, or null when none fits.</param>
    /// <param name="Score">Keyword match strength × how well the column's values fit the field (0–1).</param>
    /// <param name="Contested">Other fields that also matched this column, strongest first.</param>
    /// <param name="HasValues">False when no item row has anything in this column, so there is nothing to extract from it.</param>
    public sealed record DetectedColumn(int Index, string Header, FieldSpec? Field, double Score, float X, float Right, IReadOnlyList<string> Contested, bool HasValues);

    /// <summary>
    /// A line-items table found on a page. Regions are PDF points, bottom-left origin, Y = bottom edge.
    /// </summary>
    /// <param name="HeaderRegion">The header row (both lines of a two-line header).</param>
    /// <param name="TableRegion">The item rows: from just under the header down to the last item row.</param>
    /// <param name="Rows">The item rows' text per column, top to bottom. Index matches <see cref="Columns"/>.</param>
    /// <param name="CheckableRows">Rows where quantity, unit price and line total all parsed as numbers.</param>
    /// <param name="PassedRows">Checkable rows where quantity × unit price gives the line total (allowing GST and discount).</param>
    /// <param name="StrongPassedRows">Passed rows whose quantity isn't 1, so the pass also confirms which column is the price and which the total.</param>
    /// <param name="Source">Where the header's cell boundaries came from: <c>geometry</c> or <c>pdfoxide-table</c>.</param>
    public sealed record DetectedTable(
        int PageIndex,
        RectangleF HeaderRegion,
        RectangleF TableRegion,
        IReadOnlyList<DetectedColumn> Columns,
        IReadOnlyList<IReadOnlyList<string>> Rows,
        int CheckableRows,
        int PassedRows,
        int StrongPassedRows,
        DetectionConfidence Confidence,
        string Source,
        IReadOnlyList<string> Warnings)
    {
        /// <summary>Only a horizontal table can become a template; the detector's own rows are used for the others.</summary>
        public TableLayout Layout { get; init; } = TableLayout.Horizontal;

        public DetectedColumn? ColumnFor(string fieldName) =>
            Columns.FirstOrDefault(c => c.Field != null && string.Equals(c.Field.Name, fieldName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Finds the invoice line-items table on a page and maps its columns to line-item fields.
    ///
    /// <para><b>Method.</b></para>
    /// <list type="number">
    /// <item>Group the page's words into rows, and each row's words into cells (a gap wider than a word space starts a new cell).</item>
    /// <item>Treat every row, and every row merged with the row right under it (two-line headers), as a header candidate.</item>
    /// <item>Lay the rows below a candidate into its columns. Grade every column against every field in
    /// <see cref="FieldSpecCatalog.LineItemFields"/>: keyword match on the header × how well the column's values fit
    /// the field (<see cref="FieldGrader"/>). Assign one field per column, strongest pairing first. The value check is
    /// what stops a <c>UNIT</c> column holding <c>KG</c> from being taken as the unit price.</item>
    /// <item>Keep candidates with a description or code column plus two of quantity, unit price and line total.</item>
    /// <item>Check <c>quantity × unit price = line total</c> on the rows, allowing GST-inclusive totals and discounts.
    /// The candidate with the most passing rows wins.</item>
    /// </list>
    ///
    /// <para>PdfOxide's own table detection is not the base: on the sample corpus it found a usable header on 7%
    /// of files, against 79% for this method. Its tables are used only as extra header candidates.</para>
    /// </summary>
    public static class LineItemTableDetector
    {
        // ── Geometry constants ────────────────────────────────────────────────────────────────────
        // Words within this many points of each other in Y are one row. Same value as PdfTextReader's region rows.
        private const float RowTolerance = 3f;
        // A gap wider than this fraction of the font size starts a new cell. A word space is about 0.25–0.3 em.
        private const float CellGapEm = 0.6f;
        // A second header line must start within this many font heights under the first.
        private const float HeaderLineSpacing = 2.2f;
        // Stop the table after this many consecutive rows that carry no item numbers (continuation lines are allowed).
        private const int MaxNonItemRows = 3;
        // A vertical gap of this many usual row spacings (and font heights) ends the table.
        // Not tuned: 3 is the first whole number above a double-spaced row with a wrapped line between.
        private const float TableGapPitches = 3f;
        // Rows used to judge how well a column's values fit a field.
        private const int SampleRows = 8;
        // Australian GST, for totals printed tax-inclusive next to tax-exclusive prices.
        private const double DefaultTaxRate = 0.10;

        // Catalog keywords that are wrong for a printed column header. The Quantity list carries cost and price
        // names from a legacy JSON layout; on a PDF a "Base Cost" column is a price.
        private static readonly Dictionary<string, string[]> BlockedKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Quantity"] = new[] { "base_price", "baseprice", "base_cost", "basecost", "cost", "base_amount", "baseamount", "base_value", "basevalue" },
        };

        // Header wordings seen on PDFs that the catalog doesn't list. Each entry is backed by the corpus replay.
        // Counts are from the 2026-10-13 replay of the whole sample corpus: suppliers whose tables lacked a core field
        // and printed this header unmapped. Only wordings at three or more suppliers with one clear meaning are listed.
        // Left out on purpose: "ordered" (6 suppliers; not the delivered quantity) and "excl. gst." (3; price or total).
        private static readonly Dictionary<string, string[]> ExtraKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            // Service and utility bills (2027-01-01, from synthetic documents): hours x rate, usage x tariff.
            ["Quantity"] = new[] { "supplied", "hours", "hrs", "kwh", "usage", "consumption" }, // "supplied": 9 suppliers
            ["LineTotal"] = new[] { "value", "ext._price", "ext_price" },     // 8 and 3 suppliers
            ["UnitPrice"] = new[] { "base_cost", "basecost", "hourly_rate", "daily_rate", "tariff" }, // "base_cost": 3 suppliers; a Quantity keyword in the catalog
            ["Description"] = new[] { "service", "particulars", "activity" },
            ["Measurement"] = new[] { "measure" },                            // 7 suppliers
        };

        /// <summary>
        /// The catalog's line-item fields, with the keyword adjustments above, which apply to headers printed on a PDF
        /// only. The catalog itself is shared with the JSON mappers and is not changed. (Declared after the two
        /// dictionaries it reads: static fields initialise in source order.)
        /// </summary>
        private static readonly IReadOnlyList<FieldSpec> Fields = BuildFields();

        private static IReadOnlyList<FieldSpec> BuildFields() =>
            FieldSpecCatalog.LineItemFields.Select(field =>
            {
                bool blocked = BlockedKeywords.TryGetValue(field.Name, out var block);
                bool extra = ExtraKeywords.TryGetValue(field.Name, out var add);
                var regional = RegionPackRegistry.Countries.SelectMany(p => p.Words?.Columns.GetValueOrDefault(field.Name) ?? Array.Empty<string>()).ToList();
                if (!blocked && !extra && regional.Count == 0) return field;
                var keywords = field.Keywords.Where(k => !blocked || !block!.Contains(k, StringComparer.OrdinalIgnoreCase)).Concat(regional).ToList();
                if (extra) keywords.AddRange(add!.Where(k => !keywords.Contains(k, StringComparer.OrdinalIgnoreCase)));
                return field.WithKeywords(keywords);
            }).ToList();

        private static readonly FieldSpec? DescriptionField = Fields.FirstOrDefault(f => f.Name == "Description");

        private static readonly HashSet<string> QuantityFields = new(StringComparer.OrdinalIgnoreCase) { "Quantity" };
        private static readonly HashSet<string> PriceFields = new(StringComparer.OrdinalIgnoreCase) { "UnitPrice", "UnitPriceExcludingGst", "UnitPriceIncludingGst" };
        private static readonly HashSet<string> TotalFields = new(StringComparer.OrdinalIgnoreCase) { "LineTotal", "LineTotalExcludingGst", "LineTotalIncludingGst" };
        private static readonly HashSet<string> IdentityFields = new(StringComparer.OrdinalIgnoreCase) { "Description", "ProductCode" };

        // A row starting with one of these, and with few cells, is the summary block under the table.
        private static readonly string[] FooterStarts = new[]
        {
            "total", "sub total", "subtotal", "sub-total", "invoice total", "balance", "amount due", "gst total", "nett total", "net total",
        }.Concat(RegionPackRegistry.Countries.SelectMany(p => p.Words?.TableEnds ?? Array.Empty<string>())).ToArray();

        private static readonly Regex PlainNumber = new(@"^[\$\(\-]?\d[\d,\.]*\)?\s?%?$", RegexOptions.Compiled);
        private static readonly Regex NumberToken = new(@"\(?-?\$?\s?\d[\d,]*\.?\d*\)?-?", RegexOptions.Compiled);

        // Words is set on cells built from page words; null on single words and on merged cells.
        internal sealed record Cell(string Text, float X, float Right, IReadOnlyList<Cell>? Words = null);
        internal sealed record Row(float Y, float Top, float FontSize, List<Cell> Cells);

        /// <summary>
        /// The best line-items table on the page, or null when there is none. The other layouts are tried only when the
        /// horizontal one isn't confirmed by its own arithmetic, and a transposed one has to check out on more items.
        /// </summary>
        public static DetectedTable? Detect(IPdfTextReader reader, int pageIndex)
        {
            var rows = BuildRows(reader.ExtractWordInfos(pageIndex));
            if (rows.Count < 2) return null;

            var horizontal = DetectHorizontal(reader, pageIndex, rows);
            if (horizontal is { Confidence: DetectionConfidence.High }) return horizontal;
            var transposed = TransposedTableDetector.Detect(rows, pageIndex);
            if (transposed != null && transposed.PassedRows > (horizontal?.PassedRows ?? 0)) return transposed;
            if (horizontal is { Rows.Count: > 0 }) return horizontal;
            return ServiceBlockDetector.Detect(rows, pageIndex) ?? horizontal;
        }

        private static DetectedTable? DetectHorizontal(IPdfTextReader reader, int pageIndex, List<Row> rows)
        {
            Candidate? best = null;
            bool wholeAmounts = EastAsianText.HasWholeAmounts(rows);
            void Consider(List<Cell> header, int headerRow, int headerRows, string source)
            {
                var c = Evaluate(rows, header, headerRow, headerRows, source, wholeAmounts);
                if (c != null && (best == null || c.Rank > best.Rank)) best = c;
            }

            for (int i = 0; i < rows.Count - 1; i++)
            {
                // Headers printed closer together than a cell gap ("Quantity Unit Price") arrive as one cell.
                // Also try the row with such cells cut where their words form separate keywords.
                var cut = CutAtKeywords(rows[i].Cells);
                if (LooksLikeHeader(rows[i].Cells)) Consider(rows[i].Cells, i, 1, "geometry");
                if (cut != null && LooksLikeHeader(cut)) Consider(cut, i, 1, "geometry");

                var merged = MergeTwoLineHeader(rows[i], rows[i + 1]);
                if (merged == null || i + 2 >= rows.Count) continue;
                var mergedCut = CutAtKeywords(merged);
                if (LooksLikeHeader(merged)) Consider(merged, i, 2, "geometry");
                if (mergedCut != null && LooksLikeHeader(mergedCut)) Consider(mergedCut, i, 2, "geometry");
            }

            // Second opinion on cell boundaries: header rows of PdfOxide's own tables, located back on the page.
            foreach (var (header, rowIndex) in PdfOxideHeaderCandidates(reader, pageIndex, rows))
                Consider(header, rowIndex, 1, "pdfoxide-table");

            return best?.ToTable(pageIndex);
        }

        // ── Rows and cells ────────────────────────────────────────────────────────────────────────

        internal static List<Row> BuildRows(IReadOnlyList<PdfWordInfo> words)
        {
            var rows = new List<(float Y, List<PdfWordInfo> Words)>();
            foreach (var w in words.Where(w => w.Rotation == 0f && !string.IsNullOrWhiteSpace(w.Text)).SelectMany(EastAsianText.Normalise)
                                   .OrderByDescending(w => w.Y).ThenBy(w => w.X))
            {
                if (rows.Count > 0 && Math.Abs(rows[^1].Y - w.Y) <= RowTolerance) rows[^1].Words.Add(w);
                else rows.Add((w.Y, new List<PdfWordInfo> { w }));
            }
            return rows.Select(r => new Row(
                r.Words.Min(w => w.Y),
                r.Words.Max(w => w.Y + w.H),
                r.Words.Max(FontSizeOf),
                EastAsianText.JoinSpacedOut(BuildCells(r.Words), r.Words.Max(FontSizeOf)))).ToList();
        }

        private static float FontSizeOf(PdfWordInfo w) => w.FontSize > 0f ? w.FontSize : Math.Max(w.H, 6f);

        private static List<Cell> BuildCells(List<PdfWordInfo> rowWords)
        {
            var cells = new List<Cell>();
            var text = new StringBuilder();
            var parts = new List<Cell>();
            float x = 0f, right = 0f;
            void Flush()
            {
                if (text.Length == 0) return;
                cells.Add(new Cell(text.ToString(), x, right, parts.ToArray()));
                text.Clear();
                parts.Clear();
            }
            foreach (var w in rowWords.OrderBy(w => w.X))
            {
                if (text.Length > 0 && w.X - right > CellGapEm * FontSizeOf(w)) Flush();
                if (text.Length == 0) { x = w.X; right = w.X + w.W; }
                else { text.Append(' '); right = Math.Max(right, w.X + w.W); }
                text.Append(w.Text);
                parts.Add(new Cell(w.Text, w.X, w.X + w.W));
            }
            Flush();
            return cells;
        }

        /// <summary>
        /// A header printed on two lines ("Unit" over "Price"): cells of the lower line join the upper cell they sit
        /// under, and lower cells with nothing above them become columns of their own. Null when the rows aren't
        /// close enough to be one header.
        /// </summary>
        private static List<Cell>? MergeTwoLineHeader(Row upper, Row lower)
        {
            if (upper.Y - lower.Y > HeaderLineSpacing * upper.FontSize) return null;
            // A header line holds words. Two or more plain numbers on the lower line make it a data row.
            if (lower.Cells.Count(c => PlainNumber.IsMatch(c.Text)) >= 2) return null;
            var merged = upper.Cells.ToList();
            foreach (var c in lower.Cells)
            {
                int k = merged.FindIndex(m => c.X < m.Right && c.Right > m.X);
                if (k < 0) { merged.Add(c); continue; }
                // Keep the words (upper line first), so a merged cell can still be cut at keywords.
                var words = (merged[k].Words ?? new[] { merged[k] }).Concat(c.Words ?? new[] { c }).ToArray();
                merged[k] = new Cell(merged[k].Text + " " + c.Text, Math.Min(merged[k].X, c.X), Math.Max(merged[k].Right, c.Right), words);
            }
            return merged.OrderBy(c => c.X).ToList();
        }

        /// <summary>
        /// Cuts header cells whose words form two or more separate keywords: "Quantity Unit Price" becomes "Quantity"
        /// and "Unit Price". A cell that is a keyword as a whole ("Item Description") is left alone, and words that
        /// match nothing stay with the keyword before them ("Disc %"). Null when no cell changes.
        /// </summary>
        private static List<Cell>? CutAtKeywords(List<Cell> cells)
        {
            var result = new List<Cell>();
            bool changed = false;
            foreach (var cell in cells)
            {
                var parts = KeywordParts(cell);
                if (parts == null) { result.Add(cell); continue; }
                result.AddRange(parts);
                changed = true;
            }
            return changed ? result.OrderBy(c => c.X).ToList() : null;
        }

        // The cell cut into its keywords, or null when it doesn't hold at least two.
        private static List<Cell>? KeywordParts(Cell cell)
        {
            var words = cell.Words;
            if (words == null || words.Count < 2 || IsExactKeyword(cell.Text)) return null;

            // Longest keyword first at each word; a word matching nothing joins the segment before it.
            var segments = new List<(int Start, int End, bool Keyword)>();
            for (int i = 0; i < words.Count;)
            {
                int take = 0;
                for (int len = Math.Min(4, words.Count - i); len >= 1 && take == 0; len--)
                    if (IsExactKeyword(string.Join(" ", words.Skip(i).Take(len).Select(w => w.Text)))) take = len;
                if (take > 0) { segments.Add((i, i + take, true)); i += take; }
                else if (segments.Count > 0) { segments[^1] = (segments[^1].Start, i + 1, segments[^1].Keyword); i++; }
                else { segments.Add((i, i + 1, false)); i++; }
            }
            if (segments.Count(x => x.Keyword) < 2) return null;

            return segments.Select(seg =>
            {
                var part = words.Skip(seg.Start).Take(seg.End - seg.Start).ToList();
                // Min and max, not first and last: in a two-line cell the words aren't in X order.
                return new Cell(string.Join(" ", part.Select(w => w.Text)), part.Min(w => w.X), part.Max(w => w.Right), part);
            }).ToList();
        }

        private static bool IsExactKeyword(string header)
        {
            foreach (var variant in HeaderVariants(header))
                foreach (var field in Fields)
                    if (ColumnMatcher.Match(field, variant).Strength == ColumnMatchStrength.Exact) return true;
            return false;
        }

        // Cheap gate before the full evaluation: at least three cells that match some line-item keyword.
        private static bool LooksLikeHeader(List<Cell> cells)
        {
            if (cells.Count < 3) return false;
            int hits = 0;
            foreach (var cell in cells)
                if (BestKeywordScore(cell.Text) > 0 && ++hits >= 3) return true;
            return false;
        }

        private static double BestKeywordScore(string header)
        {
            double best = 0;
            foreach (var variant in HeaderVariants(header))
                foreach (var field in Fields)
                    best = Math.Max(best, ColumnMatcher.Match(field, variant).Score);
            return best;
        }

        /// <summary>
        /// A printed header in the catalog's keyword style: lower case, spaces as underscores. Also tried without
        /// surrounding punctuation ("Qty." → "qty") and without dots ("G.S.T." → "gst").
        /// </summary>
        internal static IReadOnlyList<string> HeaderVariants(string header)
        {
            string v1 = Regex.Replace(EastAsianText.Squash(header.Trim()).ToLowerInvariant(), @"\s+", "_");
            if (v1.Length == 0 || v1.Length > 48) return Array.Empty<string>();
            var variants = new List<string> { v1 };
            string v2 = v1.Trim('.', ':', '*', '#', '_', '-', '(', ')');
            if (v2.Length > 0 && !variants.Contains(v2)) variants.Add(v2);
            string v3 = v2.Replace(".", string.Empty);
            if (v3.Length > 0 && !variants.Contains(v3)) variants.Add(v3);
            return variants;
        }

        // ── Evaluating one header candidate ───────────────────────────────────────────────────────

        private sealed class Candidate
        {
            public required List<Cell> Header;
            public required Row HeaderTop, HeaderBottom;
            public required FieldSpec?[] Fields;
            public required double[] Scores;
            public required List<string>[] Contested;
            public required List<(Row Row, string[] Texts, List<Cell>[] Cells)> ItemRows;
            public required int Checkable, Passed, StrongPassed;
            public required string Source;
            public required List<string> Warnings;
            public double Rank;

            public DetectedTable ToTable(int pageIndex)
            {
                var bands = ColumnBands(Header, ItemRows.Select(r => r.Cells).ToList());
                var columns = new List<DetectedColumn>();
                for (int c = 0; c < Header.Count; c++)
                {
                    int column = c;
                    columns.Add(new DetectedColumn(c, Header[c].Text, Fields[c], Scores[c], bands[c].X, bands[c].Right, Contested[c],
                        ItemRows.Any(r => r.Texts[column].Length > 0)));
                }

                float left = bands[0].X, right = bands[^1].Right;
                var headerRegion = RectangleF.FromLTRB(left, HeaderBottom.Y, right, HeaderTop.Top);
                // Item rows only: the top edge sits just under the header so header words don't overlap it.
                float top = HeaderBottom.Y - 0.5f;
                float bottom = ItemRows.Count > 0 ? ItemRows[^1].Row.Y - 1f : top;
                var tableRegion = RectangleF.FromLTRB(left, bottom, right, top);

                var confidence =
                    StrongPassed >= 1 && Passed >= 0.8 * Checkable ? DetectionConfidence.High
                    : ItemRows.Count > 0 ? DetectionConfidence.Medium
                    : DetectionConfidence.Low;

                return new DetectedTable(pageIndex, headerRegion, tableRegion, columns,
                    ItemRows.Select(r => (IReadOnlyList<string>)r.Texts).ToList(), Checkable, Passed, StrongPassed, confidence, Source, Warnings);
            }
        }

        private static Candidate? Evaluate(List<Row> rows, List<Cell> header, int headerRow, int headerRows, string source, bool wholeAmounts)
        {
            int n = header.Count;
            int bodyStart = headerRow + headerRows;

            // Lay the rows below into the header's columns, down to the summary block.
            var body = new List<(Row Row, string[] Texts, List<Cell>[] Cells)>();
            for (int r = bodyStart; r < rows.Count; r++)
            {
                if (IsFooter(rows[r], n)) break;
                var cells = LayOut(rows[r], header);
                body.Add((rows[r], Texts(cells), cells));
            }

            // Sample values per column, from the first rows that fill a fair share of the columns.
            int minFilled = Math.Max(2, n / 2);
            var sampleRows = body.Where(b => b.Texts.Count(t => t.Length > 0) >= minFilled).Take(SampleRows).ToList();

            var grades = GradeColumns(header, sampleRows.Select(s => s.Texts).ToList(), wholeAmounts);
            var (fields, scores, contested) = AssignFields(grades, n, pinned: null);
            // Several columns can pass for the quantity, the price or the total ("Base Cost" and "LUC Ex GST" are both
            // prices). Let the rows decide: keep the trio under which the most rows multiply out.
            var pinned = BestTrioByArithmetic(grades, body.Select(b => b.Texts).ToList(), fields);
            if (pinned != null) (fields, scores, contested) = AssignFields(grades, n, pinned);

            var names = fields.Where(f => f != null).Select(f => f!.Name).ToList();
            if (names.Count < 3 || !HasCoreFields(names)) return null;

            int qty = IndexOf(fields, QuantityFields), price = IndexOf(fields, PriceFields), total = IndexOf(fields, TotalFields);
            int discount = Array.FindIndex(fields, f => f != null && f.Name == "Discount");

            // Item rows: rows carrying a number in a quantity, price or total column. The table ends at the last one
            // before a run of rows without any (free text under the table, a second table, the page footer).
            var numeric = new[] { qty, price, total }.Where(i => i >= 0).ToArray();
            var itemRows = new List<(Row Row, string[] Texts, List<Cell>[] Cells)>();
            //
            // Two more things end it, because text under the table often has a number in one of those columns
            // ("Sub Total (Ex GST) 217.01", "orders under $250. GST 0.00") and would pass for an item:
            //  - a vertical gap much larger than the spacing of the rows so far;
            //  - the last row with values in two of the three columns. A row after it with one number is a totals
            //    line. Rows between such rows are kept, and so are wrapped description lines right under the last one.
            int need = Math.Min(2, numeric.Length);
            int Values(string[] texts) => numeric.Count(i => StartsWithDigit(texts[i]) && ParseNumber(texts[i]) != null);
            var pitches = new List<float>();
            float UsualPitch(Row row) => pitches.Count > 0 ? pitches.OrderBy(p => p).ElementAt(pitches.Count / 2) : row.FontSize * 1.5f;

            int lastItem = -1, lastStrong = -1, misses = 0;
            for (int r = 0; r < body.Count; r++)
            {
                if (r > 0 && lastItem >= 0)
                {
                    float gap = body[r - 1].Row.Y - body[r].Row.Y;
                    if (gap > Math.Max(TableGapPitches * UsualPitch(body[r].Row), TableGapPitches * body[r].Row.FontSize)) break;
                    if (gap > 0) pitches.Add(gap);
                }
                bool isItem = numeric.Any(i => ParseNumber(body[r].Texts[i]) != null);
                if (isItem)
                {
                    lastItem = r; misses = 0;
                    if (Values(body[r].Texts) >= need) lastStrong = r;
                }
                else if (++misses > MaxNonItemRows) break;
            }
            int end = lastStrong >= 0 ? lastStrong : lastItem;
            if (lastStrong >= 0)
            {
                // Wrapped description lines under the last item: no numbers, little text, at the usual spacing.
                for (int r = lastStrong + 1; r < body.Count && r <= lastStrong + MaxNonItemRows; r++)
                {
                    bool isItem = numeric.Any(i => ParseNumber(body[r].Texts[i]) != null);
                    float gap = body[r - 1].Row.Y - body[r].Row.Y;
                    if (isItem || body[r].Texts.Count(t => t.Length > 0) > 2 || gap > 1.6f * UsualPitch(body[r].Row)) break;
                    end = r;
                }
            }
            for (int r = 0; r <= end; r++) itemRows.Add(body[r]);

            var (checkable, passed, strongPassed) = Check(itemRows.Select(r => r.Texts), qty, price, total, discount);

            var warnings = new List<string>();
            if (qty < 0 || price < 0 || total < 0) warnings.Add("Quantity, unit price and line total weren't all found, so rows couldn't be checked by arithmetic.");
            else if (checkable > 0 && passed < 0.8 * checkable) warnings.Add($"Only {passed} of {checkable} rows satisfy quantity × unit price = line total; the column mapping may be wrong.");
            if (itemRows.Count == 0) warnings.Add("A header was found, but no item rows under it.");

            // No header was recognised as the description ("Item Name", "Product", "Item": 170 files of the
            // 2026-10-14 replay). The template engine reads nothing without one, so take the unmapped column whose
            // cells are text on most item rows. It joins after the names used for ranking are taken: it must not
            // sway the choice of header.
            if (itemRows.Count > 0 && DescriptionField != null && !fields.Any(f => f != null && f.Name == "Description"))
            {
                int best = -1; double bestLength = 0;
                for (int c = 0; c < n; c++)
                {
                    if (fields[c] != null) continue;
                    var texts = itemRows.Select(r => r.Texts[c]).Where(t => t.Any(char.IsLetter) && ParseNumber(t) == null).ToList();
                    if (texts.Count * 2 < itemRows.Count) continue;
                    double length = texts.Average(t => (double)t.Length);
                    if (length > bestLength) { best = c; bestLength = length; }
                }
                if (best >= 0)
                {
                    fields[best] = DescriptionField;
                    warnings.Add($"No column header was recognised as the description; \"{header[best].Text}\" is used because it holds the item text.");
                }
            }

            var candidate = new Candidate
            {
                Header = header,
                HeaderTop = rows[headerRow],
                HeaderBottom = rows[headerRow + headerRows - 1],
                Fields = fields,
                Scores = scores,
                Contested = contested,
                ItemRows = itemRows,
                Checkable = checkable,
                Passed = passed,
                StrongPassed = strongPassed,
                Source = source,
                Warnings = warnings,
            };
            // Arithmetic evidence first, then item rows, then core fields, then how many columns were mapped and how strongly.
            // Having item rows outweighs any number of mapped columns (those terms stay under 500): a header merged
            // with the table's only data row maps more "columns" but leaves no rows under it.
            candidate.Rank = strongPassed * 2000.0 + passed * 1000.0 + (itemRows.Count > 0 ? 500.0 : 0.0)
                             + CoreCount(names) * 100.0 + Math.Min(names.Count, 15) * 10.0 + Math.Min(scores.Sum(), 15.0);
            return candidate;
        }

        /// <summary>A row's cells under the columns they belong to.</summary>
        internal static List<Cell>[] LayOut(Row row, List<Cell> header)
        {
            var cells = header.Select(_ => new List<Cell>()).ToArray();
            foreach (var cell in row.Cells)
            {
                // A value cell lying under two or more headers ("4.04 38.90" under Quantity and Unit Price) is two
                // values printed close together: place its words one by one.
                if (cell.Words is { Count: > 1 } words && header.Count(h => cell.X < h.Right && cell.Right > h.X) > 1)
                    foreach (var word in words) cells[NearestColumn(header, word)].Add(word);
                else
                    cells[NearestColumn(header, cell)].Add(cell);
            }
            return cells;
        }

        internal static string[] Texts(List<Cell>[] cells) => cells.Select(l => string.Join(" ", l.Select(x => x.Text))).ToArray();

        /// <summary>
        /// The fields of a table given as texts, whichever way it is printed, and how many of its items multiply out. Null
        /// without the core fields. The same grading, assignment and arithmetic as for a horizontal table.
        /// </summary>
        internal static (FieldSpec?[] Fields, double[] Scores, List<string>[] Contested, int Checkable, int Passed, int StrongPassed)? MapGrid(
            IReadOnlyList<string> labels, IReadOnlyList<string[]> items)
        {
            var header = labels.Select(l => new Cell(l, 0f, 0f)).ToList();
            var grades = GradeColumns(header, items.Take(SampleRows).ToList());
            var (fields, scores, contested) = AssignFields(grades, header.Count, pinned: null);
            var pinned = BestTrioByArithmetic(grades, items.ToList(), fields);
            if (pinned != null) (fields, scores, contested) = AssignFields(grades, header.Count, pinned);
            var names = fields.Where(f => f != null).Select(f => f!.Name).ToList();
            if (names.Count < 3 || !HasCoreFields(names)) return null;
            var (checkable, passed, strong) = Check(items, IndexOf(fields, QuantityFields), IndexOf(fields, PriceFields), IndexOf(fields, TotalFields),
                Array.FindIndex(fields, f => f != null && f.Name == "Discount"));
            return (fields, scores, contested, checkable, passed, strong);
        }

        // How many rows can be checked (quantity, price and total are numbers), pass, and pass with a quantity other than 1.
        private static (int Checkable, int Passed, int StrongPassed) Check(IEnumerable<string[]> rows, int qty, int price, int total, int discount)
        {
            int checkable = 0, passed = 0, strongPassed = 0;
            if (qty < 0 || price < 0 || total < 0) return (0, 0, 0);
            foreach (var texts in rows)
            {
                double? q = ParseNumber(texts[qty]), p = ParseNumber(texts[price]), t = ParseNumber(texts[total]);
                if (q == null || p == null || t == null || t == 0) continue;
                checkable++;
                double? d = discount >= 0 ? ParseNumber(texts[discount]) : null;
                if (!ArithmeticHolds(q.Value, p.Value, t.Value, d)) continue;
                passed++;
                if (Math.Abs(Math.Abs(q.Value) - 1.0) > 1e-9) strongPassed++;
            }
            return (checkable, passed, strongPassed);
        }

        /// <summary>True when the text names a line-item field; the field names of a transposed table stand in its rows.</summary>
        internal static bool NamesAField(string text) => BestKeywordScore(text) > 0;

        /// <summary>True when the text names a line total and nothing else.</summary>
        internal static bool NamesALineTotal(string text) => HeaderVariants(text).Any(v =>
            Fields.Any(f => TotalFields.Contains(f.Name) && ColumnMatcher.Match(f, v).Strength == ColumnMatchStrength.Exact));

        internal static FieldSpec FieldNamed(string name) => Fields.First(f => f.Name == name);

        // "12.50", "$3.00", "(4.10)", "-2": a value. "Tubs 4 Total" has a number in it and is not one.
        private static bool StartsWithDigit(string text)
        {
            string t = text.TrimStart(' ', '$', '\u00A5', '(', '-', '.');
            return t.Length > 0 && char.IsDigit(t[0]);
        }

        internal static bool IsFooter(Row row, int columns)
        {
            if (row.Cells.Count == 0 || row.Cells.Count > Math.Max(4, columns / 2)) return false;
            foreach (var cell in row.Cells.Take(2))
            {
                string t = EastAsianText.Squash(cell.Text.Trim()).ToLowerInvariant();
                foreach (var start in FooterStarts)
                    if (t.StartsWith(start, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>The column a body cell belongs to: the header cell it overlaps most; with no overlap, the nearest edge or centre.</summary>
        internal static int NearestColumn(List<Cell> header, Cell cell)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int k = 0; k < header.Count; k++)
            {
                var h = header[k];
                float overlap = Math.Min(h.Right, cell.Right) - Math.Max(h.X, cell.X);
                float distance = overlap > 0
                    ? -overlap
                    : Math.Min(Math.Abs((h.X + h.Right) / 2 - (cell.X + cell.Right) / 2),
                               Math.Min(Math.Abs(h.Right - cell.Right), Math.Abs(h.X - cell.X)));
                if (distance < bestDistance) { bestDistance = distance; best = k; }
            }
            return best;
        }

        /// <summary>
        /// Every (column, field) pairing that scores above zero. A pairing's score is the header's keyword match × the
        /// share of the column's sample values that fit the field: the same grading as <see cref="FieldGrader"/>,
        /// averaged over several rows.
        /// </summary>
        private static List<(int Column, FieldSpec Field, double Score)> GradeColumns(List<Cell> header, List<string[]> samples, bool wholeAmounts = false)
        {
            var grades = new List<(int Column, FieldSpec Field, double Score)>();
            for (int c = 0; c < header.Count; c++)
            {
                var variants = HeaderVariants(header[c].Text);
                var values = samples.Select(s => s[c]).Where(v => v.Length > 0).ToList();
                foreach (var field in Fields)
                {
                    double match = 0;
                    foreach (var variant in variants) match = Math.Max(match, ColumnMatcher.Match(field, variant).Score);
                    if (match <= 0) continue;
                    // No values to judge by (an empty column): keep the keyword match, heavily discounted. Dropping it
                    // instead was measured on the corpus and lost 19 real tables whose description column happened
                    // to be empty in the sampled rows. DetectedColumn.HasValues tells callers the column is empty.
                                        // An amount is known by its cents; where there are none, a whole number will do.
                    bool whole = wholeAmounts && field.Format == FieldFormat.Currency;
                    double fit = values.Count == 0 ? 0.25 : values.Average(v => field.Validate(whole && EastAsianText.WholeAmount(v) is { } digits ? digits + ".00" : v).Confidence);
                    if (match * fit > 0) grades.Add((c, field, match * fit));
                }
            }
            return grades;
        }

        /// <summary>
        /// One field per column, strongest pairing first, as <see cref="ColumnAssigner"/> does, but keyed by column
        /// position so two columns can print the same header. <paramref name="pinned"/> pairings are placed first.
        /// </summary>
        private static (FieldSpec?[] Fields, double[] Scores, List<string>[] Contested) AssignFields(
            List<(int Column, FieldSpec Field, double Score)> grades, int n, IReadOnlyDictionary<int, FieldSpec>? pinned)
        {
            var fields = new FieldSpec?[n];
            var scores = new double[n];
            var contested = new List<string>[n];
            for (int c = 0; c < n; c++) contested[c] = new List<string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (pinned != null)
            {
                foreach (var (column, field) in pinned)
                {
                    fields[column] = field;
                    scores[column] = grades.Where(g => g.Column == column && g.Field.Name == field.Name).Select(g => g.Score).FirstOrDefault();
                    taken.Add(field.Name);
                }
            }

            foreach (var (column, field, score) in grades
                         .OrderByDescending(x => x.Score).ThenBy(x => x.Column).ThenBy(x => x.Field.Name, StringComparer.Ordinal))
            {
                if (fields[column] == null && !taken.Contains(field.Name))
                {
                    fields[column] = field;
                    scores[column] = score;
                    taken.Add(field.Name);
                }
                else if (fields[column]?.Name != field.Name && !contested[column].Contains(field.Name))
                {
                    contested[column].Add(field.Name);
                }
            }
            return (fields, scores, contested);
        }

        // More combinations than this are not tried; real tables have two or three candidates per role.
        private const int MaxTrios = 200;

        /// <summary>
        /// Among the columns graded as a possible quantity, unit price and line total, the trio under which the most
        /// rows satisfy quantity × unit price = line total. Null when it is no better than <paramref name="current"/>,
        /// or when a role has no candidate column.
        /// </summary>
        private static Dictionary<int, FieldSpec>? BestTrioByArithmetic(
            List<(int Column, FieldSpec Field, double Score)> grades, List<string[]> rows, FieldSpec?[] current)
        {
            // Per role: candidate column -> its best field in that role.
            Dictionary<int, FieldSpec> Role(HashSet<string> names) => grades
                .Where(g => names.Contains(g.Field.Name))
                .GroupBy(g => g.Column)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Score).First().Field);

            var quantities = Role(QuantityFields);
            var prices = Role(PriceFields);
            var totals = Role(TotalFields);
            if (quantities.Count == 0 || prices.Count == 0 || totals.Count == 0) return null;
            if ((long)quantities.Count * prices.Count * totals.Count > MaxTrios) return null;

            int discount = Array.FindIndex(current, f => f != null && f.Name == "Discount");
            int Score(int q, int p, int t)
            {
                int score = 0;
                foreach (var row in rows)
                {
                    double? qv = ParseNumber(row[q]), pv = ParseNumber(row[p]), tv = ParseNumber(row[t]);
                    if (qv == null || pv == null || tv == null || tv == 0) continue;
                    double? d = discount >= 0 && discount != q && discount != p && discount != t ? ParseNumber(row[discount]) : null;
                    if (!ArithmeticHolds(qv.Value, pv.Value, tv.Value, d)) continue;
                    // A row with quantity 1 passes with price and total swapped too, so it counts for less.
                    score += Math.Abs(Math.Abs(qv.Value) - 1.0) > 1e-9 ? 3 : 1;
                }
                return score;
            }

            int cq = IndexOf(current, QuantityFields), cp = IndexOf(current, PriceFields), ct = IndexOf(current, TotalFields);
            int best = cq >= 0 && cp >= 0 && ct >= 0 ? Score(cq, cp, ct) : 0;
            (int Q, int P, int T)? winner = null;
            foreach (int q in quantities.Keys.OrderBy(k => k))
                foreach (int p in prices.Keys.OrderBy(k => k))
                    foreach (int t in totals.Keys.OrderBy(k => k))
                    {
                        if (q == p || q == t || p == t) continue;
                        int score = Score(q, p, t);
                        if (score > best) { best = score; winner = (q, p, t); }
                    }
            if (winner is not (int wq, int wp, int wt)) return null;
            return new Dictionary<int, FieldSpec> { [wq] = quantities[wq], [wp] = prices[wp], [wt] = totals[wt] };
        }

        private static bool HasCoreFields(ICollection<string> names) => names.Any(IdentityFields.Contains) && CoreCount(names) >= 2;

        private static int CoreCount(ICollection<string> names) =>
            (names.Any(QuantityFields.Contains) ? 1 : 0) + (names.Any(PriceFields.Contains) ? 1 : 0) + (names.Any(TotalFields.Contains) ? 1 : 0);

        private static int IndexOf(FieldSpec?[] fields, HashSet<string> names) => Array.FindIndex(fields, f => f != null && names.Contains(f.Name));

        // ── Arithmetic ────────────────────────────────────────────────────────────────────────────

        /// <summary>The first number in a cell. Handles <c>$1,234.50</c>, <c>(12.00)</c> and <c>12.00-</c> as negatives. Null when there is none.</summary>
        public static double? ParseNumber(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var m = NumberToken.Match(text.Replace('\u00A5', '$'));
            if (!m.Success) return null;
            string v = m.Value;
            bool negative = (v.StartsWith('(') && v.EndsWith(')')) || v.EndsWith('-') || v.StartsWith('-');
            v = v.Trim('(', ')', '-').Replace("$", string.Empty).Replace(",", string.Empty).Trim();
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return null;
            return negative ? -d : d;
        }

        /// <summary>
        /// quantity × unit price = line total, also accepting a GST-inclusive total and a discount given as a
        /// percentage or an amount. The tolerance covers a unit price rounded to the cent.
        /// </summary>
        public static bool ArithmeticHolds(double quantity, double unitPrice, double total, double? discount, double taxRate = DefaultTaxRate)
        {
            double tolerance = Math.Max(0.02, Math.Abs(quantity) * 0.005 + 0.005);
            bool Near(double value) => Math.Abs(value - total) <= tolerance || Math.Abs(value * (1 + taxRate) - total) <= tolerance * (1 + taxRate);

            double gross = quantity * unitPrice;
            if (Near(gross)) return true;
            if (discount is double d && d != 0)
            {
                if (Math.Abs(d) <= 100 && Near(gross * (1 - Math.Abs(d) / 100))) return true;
                if (Near(gross - Math.Abs(d))) return true;
            }
            return false;
        }

        // ── Column bands ──────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Contiguous, non-overlapping X ranges for the columns. Each boundary sits halfway between the content of two
        /// neighbouring columns (header cell plus the item cells assigned to it), or halfway between the two header
        /// cells when their contents overlap.
        /// </summary>
        private static List<(float X, float Right)> ColumnBands(List<Cell> header, List<List<Cell>[]> itemCells)
        {
            int n = header.Count;
            var min = header.Select(h => h.X).ToArray();
            var max = header.Select(h => h.Right).ToArray();
            foreach (var row in itemCells)
                for (int c = 0; c < n; c++)
                    foreach (var cell in row[c])
                    {
                        min[c] = Math.Min(min[c], cell.X);
                        max[c] = Math.Max(max[c], cell.Right);
                    }

            var bands = new List<(float X, float Right)>();
            float left = min[0] - 1f;
            for (int c = 0; c < n; c++)
            {
                float right;
                if (c == n - 1) right = max[c] + 1f;
                else if (max[c] <= min[c + 1]) right = (max[c] + min[c + 1]) / 2f;
                else right = (header[c].Right + header[c + 1].X) / 2f;
                if (right <= left) right = left + 0.5f;
                bands.Add((left, right));
                left = right;
            }
            return bands;
        }

        // ── PdfOxide tables as extra header candidates ────────────────────────────────────────────

        /// <summary>
        /// PdfOxide's tables carry cell text but no positions. For each of their rows that looks like a header, find the
        /// page row holding the same words and cut it into cells at PdfOxide's cell boundaries. This gives a second
        /// opinion on where the columns divide, which matters when headers are printed closer together than a cell gap.
        /// </summary>
        private static IEnumerable<(List<Cell> Header, int RowIndex)> PdfOxideHeaderCandidates(IPdfTextReader reader, int pageIndex, List<Row> rows)
        {
            IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> tables;
            try { tables = reader.ExtractTableTexts(pageIndex); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { yield break; }

            foreach (var table in tables)
            {
                foreach (var tableRow in table.Take(6))
                {
                    var texts = tableRow.Select(t => Regex.Replace(t ?? string.Empty, @"\s+", " ").Trim()).Where(t => t.Length > 0).ToList();
                    if (texts.Count < 3 || texts.Count(t => BestKeywordScore(t) > 0) < 3) continue;
                    for (int r = 0; r < rows.Count - 1; r++)
                    {
                        var cells = Recut(rows[r], texts);
                        if (cells != null) { yield return (cells, r); break; }
                    }
                }
            }
        }

        // The row's words, re-divided so each cell reads exactly one of the given texts, in order. Null when it doesn't fit.
        private static List<Cell>? Recut(Row row, List<string> texts)
        {
            var words = row.Cells.SelectMany(c => SplitWords(c)).ToList();
            var cells = new List<Cell>();
            int w = 0;
            foreach (var text in texts)
            {
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (w + parts.Length > words.Count) return null;
                for (int k = 0; k < parts.Length; k++)
                    if (!string.Equals(words[w + k].Text, parts[k], StringComparison.Ordinal)) return null;
                cells.Add(new Cell(text, words[w].X, words[w + parts.Length - 1].Right));
                w += parts.Length;
            }
            return w == words.Count ? cells : null;
        }

        // A cell's words with positions spread evenly by character count: enough to place cell boundaries.
        private static IEnumerable<Cell> SplitWords(Cell cell)
        {
            var parts = cell.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1) { yield return cell; yield break; }
            float perChar = (cell.Right - cell.X) / Math.Max(1, cell.Text.Length);
            float x = cell.X;
            foreach (var part in parts)
            {
                float right = x + part.Length * perChar;
                yield return new Cell(part, x, right);
                x = right + perChar;
            }
        }
    }
}
