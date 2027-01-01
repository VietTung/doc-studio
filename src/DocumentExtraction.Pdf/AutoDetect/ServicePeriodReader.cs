using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Pdf.Abstractions;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>Reads "01/10/2026 - 31/10/2026" and "1 Oct 2026 to 31 Oct 2026".</summary>
    public static class ServicePeriodReader
    {
        private const string Date = @"\d{1,4}[/.\-]\d{1,2}[/.\-]\d{1,4}|\d{1,2}(?:st|nd|rd|th)?[\s\-]+[A-Za-z]{3,9}\.?,?[\s\-]+\d{2,4}|[A-Za-z]{3,9}\.?\s+\d{1,2}(?:st|nd|rd|th)?,?\s+\d{4}";
        private static readonly Regex Range = new(@"(?<from>" + Date + @")\s*(?:-|\u2013|\u2014|to|until)\s*(?<to>" + Date + ")", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // On a page any two dates could stand side by side; these words say they are a period.
        private static readonly Regex Labelled = new(@"\b(?:period|billing|supply|service dates?|from)\b[^\d]{0,30}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>A labelled period on a page, read along its rows: the page's own text order often has all labels first, then all values.</summary>
        public static ServicePeriod? OnPage(IPdfTextReader reader, int pageIndex, CultureInfo? culture)
        {
            var rows = LineItemTableDetector.BuildRows(reader.ExtractWordInfos(pageIndex));
            return Find(string.Join("\n", rows.Select(r => string.Join(" ", r.Cells.Select(c => c.Text)))), culture, needsLabel: true);
        }

        public static ServicePeriod? Find(string? text, CultureInfo? culture, bool needsLabel = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            // Label and value are often far apart on the page, or on two lines.
            text = Regex.Replace(text, @"\s+", " ");
            foreach (Match match in Range.Matches(text))
            {
                if (needsLabel && !Labelled.IsMatch(text[Math.Max(0, match.Index - 60)..match.Index])) continue;
                if (DateTimeHelper.TryParseDate(match.Groups["from"].Value, culture, out var from) && DateTimeHelper.TryParseDate(match.Groups["to"].Value, culture, out var to) && from <= to)
                    return new ServicePeriod(from, to);
            }
            return null;
        }
    }
}
