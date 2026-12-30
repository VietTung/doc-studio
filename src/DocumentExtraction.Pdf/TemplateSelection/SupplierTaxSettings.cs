using System.Globalization;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Pdf.TemplateSelection
{
    /// <summary>What a supplier's record says about how its invoices are read: its country and its tax percentage.</summary>
    /// <param name="Country">The supplier's country code (<see cref="ApplicationConstant.COUNTRY_CODES"/>), if set.</param>
    /// <param name="TaxPercentage">The supplier's own tax percentage; 0 or null when not set.</param>
    public sealed record SupplierRecord(string? Country, int? TaxPercentage);

    /// <summary>The tax rate and culture a template runs with.</summary>
    public sealed record SupplierTaxSettings(int TaxRate, CultureInfo Culture)
    {
        /// <summary>en-AU and the Australian rate: used when there is no supplier data.</summary>
        public static SupplierTaxSettings Default { get; } =
            new(ApplicationConstant.DEFAULT_TAX_RATE.AUS, CultureInfo.GetCultureInfo(ApplicationConstant.COUNTRY_CULTURE_INFO_CODES.AUSTRALIA));

        /// <summary>
        /// From the supplier's record (the user's rule, 2026-10-16), falling back to <see cref="Default"/>:
        /// <list type="bullet">
        /// <item>culture: the supplier's country; en-AU when it has none or it isn't a known country;</item>
        /// <item>tax rate: the supplier's own tax percentage when set; otherwise the default rate of that country;
        /// otherwise the Australian rate.</item>
        /// </list>
        /// </summary>
        public static SupplierTaxSettings From(SupplierRecord? supplier)
        {
            if (supplier == null) return Default;
            var culture = !string.IsNullOrWhiteSpace(supplier.Country)
                          && ApplicationConstant.COUNTRY_CULTURE_INFOS.TryGetValue(supplier.Country.Trim(), out var known)
                ? known
                : Default.Culture;
            int taxRate = supplier.TaxPercentage is > 0
                ? supplier.TaxPercentage.Value
                : ApplicationConstant.DEFAULT_COUNTRY_TAX_RATE.TryGetValue(culture, out var countryRate) ? (int)Math.Round(countryRate) : Default.TaxRate;
            return new SupplierTaxSettings(taxRate, culture);
        }
    }
}
