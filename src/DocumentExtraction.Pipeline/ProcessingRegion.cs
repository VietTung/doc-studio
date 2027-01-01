using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Regions;

namespace DocumentExtraction.Pipeline
{
    /// <summary>
    /// The country, tax rate and culture a document is read and reconciled with: one answer for both steps. A country
    /// without a pack is <see cref="RegionPackRegistry.Universal"/>, never Australia.
    /// </summary>
    /// <param name="TaxRate">Percent. Unless the caller gave it, that of the document's own date (<see cref="On"/>).</param>
    /// <param name="RateGiven">The caller chose the rate.</param>
    /// <param name="IsAutomatic">No country was given: each document is to say which one it belongs to.</param>
    public sealed record ProcessingRegion(IRegionPack Pack, int TaxRate, bool RateGiven = false, bool IsAutomatic = false)
    {
        public string CountryCode => Pack.Code;
        public CultureInfo Culture => Pack.Culture;
        /// <summary>The country for a result; null when there is none.</summary>
        public string? RegionCode => Pack == RegionPackRegistry.Universal ? null : Pack.Code;

        /// <param name="country">A country code; empty is Australia, for the callers that always mean it.</param>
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
            if (RegionPackRegistry.TryGet(string.IsNullOrWhiteSpace(country) ? "AUS" : country, out var pack) && pack != RegionPackRegistry.Universal)
            {
                region = new ProcessingRegion(pack, taxRate ?? (int)pack.StandardRateOn(Today), taxRate != null);
                return true;
            }
            if (taxRate is not int rate)
            {
                error = $"No standard tax rate is known for country '{country}'. Send taxRate with it.";
                return false;
            }
            region = new ProcessingRegion(RegionPackRegistry.Universal, rate, true);
            return true;
        }

        public static ProcessingRegion Resolve(string? country, int? taxRate) =>
            TryResolve(country, taxRate, out var region, out var error) ? region : throw new ArgumentException(error);

        /// <summary>To be found from each document's own text.</summary>
        public static ProcessingRegion Automatic(int? taxRate = null) => new(RegionPackRegistry.Universal, taxRate ?? 0, taxRate != null, true);

        /// <summary>With the standard rate of a document's date. A rate the caller gave stays.</summary>
        public ProcessingRegion On(DateOnly? date) =>
            !RateGiven && date is { } day && Pack.Rates.Any(r => r.IsStandard && r.AppliesOn(day)) ? this with { TaxRate = (int)Pack.StandardRateOn(day) } : this;

        /// <summary>The country a document's text names, with its rate; this one, still automatic, when none or several fit.</summary>
        public ProcessingRegion FoundIn(string text, out string why) =>
            RegionPackRegistry.FromText(text, out why) is { } pack ? new ProcessingRegion(pack, RateGiven ? TaxRate : (int)pack.StandardRateOn(Today), RateGiven) : this;

        /// <summary>
        /// For one document: the rate of its date, and the detection read as the country's. Without a country the printed tax
        /// says the rate, when it is a whole percentage of the total before it.
        /// </summary>
        public ProcessingRegion For(ref AutoDetectResult detection)
        {
            var date = AutoExtraction.IssueDate(detection, Culture);
            detection = AutoExtraction.ForRegion(detection, Pack, date ?? Today);
            if (!IsAutomatic || RateGiven) return On(date);

            var fields = detection.HeaderFields;
            double Printed(HeaderField field) => Math.Abs(LineItemTableDetector.ParseNumber(fields.FirstOrDefault(f => f.Field == field)?.Value) ?? 0);
            double tax = Printed(HeaderField.TotalTax), net = Printed(HeaderField.TotalAmount) - tax, rate = net > 0 ? Math.Round(100 * tax / net) : 0;
            return this with { TaxRate = rate <= 100 && Math.Abs(net * rate / 100 - tax) <= (detection.WholeAmounts ? 1 : 0.05) ? (int)rate : 0 };
        }

        private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    }
}