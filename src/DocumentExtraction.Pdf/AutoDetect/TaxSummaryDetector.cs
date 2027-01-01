using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Documents;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// The tax per rate as printed under the line items: "GST 9% on 100.00: 9.00", "10%対象 ¥12,000 消費税 ¥1,200", a small table of
    /// rate, amount and tax. Each amount is told by the words before it; one that stays unclear is left out.
    /// </summary>
    internal static class TaxSummaryDetector
    {
        private const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;
        private static readonly Regex Rate = new(@"(?<![\d.,])(\d{1,2}(?:\.\d+)?)\s?%", Ignore);
        private static readonly Regex NoTax = new(@"\b(?:(?<zr>zero[ -]?rated)|(?<es>exempt)|(?<os>out[ -]of[ -]scope))\b|(?<ex>非課税|不課税|対象外|免税)", Ignore);
        private static readonly Regex TaxWords = new(@"(?:消費税|税額|内税)(?!対象|抜|込)|\b(?:gst|vat|tax)\b", Ignore);
        private static readonly Regex BaseWords = new(@"対象|税抜|税込|\b(?:taxable|supplies|supply|sales|sub-?\s?total|net|nett|excl?|excluding|before|value|subject to|goods|amount|on)\b", Ignore);
        private static readonly Regex NotTaxWords = new(@"\b(?:taxable|supplies|supply|sales|sub-?\s?total|net|nett|excl?|excluding|before|value|subject to|on)\b", Ignore);
        private static readonly Regex TotalWithTax = new(@"\btotal\b.*\binc", Ignore);
        private static readonly Regex WithTax = new(@"税込|\binc(?:l|luding|lusive)?\b", Ignore);
        private static readonly Regex WithoutTax = new(@"税抜|\bexc?(?:l|luding|lusive)?\b|\bbefore\b|\bnett?\b", Ignore);
        // Percentages that are no tax.
        private static readonly Regex Other = new(@"discount|deposit|interest|surcharge|commission|値引|割引", Ignore);
        private static readonly Regex Money = new(@"^\(?-?(?:[A-Z]{0,3}\$|\u00A5)?\d[\d,]*\.\d{2}\)?-?$", Ignore);

        internal static IReadOnlyList<TaxSubtotal> Detect(IEnumerable<LineItemTableDetector.Row> rows, bool wholeAmounts)
        {
            var found = new List<TaxSubtotal>();
            TaxSubtotal? waiting = null;
            foreach (var row in rows)
            {
                var words = row.Cells.SelectMany(c => c.Words ?? new[] { c }).OrderBy(w => w.X).Select(w => w.Text).ToList();
                string text = string.Join(" ", words);
                if (Other.IsMatch(text)) { waiting = null; continue; }

                // The tax may stand on a line of its own, under the amount it belongs to.
                var amounts = Amounts(words, wholeAmounts);
                if (waiting != null && amounts.Count == 1 && amounts[0].Rate == null && TaxWords.IsMatch(amounts[0].Label) && !NotTaxWords.IsMatch(amounts[0].Label)
                    && (Fits(waiting.TaxableBase!.Value, amounts[0].Value, waiting.RatePercent, false, wholeAmounts) || Fits(waiting.TaxableBase!.Value, amounts[0].Value, waiting.RatePercent, true, wholeAmounts)))
                {
                    found[found.IndexOf(waiting)] = waiting with { TaxAmount = amounts[0].Value };
                    waiting = null;
                    continue;
                }
                waiting = null;

                var rates = amounts.Select(a => a.Rate).OfType<decimal>().Distinct().ToList();
                string code = "TAX";
                if (rates.Count == 0 && Rate.Match(text) is { Success: true } only) rates.Add(Number(only.Groups[1].Value));
                if (NoTax.Match(text) is { Success: true } none && rates.All(r => r == 0))
                {
                    code = none.Groups["es"].Success ? "ES" : none.Groups["os"].Success ? "OS" : none.Groups["ex"].Success ? "EX" : "ZR";
                    rates = new List<decimal> { 0 };
                }
                foreach (decimal rate in rates)
                {
                    var own = amounts.Where(a => (a.Rate ?? (rates.Count == 1 ? rate : null)) == rate).ToList();
                    if (own.Count == 0) continue;
                    decimal? taxableBase = null, tax = null;
                    bool? withTax = null;
                    foreach (var (_, value, label) in own)
                    {
                        bool total = TotalWithTax.IsMatch(label);
                        if (!total && TaxWords.IsMatch(label) && !NotTaxWords.IsMatch(label)) tax ??= value;
                        else if (taxableBase == null && (total || BaseWords.IsMatch(label) || rate == 0))
                        {
                            taxableBase = value;
                            withTax = WithTax.IsMatch(label) ? true : WithoutTax.IsMatch(label) ? false : null;
                        }
                    }
                    // A table's columns say what they are in its header: the figures prove it instead.
                    if (tax == null && own.Count >= 2 && rate != 0)
                        foreach (bool inclusive in new[] { false, true })
                            if (Fits(own[0].Value, own[1].Value, rate, inclusive, wholeAmounts)) { (taxableBase, tax) = (own[0].Value, own[1].Value); break; }
                    if (taxableBase == null && tax == null) continue;
                    if (rate == 0 && tax is not (null or 0)) continue;

                    int known = found.FindIndex(f => f.RatePercent == rate && f.Code == code);
                    if (known < 0) { found.Add(new TaxSubtotal(code, rate, taxableBase, tax, withTax)); known = found.Count - 1; }
                    else if (found[known].TaxableBase == null && taxableBase != null) found[known] = found[known] with { TaxableBase = taxableBase, BaseIncludesTax = withTax, TaxAmount = found[known].TaxAmount ?? tax };
                    else found[known] = found[known] with { TaxAmount = found[known].TaxAmount ?? tax };
                    if (rate != 0 && found[known] is { TaxAmount: null, TaxableBase: not null }) waiting = found[known];
                }
            }
            return found;
        }

        private static bool Fits(decimal taxableBase, decimal tax, decimal rate, bool inclusive, bool whole) =>
            tax != 0 && Math.Abs(taxableBase * rate / (inclusive ? 100 + rate : 100) - tax) <= (whole ? 1m : 0.02m);

        // Each amount of a row with the last rate printed before it and the words since the amount before.
        private static List<(decimal? Rate, decimal Value, string Label)> Amounts(List<string> words, bool wholeAmounts)
        {
            var result = new List<(decimal?, decimal, string)>();
            var label = new List<string>();
            decimal? rate = null;
            for (int i = 0; i < words.Count; i++)
            {
                string word = words[i].Trim('(', ')', ':', '[', ']');
                bool percent = i + 1 < words.Count && words[i + 1].StartsWith('%');
                string? digits = percent ? null : wholeAmounts ? EastAsianText.WholeAmount(word) : Money.IsMatch(word) ? word : null;
                if (digits != null && LineItemTableDetector.ParseNumber(digits) is { } value)
                {
                    result.Add((rate, (decimal)value, string.Join(" ", label.TakeLast(6))));
                    label.Clear();
                    continue;
                }
                label.Add(words[i]);
                if (Rate.Match(percent ? words[i] + "%" : words[i]) is { Success: true } m) rate = Number(m.Groups[1].Value);
            }
            return result;
        }

        private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);
    }
}