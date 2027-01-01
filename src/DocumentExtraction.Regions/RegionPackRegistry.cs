using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Regions.Packs;

namespace DocumentExtraction.Regions
{
    /// <summary>Every country there is a pack for, and which one a page's text points to.</summary>
    public static class RegionPackRegistry
    {
        /// <summary>No country's rules: used when a document does not show which country's tax it has.</summary>
        public static IRegionPack Universal { get; } = new RegionPack(ApplicationConstant.COUNTRY_CODES.UNIVERSAL, "Other country", "en-AU") { Aliases = new[] { "*" } };

        /// <summary>The countries, in the order a list shows them.</summary>
        public static IReadOnlyList<IRegionPack> Countries { get; } = new[]
        {
            AustraliaPack.Pack, SingaporePack.Pack, JapanPack.Pack, OtherPacks.NewZealand, OtherPacks.UnitedKingdom, OtherPacks.UnitedStates,
            OtherPacks.Germany, OtherPacks.Vietnam, OtherPacks.Norway,
        };

        private static readonly Dictionary<string, IRegionPack> ByCode = Countries.Append(Universal)
            .SelectMany(p => p.Aliases.Append(p.Code).Select(code => (code, p))).ToDictionary(x => x.code, x => x.p, StringComparer.OrdinalIgnoreCase);

        private static readonly (IRegionPack Pack, Regex[] Hints)[] HintsByPack =
            Countries.Select(p => (p, p.Hints.Select(h => new Regex(h, RegexOptions.Compiled | RegexOptions.CultureInvariant)).ToArray())).ToArray();

        /// <summary>The pack of a code ("AUS", "AU"); false for a country without one.</summary>
        public static bool TryGet(string? code, [NotNullWhen(true)] out IRegionPack? pack)
        {
            pack = null;
            return !string.IsNullOrWhiteSpace(code) && ByCode.TryGetValue(code.Trim(), out pack);
        }

        /// <summary>
        /// The one country a document's text points to, by a tax number with right check digits and by currency and language;
        /// null when nothing does, or when two countries fit. <paramref name="why"/> says what was found either way.
        /// </summary>
        public static IRegionPack? FromText(string text, out string why)
        {
            var byId = Countries.Where(p => p.TaxId?.FindIn(text).Any(m => m.IsVerified) == true).ToList();
            var byHint = HintsByPack.Where(p => p.Hints.Any(h => h.IsMatch(text))).Select(p => p.Pack).ToList();
            string Names(IEnumerable<IRegionPack> packs) => string.Join(", ", packs.Select(p => p.Name));

            var both = byId.Intersect(byHint).ToList();
            var found = both.Count == 1 ? both : byId.Union(byHint).ToList();
            why = found.Count switch
            {
                0 => "Nothing on the pages says which country's tax this is.",
                1 => $"{Names(found)}, by its {(byId.Contains(found[0]) ? "tax number" : "currency or language")}.",
                _ => $"The pages point to more than one country: {Names(found)}.",
            };
            return found.Count == 1 ? found[0] : null;
        }
    }
}