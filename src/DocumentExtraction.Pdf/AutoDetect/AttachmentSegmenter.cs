using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>The pages of one document in a file.</summary>
    /// <param name="Kind">What its title says it is.</param>
    /// <param name="HasText">False for scanned pages.</param>
    /// <param name="IsFinancial">False when nothing on the pages belongs to an invoice or a statement: no title, number, table or total.</param>
    /// <param name="HasAmounts">Any amount of money is printed on the pages.</param>
    /// <param name="Signals">Why it starts where it does, in words.</param>
    /// <param name="Doubt">Why its first or last page may be wrong; null when the pages tell clearly.</param>
    public sealed record PageSegment(PdfPages Pages, PdfDocumentType Kind, bool HasText, bool IsFinancial, bool HasAmounts, IReadOnlyList<string> Signals, string? Doubt)
    {
        /// <summary>A letter or a cover page: not something to read.</summary>
        public bool IsOther => HasText && !IsFinancial && !HasAmounts;
    }

    /// <summary>
    /// Finds where one document ends and the next starts in a file. A changed number, title or "Page 1 of 2" starts a new
    /// one; the same number or the next page number continues it. When the pages say neither, or both, the file is split
    /// there and the documents on both sides are marked as doubtful: two documents are never joined on a guess.
    /// </summary>
    public static class AttachmentSegmenter
    {
        private static readonly Regex PageOf = new(@"\bpage\s*:?\s*(\d{1,3})\s*(?:of|/)\s*(\d{1,3})\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Money = new(@"\d[.,]\d{2}(?!\d)|[\u00A5\uFFE5]\s?\d|\d\s?\u5186", RegexOptions.Compiled);

        private sealed record Page(int Index, AutoDetectResult Found, string Text, string? Number, string? TaxId, double? Total, (int Number, int Of)? Counter)
        {
            public bool HasText => !string.IsNullOrWhiteSpace(Text);
            public bool HasLines => AutoExtraction.ChecksOut(Found.Table) || Found.Table is { Layout: TableLayout.ServiceBlock, Rows.Count: > 0 };
            public bool IsFinancial => Found.Kind != PdfDocumentType.UNKNOWN || Number != null || Found.FoundTable || Total != null;
        }

        /// <param name="pageAt">The detection of a page, shared with the steps after this one.</param>
        public static IReadOnlyList<PageSegment> Segment(IPdfTextReader reader, Func<int, AutoDetectResult> pageAt, CancellationToken cancellationToken = default)
        {
            var groups = new List<(List<Page> Pages, List<string> Signals, string? Doubt)>();
            for (int i = 0; i < reader.GetPageCount(); i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = Read(reader, i, pageAt(i));
                if (groups.Count == 0)
                {
                    groups.Add((new() { page }, new() { page.HasText ? "First page of the file." : "No text on these pages." }, null));
                    continue;
                }
                var (starts, why, doubt) = page.HasText
                    ? Compare(groups[^1].Pages, groups.LastOrDefault(g => g.Pages[0].HasText).Pages, page)
                    : (groups[^1].Pages[0].HasText, "No text on these pages.", null);
                if (!starts)
                {
                    groups[^1].Pages.Add(page);
                    if (why != null) groups[^1].Signals.Add($"Page {i + 1}: {why}");
                    continue;
                }
                string? where = doubt == null ? null : $"It is not clear whether page {i + 1} starts a new document: {doubt}";
                // The document before it may not end there either; after a scanned page that is the last one with text.
                int earlier = page.HasText ? groups.FindLastIndex(g => g.Pages[0].HasText) : -1;
                if (where != null && earlier >= 0) groups[earlier] = groups[earlier] with { Doubt = groups[earlier].Doubt ?? where };
                groups.Add((new() { page }, new() { why! }, where));
            }
            return groups.Select(g => new PageSegment(new PdfPages(g.Pages[0].Index, g.Pages.Count), KindOf(g.Pages), g.Pages[0].HasText,
                g.Pages.Any(p => p.IsFinancial), g.Pages.Any(p => Money.IsMatch(p.Text)), g.Signals, g.Doubt)).ToList();
        }

        private static Page Read(IPdfTextReader reader, int index, AutoDetectResult found)
        {
            string text = reader.GetTextFromPage(index) ?? string.Empty;
            string? Value(HeaderField field) => found.HeaderFields.FirstOrDefault(f => f.Field == field)?.Value;
            // The invoice numbers on a statement are its entries'; the account is what identifies it.
            string? number = found.Kind == PdfDocumentType.STATEMENT ? StatementTableDetector.AccountNumber(reader, index) : Value(HeaderField.InvoiceNumber);
            var counter = PageOf.Match(text) is { Success: true } m
                ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : ((int, int)?)null;
            return new Page(index, found, text, number, Value(HeaderField.SupplierAbn), LineItemTableDetector.ParseNumber(Value(HeaderField.TotalAmount)), counter);
        }

        private static PdfDocumentType KindOf(IEnumerable<Page> pages) =>
            pages.Select(p => p.Found.Kind).FirstOrDefault(k => k != PdfDocumentType.UNKNOWN, PdfDocumentType.UNKNOWN);

        /// <summary>Whether <paramref name="next"/> starts a document, what says so, and what speaks against it.</summary>
        /// <param name="before">The document the page directly follows.</param>
        /// <param name="lastWithText">The last document with text; another one than <paramref name="before"/> after a scanned page.</param>
        private static (bool Starts, string? Why, string? Doubt) Compare(List<Page> before, List<Page>? lastWithText, Page next)
        {
            bool afterScan = !before[0].HasText;
            if (afterScan && lastWithText == null) return (true, "Follows pages without text.", next.Number == null || next.Found.Kind == PdfDocumentType.UNKNOWN ? "the pages before it have no text to compare with." : null);
            var open = afterScan ? lastWithText! : before;
            var last = open[^1];
            var kind = KindOf(open);
            string? number = open.Select(p => p.Number).FirstOrDefault(n => n != null), taxId = open.Select(p => p.TaxId).FirstOrDefault(t => t != null);
            bool titled = next.Found.Kind != PdfDocumentType.UNKNOWN, financial = open.Any(p => p.IsFinancial), closed = open.Any(p => p.Total != null);
            bool sameNumber = number != null && string.Equals(next.Number, number, StringComparison.OrdinalIgnoreCase);
            bool counts = last.Counter is { } was && next.Counter is { } now && now.Of == was.Of && now.Number == was.Number + 1;
            bool otherTaxId = taxId != null && next.TaxId != null && next.TaxId != taxId;

            var splits = new List<string>();
            if (number != null && next.Number != null && !sameNumber) splits.Add($"its number is {next.Number}, not {number}");
            if (next.Counter is { Number: 1 }) splits.Add("it is page 1 of its own document");
            if (titled && kind != PdfDocumentType.UNKNOWN && next.Found.Kind != kind) splits.Add($"its title says {Words(next.Found.Kind)}, not {Words(kind)}");
            if (otherTaxId && (titled || next.Number != null) && !sameNumber) splits.Add("its tax number is another one");

            var joins = new List<string>();
            if (sameNumber) joins.Add($"it has the same number, {number}");
            if (counts) joins.Add($"it is page {next.Counter!.Value.Number} of {next.Counter.Value.Of}");

            string split = string.Join("; ", splits), join = string.Join("; ", joins);
            if (sameNumber && open.Any(p => IsCopy(p, next))) return (true, "A copy of the document before it.", $"{join}, and the same lines and total.");
            if (splits.Count > 0 && joins.Count > 0) return (true, Sentence(split), $"{split}, but {join}.");
            if (splits.Count > 0) return (true, Sentence(split), null);
            if (joins.Count > 0) return afterScan ? (true, "Follows a page without text.", $"{join}, and a page without text lies between.") : (false, Sentence(join), null);

            if (afterScan) return (true, "Follows a page without text.", "the page before it has no text to compare with.");
            if (!financial)
                return next.IsFinancial ? (true, "The pages before it are not an invoice or a statement.", null) : (false, null, null);
            if (titled && closed) return (true, "It has a title, and the document before it has its total.", "neither page has a number that tells.");
            if (next.Number != null && !titled) return (true, $"Its number is {next.Number}.", "the document before it has no number.");
            if (titled && next.Number != null) return (true, $"It has a title and a number, {next.Number}.", "the document before it has no number.");
            if (otherTaxId) return (true, "Its tax number is another one.", "it has no title and no number of its own.");
            if (next.HasLines && closed) return (true, "It has line items, and the document before it has its total.", "it has no title and no number of its own.");
            return (false, null, null);
        }

        private static bool IsCopy(Page page, Page next) => page.Total != null && page.Total == next.Total && page.Found.Table is { Rows.Count: > 0 } a && next.Found.Table is { } b
            && a.Rows.Count == b.Rows.Count && a.Rows.Zip(b.Rows).All(pair => pair.First.SequenceEqual(pair.Second));

        private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..] + ".";

        private static string Words(PdfDocumentType kind) => kind.ToString().Replace('_', ' ').ToLowerInvariant();
    }
}
