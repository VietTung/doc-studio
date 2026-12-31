using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Pipeline
{
    /// <summary>
    /// The country, tax rate and culture a document is read and reconciled with: one answer for both steps. A country
    /// without rules here is <see cref="ApplicationConstant.COUNTRY_CODES.UNIVERSAL"/>, never Australia.
    /// </summary>
    public sealed record ProcessingRegion(string CountryCode, int TaxRate, CultureInfo Culture)
    {
        private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["AU"] = ApplicationConstant.COUNTRY_CODES.AUSTRALIA,
            ["NZ"] = ApplicationConstant.COUNTRY_CODES.NEWZEALAND,
            ["DE"] = ApplicationConstant.COUNTRY_CODES.GERMANY,
            ["VNM"] = ApplicationConstant.COUNTRY_CODES.VIETNAM,
            ["NO"] = ApplicationConstant.COUNTRY_CODES.NORWAY,
            ["NOR"] = ApplicationConstant.COUNTRY_CODES.NORWAY,
            ["JPN"] = ApplicationConstant.COUNTRY_CODES.JAPAN,
        };

        /// <param name="taxRate">The rate to use, 0 included; null takes the country's standard rate.</param>
        public static bool TryResolve(string? country, int? taxRate, [NotNullWhen(true)] out ProcessingRegion? region, [NotNullWhen(false)] out string? error)
        {
            region = null;
            error = null;
            if (taxRate is < 0 or > 100)
            {
                error = "taxRate must be between 0 and 100.";
                return false;
            }

            string code = string.IsNullOrWhiteSpace(country) ? ApplicationConstant.COUNTRY_CODES.AUSTRALIA : country.Trim().ToUpperInvariant();
            if (Aliases.TryGetValue(code, out var alias)) code = alias;
            if (ApplicationConstant.COUNTRY_CULTURE_INFOS.TryGetValue(code, out var known))
            {
                region = new ProcessingRegion(code, taxRate ?? (int)ApplicationConstant.DEFAULT_COUNTRY_TAX_RATE[known], known);
                return true;
            }

            var (standardRate, culture) = code switch
            {
                "UK" or "GB" or "GBR" => ((int?)20, "en-GB"),
                "US" or "USA" => (0, "en-US"),
                // Day-first dates and a decimal point, as before.
                _ => (null, ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.AUSTRALIA),
            };
            if ((taxRate ?? standardRate) is not int rate)
            {
                error = $"No standard tax rate is known for country '{country}'. Send taxRate with it.";
                return false;
            }
            region = new ProcessingRegion(ApplicationConstant.COUNTRY_CODES.UNIVERSAL, rate, CultureInfo.GetCultureInfo(culture));
            return true;
        }

        public static ProcessingRegion Resolve(string? country, int? taxRate) =>
            TryResolve(country, taxRate, out var region, out var error) ? region : throw new ArgumentException(error);
    }
}
