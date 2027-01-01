using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Regions.Packs
{
    internal static class AustraliaPack
    {
        // Its example has both rates.
        private const string WetUrl = "https://www.ato.gov.au/businesses-and-organisations/gst-excise-and-indirect-taxes/wine-equalisation-tax/about-wet";

        internal static readonly RegionPack Pack = new(ApplicationConstant.COUNTRY_CODES.AUSTRALIA, "Australia", "en-AU")
        {
            Aliases = new[] { "AU" },
            Currency = "AUD",
            TaxId = new AbnScheme(),
            Rates = new TaxRateRule[]
            {
                new("GST", ApplicationConstant.DEFAULT_TAX_RATE.AUS, IsStandard: true, SourceUrl: WetUrl),
                new("WET", ApplicationConstant.DEFAULT_TAX_RATE.WET, IsExcise: true, SourceUrl: WetUrl),
            },
            IsResearched = true,
            Hints = new[] { @"\bAUD\b|\bAU?\$" },
        };
    }

    /// <summary>The Australian business number: 11 digits, checked modulo 89.</summary>
    public sealed class AbnScheme : ITaxIdScheme
    {
        private static readonly Regex Candidate = new(@"(?<!\d[ -]?)\d{2}[ -]?\d{3}[ -]?\d{3}[ -]?\d{3}(?![ -]?\d)", RegexOptions.Compiled);
        private static readonly int[] Weights = { 10, 1, 3, 5, 7, 9, 11, 13, 15, 17, 19 };

        public string Name => "ABN";

        // Of eleven digits that are something else, one in 89 passes too: the label has to be there as well.
        public IEnumerable<TaxIdMatch> FindIn(string text) => !Regex.IsMatch(text, @"\bA\.?\s?B\.?\s?N\b", RegexOptions.IgnoreCase) ? Array.Empty<TaxIdMatch>()
            : Candidate.Matches(text).Select(m => new string(m.Value.Where(char.IsAsciiDigit).ToArray())).Where(IsValid).Distinct().Select(v => new TaxIdMatch(v, true));

        /// <param name="digits">Without spaces.</param>
        public static bool IsValid(string digits) => digits.Length == 11 && digits.All(char.IsAsciiDigit)
            && digits.Select((c, i) => (c - '0' - (i == 0 ? 1 : 0)) * Weights[i]).Sum() % 89 == 0;
    }
}