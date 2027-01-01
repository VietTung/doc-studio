using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Regions;

namespace DocumentExtraction.Pdf.TemplateSelection
{
    /// <summary>The tax rate a line prints for itself, by figure ("8%") or by one of its country's marks ("ZR", ※).</summary>
    internal static class LineTaxRate
    {
        private static readonly Regex Rate = new(@"(?<![\d.,])(\d{1,2}(?:\.\d+)?)\s?%", RegexOptions.Compiled);

        /// <param name="rules">The rates of the document's date.</param>
        /// <returns>Percent; null when the line says nothing.</returns>
        internal static double? Read(string? taxCell, string? description, string? lineTotal, IEnumerable<TaxRateRule> rules)
        {
            string tax = taxCell?.Trim() ?? string.Empty, text = description?.Trim() ?? string.Empty, total = lineTotal?.Trim() ?? string.Empty;
            if (Rate.Match(tax) is { Success: true } m) return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            foreach (var rule in rules)
                foreach (string mark in rule.LineMarks ?? Array.Empty<string>())
                {
                    // Letters are a mark only alone in the tax cell: "OS" also starts a word.
                    if (mark.Any(char.IsAsciiLetter) ? tax.Equals(mark, StringComparison.OrdinalIgnoreCase)
                        : tax.Contains(mark) || text.StartsWith(mark, StringComparison.Ordinal) || text.EndsWith(mark, StringComparison.Ordinal) || total.EndsWith(mark, StringComparison.Ordinal))
                        return (double)rule.RatePercent;
                }
            return null;
        }
    }
}