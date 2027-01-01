using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Mapping;
using static DocumentExtraction.Pdf.AutoDetect.LineItemTableDetector;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// Finds the lines of a service bill that prints no quantity and price columns: a description and an amount per line,
    /// either under a "Description ... Amount" header or, without one, as "Cleaning: 12 hrs @ $45.00/hr ... $540.00".
    /// A quantity and a rate inside the description are read when they give the amount. Lines with an amount alone can't be
    /// checked by themselves; only the invoice's totals confirm them, and the confidence says so.
    /// </summary>
    internal static class ServiceBlockDetector
    {
        private static readonly HashSet<string> DescriptionLabels = new()
        {
            "description", "service", "services", "service_description", "description_of_services", "details", "particulars", "item", "activity", "work", "work_performed", "charge_type",
        };
        private static readonly HashSet<string> AmountLabels = new()
        {
            "amount", "total", "charge", "charges", "cost", "fee", "price", "value", "line_total", "amount_($)", "amount_(aud)", "amount_$", "amount_ex_gst", "amount_(ex_gst)",
            "amount_inc_gst", "amount_(inc_gst)", "total_ex_gst", "total_inc_gst", "total_(ex_gst)", "total_(inc_gst)",
        };
        private static readonly Regex Amount = new(@"^\(?-?(?:[A-Z]{1,3}\$|[$\u00A3\u20AC]|[A-Z]{3})?\s?-?\d[\d,]*\.\d{2}\)?-?$", RegexOptions.Compiled);
        // A row that belongs to the totals although it doesn't start with "total".
        private static readonly Regex TotalsRow = new(@"^(?:plus |add )?(?:gst|vat|tax|freight|delivery|rounding)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Worked = new(
            @"(?<q>\d[\d,]*(?:\.\d+)?)\s*(?<u>hrs?|hours?|days?|weeks?|months?|visits?|sessions?|kwh|mj|kl|units?|ea)?\.?\s*(?<sign>@|x|\bat\b)\s*\$?(?<p>\d[\d,]*(?:\.\d+)?)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // As in the horizontal table: this many usual spacings end the block.
        private const float GapPitches = 3f;

        private sealed record Line(Row Row, string Description, string Quantity, string Unit, string Price, string Amount);

        public static DetectedTable? Detect(List<Row> rows, int pageIndex)
        {
            for (int i = 0; i < rows.Count - 1; i++)
                if (IsHeader(rows[i].Cells) && Read(rows, i + 1, rows[i].Cells) is { Count: > 0 } lines)
                    return ToTable(pageIndex, rows[i], rows[i].Cells[0].Text, rows[i].Cells[^1].Text, lines);

            // Without a header only a line that multiplies out shows where the block starts.
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Cells.Count >= 2 && !IsTotals(rows[i]) && ToLine(rows[i], rows[i].Cells) is { Quantity.Length: > 0 } line && Holds(line)
                    && Read(rows, i, new List<Cell> { rows[i].Cells[0], rows[i].Cells[^1] }) is { Count: > 0 } lines)
                    return ToTable(pageIndex, null, "Description", "Amount", lines);
            return null;
        }

        private static bool IsHeader(List<Cell> cells) =>
            cells.Count is >= 2 and <= 5 && Is(AmountLabels, cells[^1].Text) && cells.Take(cells.Count - 1).Any(c => Is(DescriptionLabels, c.Text));

        private static bool Is(HashSet<string> labels, string text) => HeaderVariants(text).Any(labels.Contains);

        private static bool IsTotals(Row row) => IsFooter(row, 2) || TotalsRow.IsMatch(row.Cells[0].Text.Trim());

        private static List<Line> Read(List<Row> rows, int start, List<Cell> header)
        {
            var lines = new List<Line>();
            var pitches = new List<float>();
            for (int r = start; r < rows.Count; r++)
            {
                if (IsTotals(rows[r])) break;
                if (r > start)
                {
                    float gap = rows[r - 1].Y - rows[r].Y;
                    float usual = pitches.Count > 0 ? pitches.OrderBy(p => p).ElementAt(pitches.Count / 2) : rows[r].FontSize * 1.5f;
                    if (gap > GapPitches * Math.Max(usual, rows[r].FontSize)) break;
                    pitches.Add(gap);
                }
                if (ToLine(rows[r], header) is { } line) lines.Add(line);
                // A description that runs on: it belongs to the line above. Before the first line it is a heading.
                else if (lines.Count > 0) lines[^1] = lines[^1] with { Row = rows[r], Description = lines[^1].Description + " " + TextOf(rows[r].Cells) };
            }
            return lines;
        }

        private static string TextOf(IEnumerable<Cell> cells) => string.Join(" ", cells.Select(c => c.Text));

        // A row with text, and an amount under the amount's own header.
        private static Line? ToLine(Row row, List<Cell> header)
        {
            var cells = row.Cells;
            if (cells.Count < 2 || !Amount.IsMatch(cells[^1].Text.Trim()) || NearestColumn(header, cells[^1]) != header.Count - 1) return null;
            string text = TextOf(cells.Take(cells.Count - 1)), amount = cells[^1].Text.Trim();
            if (!text.Any(char.IsLetter)) return null;
            if (Worked.Match(text) is { Success: true } w)
            {
                var line = new Line(row, text, w.Groups["q"].Value, w.Groups["u"].Value, w.Groups["p"].Value, amount);
                // "12 hrs @ $45" states a calculation, right or wrong; "5 x 24 support" is one only when it gives the amount.
                if (w.Groups["sign"].Value == "@" || Holds(line)) return line;
            }
            return new Line(row, text, string.Empty, string.Empty, string.Empty, amount);
        }

        private static bool Holds(Line line) =>
            ParseNumber(line.Quantity) is { } q && ParseNumber(line.Price) is { } p && ParseNumber(line.Amount) is { } t && ArithmeticHolds(q, p, t, null);

        private static DetectedTable ToTable(int pageIndex, Row? header, string descriptionLabel, string amountLabel, List<Line> lines)
        {
            float left = lines.Min(l => l.Row.Cells[0].X) - 1f, right = lines.Max(l => l.Row.Cells[^1].Right) + 1f;
            float top = header != null ? header.Y - 0.5f : lines[0].Row.Top, bottom = lines[^1].Row.Y - 1f;
            float amountX = lines.Where(l => l.Row.Cells.Count > 1).Select(l => l.Row.Cells[^1].X).DefaultIfEmpty(right).Min() - 1f;
            int checkable = lines.Count(l => l.Quantity.Length > 0), passed = lines.Count(Holds);

            DetectedColumn Column(int index, string label, string field, float x, float end, Func<Line, string> value) =>
                new(index, label, FieldNamed(field), 1, x, end, Array.Empty<string>(), lines.Any(l => value(l).Length > 0));
            return new DetectedTable(pageIndex,
                header != null ? RectangleF.FromLTRB(left, header.Y, right, header.Top) : RectangleF.FromLTRB(left, top, right, top),
                RectangleF.FromLTRB(left, bottom, right, top),
                new[]
                {
                    Column(0, descriptionLabel, "Description", left, amountX, l => l.Description),
                    Column(1, string.Empty, "Quantity", left, amountX, l => l.Quantity),
                    Column(2, string.Empty, "Measurement", left, amountX, l => l.Unit),
                    Column(3, string.Empty, "UnitPrice", left, amountX, l => l.Price),
                    Column(4, amountLabel, "LineTotal", amountX, right, l => l.Amount),
                },
                lines.Select(l => (IReadOnlyList<string>)new[] { l.Description, l.Quantity, l.Unit, l.Price, l.Amount }).ToList(),
                checkable, passed, lines.Count(l => Holds(l) && ParseNumber(l.Quantity) != 1),
                // High needs every line confirmed by its own figures.
                checkable == lines.Count && passed == lines.Count ? DetectionConfidence.High : DetectionConfidence.Medium, "service-block",
                checkable == lines.Count ? Array.Empty<string>() : new[] { string.Create(CultureInfo.InvariantCulture, $"{lines.Count - checkable} line(s) print an amount without a quantity and a price; only the totals can confirm them.") })
            { Layout = TableLayout.ServiceBlock };
        }
    }
}
