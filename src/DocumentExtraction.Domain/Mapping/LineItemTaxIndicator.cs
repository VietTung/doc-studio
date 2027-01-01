using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// How a line item's tax and special-tax (WET) cells are read into its flags: one set of rules for every source (the
    /// AI mappers <c>LineItemMapper</c> / <c>AssignmentLineItemMapper</c>, and internal extraction).
    /// <para>A cell is read as a number first, then as an indicator (2026-10-17, user: "check numerical first, then whether
    /// the string contains an indicator"):</para>
    /// <list type="bullet">
    /// <item>A plain amount ("4.55", "$4.55", "(4.55)"): non-zero → flagged, and the amount; zero → not flagged.</item>
    /// <item>A rate ("10%", "29.00 %"): non-zero → flagged (an indicator, no amount); zero → not flagged.</item>
    /// <item>Otherwise words: a non-tax keyword ("GST free", "N", "No", "-") → not flagged; a tax keyword ("GST", "Y", "*") or, for
    /// special tax, a WET keyword or a yes mark ("Y", "X", "*") → flagged. Keywords of one or two letters match only as
    /// a whole word: "n" used to match inside "gst included" and read it as GST-free, and a bare "WET" or "Y" under a WET
    /// column was set back to false by the number parse that followed the keyword check.</item>
    /// <item>Anything else, and an empty cell: unknown (null) for both, for the processors to infer or a supplier's
    /// <c>TAX_INDICATOR</c> / <c>SPECIAL_TAX_INDICATOR</c> to set. Special tax is tri-state like tax since 2026-10-18.</item>
    /// </list>
    /// The return value is what the mappers store in <c>Tax</c> / <c>SpecialTax</c>: an amount, or 1.0 for an indicator.
    /// A special-tax amount also sets <c>SpecialTaxAmount</c>.
    /// </summary>
    public static class LineItemTaxIndicator
    {
        // A yes mark under a special-tax (WET) column.
        private static readonly string[] YesMarks = { "y", "yes", "x", "t", "true", "*", "#", "✓", "✔", "√" };

        // A "no" mark, besides NON_TAX_KEYWORD's: what the old substring match caught by accident ("n" inside "No", "f"
        // inside "FR") and a bare dash.
        private static readonly string[] NoMarks = { "no", "nil", "fr", "exempt" };

        private static bool IsNo(string text) => text.Trim('-', ' ').Length == 0 || Has(text, ApplicationConstant.NON_TAX_KEYWORD) || Has(text, NoMarks);

        // A plain number: an optional currency, sign or brackets around digits, an optional trailing percent.
        private static readonly Regex Numeric = new(@"^\(?-?\s*(?:[A-Z]{0,3}\$|\u00A5)?\s*-?(?=[\d.,]*\d)(?:\d[\d,]*)?(?:\.\d+)?\s*-?\)?\s*(%)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static decimal ReadTax(string? taxString, LineItem item, string countryCode = ApplicationConstant.COUNTRY_CODES.AUSTRALIA)
        {
            if (string.IsNullOrWhiteSpace(taxString))
            {
                // Tax cell present but empty => unknown, let the processors infer.
                item.HasTax = null;
                return 0.0m;
            }
            string text = taxString.Trim().ToLowerInvariant();
            // Before the number: a WET rate is a keyword too ("41.9%", GST and WET together).
            if (Has(text, ApplicationConstant.WET_TAX_KEYWORD)) item.HasSpecialTax = true;
            if (ReadNumber(taxString, countryCode) is var (value, isRate))
            {
                // An explicit zero is confidently GST-free.
                item.HasTax = Math.Abs(value) > 0;
                return item.HasTax == true && isRate ? 1.0m : value;
            }
            if (IsNo(text))
            {
                item.HasTax = false;
                return 0.0m;
            }
            if (Has(text, ApplicationConstant.TAX_KEYWORD))
            {
                item.HasTax = true;
                return 1.0m;
            }
            item.HasTax = null;
            return 0.0m;
        }

        public static decimal ReadSpecialTax(string? taxString, LineItem item, string countryCode = ApplicationConstant.COUNTRY_CODES.AUSTRALIA)
        {
            if (item.HasSpecialTax == true || (!string.IsNullOrEmpty(taxString) && taxString.Trim().ToLowerInvariant() == "true"))
            {
                item.HasSpecialTax = true;
                return 1.0m;
            }
            if (string.IsNullOrWhiteSpace(taxString))
            {
                // An empty cell says nothing: unknown, like an empty tax cell (tri-state, 2026-10-18).
                item.HasSpecialTax = null;
                return 0.0m;
            }
            if (ReadNumber(taxString, countryCode) is var (value, isRate))
            {
                bool flagged = Math.Abs(value) > 0;
                item.HasSpecialTax = flagged;
                if (!flagged) return 0.0m;
                if (isRate) return 1.0m;
                item.SpecialTaxAmount = value;
                return value;
            }
            string text = taxString.Trim().ToLowerInvariant();
            if (IsNo(text))
            {
                item.HasSpecialTax = false;
                return 0.0m;
            }
            if (Has(text, ApplicationConstant.WET_TAX_KEYWORD) || Has(text, YesMarks))
            {
                item.HasSpecialTax = true;
                return 1.0m;
            }
            item.HasSpecialTax = null;
            return 0.0m;
        }

        /// <summary>The cell as a number, when it is one; <c>IsRate</c> when it ends in "%".</summary>
        private static (decimal Value, bool IsRate)? ReadNumber(string text, string countryCode)
        {
            var match = Numeric.Match(text.Trim());
            if (!match.Success) return null;
            var culture = ApplicationConstant.COUNTRY_CULTURE_INFOS.TryGetValue(countryCode, out var c) ? c : CultureInfo.InvariantCulture;
            decimal? value = ValueParser.ConvertToDecimal(text.Replace("%", string.Empty), culture);
            return value is decimal v ? (v, match.Groups[1].Success) : null;
        }

        // A keyword of one or two letters only as a whole word; longer keywords and symbols anywhere in the text.
        private static bool Has(string text, IEnumerable<string> keywords)
        {
            HashSet<string>? words = null;
            foreach (var keyword in keywords)
            {
                if (keyword.Length <= 2 && keyword.All(char.IsLetter))
                {
                    words ??= Regex.Split(text, @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).ToHashSet();
                    if (words.Contains(keyword)) return true;
                }
                else if (text.Contains(keyword, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
