using System.Globalization;
using DocumentExtraction.Domain.Regions;

namespace DocumentExtraction.Regions
{
    /// <summary>A pack as plain data.</summary>
    internal sealed record RegionPack(string Code, string Name, string CultureName) : IRegionPack
    {
        /// <summary>Tax without a country: exclusive and inclusive, each as printed, with the quantity or with the price worked out.</summary>
        internal static readonly string[] CoreStrategies =
        {
            "TaxExclusive", "TaxInclusive", "TaxExclusiveCalculateQuantity", "TaxInclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice", "TaxInclusiveCalculateUnitPrice",
        };
        /// <summary>For a country with several rates or a choice of rounding: the tax per rate, exactly as printed, goes first.</summary>
        internal static readonly string[] ByRateFirst = CoreStrategies.Prepend("TaxByRate").ToArray();

        public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();
        public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(CultureName);
        public string? Currency { get; init; }
        public int CurrencyDecimalPlaces { get; init; } = 2;
        public ITaxIdScheme? TaxId { get; init; }
        public IReadOnlyList<TaxRateRule> Rates { get; init; } = Array.Empty<TaxRateRule>();
        public IReadOnlyList<TaxRoundingMethod> AllowedRounding { get; init; } = new TaxRoundingMethod[]
        {
            new(TaxRoundingScope.DocumentTotal, TaxRoundingMode.HalfUp), new(TaxRoundingScope.PerLine, TaxRoundingMode.HalfUp),
        };
        public decimal? CashRounding { get; init; }
        public RegionWords? Words { get; init; }
        public IReadOnlyList<string> Hints { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> StrategyIds { get; init; } = CoreStrategies;
        public bool IsResearched { get; init; }
    }
}