using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Regions.Packs
{
    /// <summary>
    /// Countries with a rate and a culture only, as they were before the packs. Their rules have not been looked up: the
    /// rates have no dates or sources, and a document that mixes rates goes to a person.
    /// </summary>
    internal static class OtherPacks
    {
        internal static readonly RegionPack NewZealand = new(ApplicationConstant.COUNTRY_CODES.NEWZEALAND, "New Zealand", "en-NZ")
        {
            Aliases = new[] { "NZ" }, Currency = "NZD", Rates = Standard("GST", ApplicationConstant.DEFAULT_TAX_RATE.NZL), Hints = new[] { @"\bNZD\b|\bNZ\$" },
        };

        internal static readonly RegionPack UnitedKingdom = new("UK", "United Kingdom", "en-GB")
        {
            Aliases = new[] { "GB", "GBR" }, Currency = "GBP", Rates = Standard("VAT", 20), Hints = new[] { @"\bGBP\b|£" },
        };

        // Sales tax differs by state and city, so there is no rate to assume. Dollars alone don't tell this country.
        internal static readonly RegionPack UnitedStates = new("US", "United States", "en-US") { Aliases = new[] { "USA" }, Currency = "USD" };

        internal static readonly RegionPack Germany = new(ApplicationConstant.COUNTRY_CODES.GERMANY, "Germany", "de-DE")
        {
            Aliases = new[] { "DE" }, Currency = "EUR", Rates = Standard("VAT", ApplicationConstant.DEFAULT_TAX_RATE.DEU, ApplicationConstant.DEFAULT_TAX_RATE.DEU_SPECIAL),
            Hints = new[] { @"\bMwSt\b|\bUSt\b|Umsatzsteuer|Mehrwertsteuer" },
        };

        internal static readonly RegionPack Vietnam = new(ApplicationConstant.COUNTRY_CODES.VIETNAM, "Vietnam", "vi-VN")
        {
            Aliases = new[] { "VNM" }, Currency = "VND", CurrencyDecimalPlaces = 0,
            Rates = Standard("VAT", ApplicationConstant.DEFAULT_TAX_RATE.VNM, ApplicationConstant.DEFAULT_TAX_RATE.VNM_SPECIAL), Hints = new[] { @"\bVND\b|₫" },
        };

        internal static readonly RegionPack Norway = new(ApplicationConstant.COUNTRY_CODES.NORWAY, "Norway", "nb-NO")
        {
            Aliases = new[] { "NO", "NOR" }, Currency = "NOK",
            Rates = Standard("VAT", ApplicationConstant.DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE, ApplicationConstant.DEFAULT_TAX_RATE.NORWAY_FOOD_RATE), Hints = new[] { @"\bNOK\b" },
        };

        private static TaxRateRule[] Standard(string code, decimal rate, params decimal[] reduced) =>
            reduced.Select(r => new TaxRateRule(code + "-R", r)).Prepend(new TaxRateRule(code, rate, IsStandard: true)).ToArray();
    }
}