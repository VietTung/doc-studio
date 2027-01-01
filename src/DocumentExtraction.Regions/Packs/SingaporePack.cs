using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Regions;

namespace DocumentExtraction.Regions.Packs
{
    /// <summary>
    /// Singapore. GST may be worked out per line or on the total, to the nearest cent, and the bill may then be rounded to
    /// five cents up or down (IRAS, GST: General Guide for Businesses). Supplies without GST are shown apart.
    /// </summary>
    internal static class SingaporePack
    {
        private const string RatesUrl = "https://www.iras.gov.sg/taxes/goods-services-tax-(gst)/charging-gst-(output-tax)/when-to-charge-goods-and-services-tax-(gst)/prevailing-rate-of-9";

        private static TaxRateRule Standard(decimal rate, DateOnly from, DateOnly? to) =>
            new("SR", rate, from, to, IsStandard: true, SourceUrl: RatesUrl, LineMarks: new[] { "SR" });

        internal static readonly RegionPack Pack = new("SG", "Singapore", "en-SG")
        {
            Aliases = new[] { "SGP" },
            Currency = "SGD",
            TaxId = new SingaporeGstScheme(),
            Rates = new[]
            {
                Standard(7, new(2007, 7, 1), new(2022, 12, 31)), Standard(8, new(2023, 1, 1), new(2023, 12, 31)), Standard(9, new(2024, 1, 1), null),
                new TaxRateRule("ZR", 0, LineMarks: new[] { "ZR", "ZERO-RATED", "ZERO RATED" }),
                new TaxRateRule("ES", 0, LineMarks: new[] { "ES", "EXEMPT" }),
                new TaxRateRule("OS", 0, LineMarks: new[] { "OS", "OUT OF SCOPE", "OUT-OF-SCOPE" }),
            },
            CashRounding = 0.05m,
            Hints = new[] { @"\bSGD\b|(?<![A-Z])S\$", SingaporeGstScheme.Pattern },
            StrategyIds = RegionPack.ByRateFirst,
            IsResearched = true,
        };
    }

    /// <summary>A GST registration number, known by its label. No check digit is published here, so it is never verified.</summary>
    public sealed class SingaporeGstScheme : ITaxIdScheme
    {
        internal const string Pattern = @"(?i:GST\s*Reg(?:istration|n|\.)?\s*(?:No\.?|Number)?)\s*[:#.]?\s*(?<id>M[0-9A-Z]-?\d{7}-?[0-9A-Z]|\d{8,9}[A-Z]|[RST]\d{2}[A-Z]{2}\d{4}[A-Z])\b";
        private static readonly Regex Number = new(Pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public string Name => "GST Reg No";
        public IEnumerable<TaxIdMatch> FindIn(string text) => Number.Matches(text).Select(m => new TaxIdMatch(m.Groups["id"].Value, false));
    }
}