using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Util
{
    public class CurrencyStringFinder : IStringFinder
    {
        // An amount within text: not anchored, since it follows a keyword and a separator ("Total: 123.45"). A digit,
        // comma or point right before, or a digit (or ".digit") right after, means it is part of a longer number or a
        // date such as 12.05.2026. Until 2026-10-20 the
        // pattern was anchored (^...$), so the keyword search never matched and the total, GST, freight, discount,
        // rounding and additional-fee sections only read a region whose whole text was the amount.
        private const string AmountPattern = @"(?<![\d.,])[+-]?[0-9]{1,3}(?:,?[0-9]{3})*\.[0-9]{2}(?!\.?\d)";
        //private string pattern = @"-?(([0-9]{1,3},)?([0-9]{3},)*[0-9]{3}|[0-9]+)(.[0-9][0-9])?";  // match format for currency

        public FindStringResult FindText(string text, string keywords, int startat = 0)
        {
            // Lazy separator, so a minus sign after the keyword stays with the amount ("Discount: -5.00").
            FindStringResult result = TextHelper.FindFollowingString(text,
                                keywords,
                                s => @"\b(" + s + @")\W+?(" + AmountPattern + ")",
                                RegexOptions.IgnoreCase,
                                startat);
            if(!result.Found) // no keywords
            {
                string match = FindAmountWithoutKeyword(text, startat);
                if (!string.IsNullOrEmpty(match))
                    result = new FindStringResult() { Found = true, Keyword = "", Text = match };
            }

            return result;
        }

        /// <summary>
        /// Without a keyword: the region's text when it is just an amount (the legacy rule, now ignoring surrounding
        /// whitespace), else its only amount. Several amounts and no keyword is ambiguous: nothing is picked.
        /// </summary>
        private static string FindAmountWithoutKeyword(string text, int startat)
        {
            if (string.IsNullOrEmpty(text) || startat >= text.Length) return string.Empty;
            string rest = text.Substring(startat).Trim();
            if (Regex.IsMatch(rest, "^" + AmountPattern + "$")) return rest;
            var amounts = Regex.Matches(rest, AmountPattern);
            return amounts.Count == 1 ? amounts[0].Value : string.Empty;
        }
    }
}
