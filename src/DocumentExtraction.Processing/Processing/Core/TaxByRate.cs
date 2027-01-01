using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Regions;
using TaxSubtotal = DocumentExtraction.Domain.Documents.TaxSubtotal;

namespace DocumentExtraction.Processing.Core
{
    /// <summary>
    /// For invoices that mix tax rates, and for countries where the seller chooses how to round. Every line goes to the
    /// amount of its rate; the tax of each rate is then worked out with and without tax in the prices, and with every
    /// rounding the country allows, until one gives exactly the printed tax and total. There is no tolerance: a figure that
    /// is one unit off, or a line whose rate the page does not tell, gives no result, and a person looks at it.
    /// </summary>
    public class TaxByRate : BaseLogicClass
    {
        private static readonly NLog.Logger Log = NLog.LogManager.GetCurrentClassLogger();
        private static readonly TaxRoundingMethod[] Nearest = { new(TaxRoundingScope.DocumentTotal, TaxRoundingMode.HalfUp), new(TaxRoundingScope.PerLine, TaxRoundingMode.HalfUp) };

        /// <param name="Amount">After the line's discount, on the basis the page prints.</param>
        private sealed record Figure(LineItem Item, decimal DiscountPercent, decimal Amount);
        /// <param name="Base">Without tax.</param>
        private sealed record Bucket(decimal Rate, decimal Base, decimal Tax);
        private sealed record Fitting(bool Inclusive, TaxRoundingMethod Method, IReadOnlyList<Bucket> Buckets, decimal Discount, decimal Freight, decimal FreightRate, decimal Rounding, decimal?[] LineRates);

        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            InitializeDefaults(data, logBuilder, additionalParam, Log);
            RegionPackRegistry.TryGet(data.CountryCode, out var pack);
            var figures = Figures(data, pack, logBuilder, out decimal unit);
            string problem = "No line has a quantity, a price and a total.";
            var fit = figures.Count == 0 ? null : Find(data, pack, figures, unit, out problem);
            if (fit == null)
            {
                logBuilder.AppendWarning("Tax by rate: " + problem);
                data.LineItems = new List<LineItem>();
                return data;
            }
            Apply(data, figures, fit, unit);
            logBuilder.AppendInfo($"Tax by rate: prices {(fit.Inclusive ? "with" : "without")} tax, rounded {Describe(fit.Method)}; "
                + string.Join(", ", fit.Buckets.Select(b => FormattableString.Invariant($"{b.Rate:0.##}% of {b.Base:0.##} is {b.Tax:0.##}"))) + ".");
            return data;
        }

        /// <summary>How a method rounds, for a person: "down, once for each rate".</summary>
        public static string Describe(TaxRoundingMethod method) =>
            (method.Mode switch { TaxRoundingMode.Down => "down", TaxRoundingMode.Up => "up", _ => "to the nearest" }) + ", "
            + (method.Scope switch { TaxRoundingScope.PerLine => "on each line", TaxRoundingScope.PerRatePerDocument => "once for each rate", _ => "once for the document" });

        // The lines' amounts as printed. One that differs from quantity x price by more than rounding keeps its own figures
        // and is marked later; the totals then don't fit it either.
        private List<Figure> Figures(Invoice data, IRegionPack? pack, LogHelper logBuilder, out decimal unit)
        {
            var usable = new List<LineItem>();
            foreach (var item in data.LineItems)
            {
                item.ProductCode ??= string.Empty;
                item.Description ??= string.Empty;
                item.ExcludeFromCalculations = string.IsNullOrWhiteSpace(item.ProductCode + item.Description) || item.Quantity == 0 || item.UnitPrice == 0 || item.LineTotal == 0;
                if (item.ExcludeFromCalculations) logBuilder.AppendWarning($"Line item {item.ProductCode} {item.Description} misses its name, quantity, unit price or total");
                else usable.Add(item);
            }
            // A country without cents may still invoice in a currency that has them.
            bool cents = (pack?.CurrencyDecimalPlaces ?? 2) > 0 || usable.Any(i => decimal.Truncate(i.LineTotal) != i.LineTotal) || decimal.Truncate(data.TotalAmount) != data.TotalAmount;
            unit = cents ? 0.01m : 1m;
            decimal step = unit;
            return usable.Select(item =>
            {
                decimal percent = GetDiscountPercentage(data, item);
                decimal net = item.Quantity * item.UnitPrice * (1 - percent / 100), printed = item.Printed?.LineTotal is { } p && p != 0 ? p : item.LineTotal;
                // A price printed to the cent may stand for a longer one. A line may be rounded up or down where there are no cents.
                decimal off = Math.Max(cents ? 0.005m : 1m, cents ? Math.Abs(item.Quantity) * 0.005m : 0);
                return new Figure(item, percent, Math.Abs(printed - net) <= off ? printed : Round(net, step, TaxRoundingMode.HalfUp));
            }).ToList();
        }

        private Fitting? Find(Invoice data, IRegionPack? pack, List<Figure> figures, decimal unit, out string problem)
        {
            var printed = data.Printed ?? PrintedTotals.From(data);
            var summary = data.PrintedTaxSubtotals ?? Array.Empty<TaxSubtotal>();
            if (printed.TotalAmount == 0) { problem = "no total was read."; return null; }
            var rates = RatesOf(figures, data, pack, summary);
            bool taxPrinted = printed.TotalTax != 0 || summary.Any(s => s.RatePercent != 0) || printed.IsTaxInclusive;
            var choices = new List<decimal?[]>();
            if (rates.All(r => r != null)) choices.Add(rates);
            // A seller that is not registered for the tax charges none.
            if (!taxPrinted && figures.All(f => f.Item.HasTax != true && f.Item.TaxRatePercent is null or 0)) choices.Add(rates.Select(_ => (decimal?)0).ToArray());
            if (choices.Count == 0) { problem = "the page has more than one rate and does not say which one each line has."; return null; }

            foreach (var lineRates in choices)
                foreach (bool inclusive in printed.IsTaxInclusive ? new[] { true, false } : new[] { false, true })
                    foreach (var extras in Extras(data, lineRates, inclusive, unit))
                        foreach (var method in pack?.AllowedRounding ?? Nearest)
                            if (Fit(figures, lineRates, extras, inclusive, method) is { } fit) { problem = string.Empty; return fit; }
            problem = "no allowed rounding gives the printed tax and total from these lines.";
            return null;

            Fitting? Fit(List<Figure> lines, decimal?[] lineRates, (decimal Discount, decimal DiscountRate, decimal Freight, decimal FreightRate) extra, bool inclusive, TaxRoundingMethod method)
            {
                var parts = lines.Select((f, i) => (Rate: lineRates[i]!.Value, f.Amount)).ToList();
                if (extra.Freight != 0) parts.Add((extra.FreightRate, extra.Freight));
                if (extra.Discount != 0) parts.Add((extra.DiscountRate, -extra.Discount));

                decimal TaxOf(decimal amount, decimal rate) => inclusive ? amount * rate / (100 + rate) : amount * rate / 100;
                var groups = parts.GroupBy(p => p.Rate).OrderByDescending(g => g.Key).ToList();
                var taxes = groups.Select(g => method.Scope == TaxRoundingScope.PerLine ? g.Sum(p => Round(TaxOf(p.Amount, g.Key), unit, method.Mode))
                    : method.Scope == TaxRoundingScope.PerRatePerDocument ? Round(TaxOf(g.Sum(p => p.Amount), g.Key), unit, method.Mode) : TaxOf(g.Sum(p => p.Amount), g.Key)).ToList();
                if (method.Scope == TaxRoundingScope.DocumentTotal)
                {
                    // Rounded once; what the single rates are off goes to the highest.
                    decimal whole = Round(taxes.Sum(), unit, method.Mode);
                    for (int i = 1; i < taxes.Count; i++) taxes[i] = Round(taxes[i], unit, TaxRoundingMode.HalfUp);
                    taxes[0] = whole - taxes.Skip(1).Sum();
                }
                var buckets = groups.Select((g, i) => new Bucket(g.Key, g.Sum(p => p.Amount) - (inclusive ? taxes[i] : 0), taxes[i])).ToList();

                decimal tax = buckets.Sum(b => b.Tax), total = buckets.Sum(b => b.Base + b.Tax), rounding = printed.TotalAmount - total;
                bool Same(decimal a, decimal b) => Math.Abs(a - b) < unit / 2;
                bool toCash = pack?.CashRounding is { } cash && printed.TotalAmount % cash == 0 && Math.Abs(rounding) < cash;
                if (!Same(rounding, 0) && !toCash) return null;
                if (printed.TotalTax != 0 ? !Same(tax, printed.TotalTax) : inclusive && tax != 0 && !summary.Any(s => s.TaxAmount is not null and not 0)) return null;
                foreach (var line in summary)
                {
                    // Zero-rated, exempt and out of scope may each have a line of their own.
                    decimal baseOf = buckets.Where(b => b.Rate == line.RatePercent).Sum(b => b.Base), taxOf = buckets.Where(b => b.Rate == line.RatePercent).Sum(b => b.Tax);
                    decimal? expected = line.RatePercent == 0 ? summary.Where(s => s.RatePercent == 0).Sum(s => s.TaxableBase) : line.TaxableBase;
                    if (line.TaxAmount is { } t && !Same(t, taxOf)) return null;
                    if (line.TaxableBase != null && expected is { } e && !(line.BaseIncludesTax != true && Same(e, baseOf)) && !(line.BaseIncludesTax != false && Same(e, baseOf + taxOf))) return null;
                }
                return new Fitting(inclusive, method, buckets, extra.Discount, extra.Freight, extra.FreightRate, rounding, lineRates);
            }
        }

        // The rate of each line: what it prints, its printed tax, else the only rate there is, else the standard one beside
        // lines that are marked. Null when that is a guess.
        private decimal?[] RatesOf(List<Figure> figures, Invoice data, IRegionPack? pack, IReadOnlyList<TaxSubtotal> summary)
        {
            var listed = summary.Where(s => s.TaxableBase != 0 && !(s.TaxableBase == null && s.TaxAmount == 0)).Select(s => s.RatePercent).Distinct().ToList();
            decimal standard = TaxRate;
            var known = figures.Select(f => f.Item.TaxRatePercent ?? (f.Item.HasTax == false ? 0 : FromAmount(f))).ToArray();
            bool marked = known.Any(r => r != null);
            decimal? rest = listed.Count == 1 ? listed[0] : listed.Count == 0 ? standard
                : listed.Except(known.OfType<decimal>()).ToList() is { Count: 1 } left ? left[0]
                : marked && listed.Contains(standard) ? standard : null;
            return known.Select((r, i) => r ?? (figures[i].Item.HasTax == true && rest == 0 ? null : rest)).ToArray();

            // A tax amount printed on the line gives its rate away.
            decimal? FromAmount(Figure f)
            {
                decimal tax = Math.Abs(f.Item.Tax), amount = Math.Abs(f.Amount);
                if (tax == 0 || amount == 0) return null;
                var fitting = listed.Append(standard).Concat(pack?.RatesOn(data.InvoiceDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : data.InvoiceDate).Where(r => !r.IsExcise).Select(r => r.RatePercent) ?? Array.Empty<decimal>())
                    .Distinct().Where(r => r != 0 && (Math.Abs(amount * r / 100 - tax) <= 0.01m || Math.Abs(amount * r / (100 + r) - tax) <= 0.01m)).ToList();
                return fitting.Count == 1 ? fitting[0] : null;
            }
        }

        // Freight and a discount among the totals belong to some rate, which the page may not say: every one is tried.
        // Extraction gives both without tax.
        private IEnumerable<(decimal Discount, decimal DiscountRate, decimal Freight, decimal FreightRate)> Extras(Invoice data, decimal?[] lineRates, bool inclusive, decimal unit)
        {
            decimal WithTax(decimal amount, decimal rate) => inclusive ? Round(amount * (1 + rate / 100), unit, TaxRoundingMode.HalfUp) : amount;
            var rates = lineRates.OfType<decimal>().Distinct().OrderByDescending(r => r).ToArray();
            decimal[] freightRates = data.Freight == 0 ? new[] { 0m } : data.FreightTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE ? rates.Where(r => r != 0).ToArray()
                : data.FreightTaxType == (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX ? new[] { 0m } : rates.Append(0).Distinct().ToArray();
            foreach (decimal freightRate in freightRates)
                foreach (decimal discountRate in data.TotalDiscount == 0 ? new[] { 0m } : rates)
                    yield return (WithTax(data.TotalDiscount, discountRate), discountRate, WithTax(data.Freight, freightRate), freightRate);
        }

        private static void Apply(Invoice data, List<Figure> figures, Fitting fit, decimal unit)
        {
            data.IsSubtotalTaxInclusive = fit.Inclusive;
            for (int i = 0; i < figures.Count; i++)
            {
                var (item, percent, amount) = figures[i];
                decimal rate = fit.LineRates[i]!.Value, multiply = 1 + rate / 100, share = 1 - percent / 100;
                // Line totals are kept before the line's own discount, as the other strategies keep them.
                decimal gross = share == 0 ? item.Quantity * item.UnitPrice : amount / share;
                item.TaxRatePercent = rate;
                item.HasTax = rate != 0;
                item.Discount = percent;
                item.DiscountAmount = gross - amount;
                item.UnitPriceTaxExclusive = fit.Inclusive ? item.UnitPrice / multiply : item.UnitPrice;
                item.UnitPriceTaxInclusive = fit.Inclusive ? item.UnitPrice : item.UnitPrice * multiply;
                item.LineTotalTaxExclusive = fit.Inclusive ? gross / multiply : gross;
                item.LineTotalTaxInclusive = fit.Inclusive ? gross : gross * multiply;
                item.Tax = (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * share;
                item.LineTotal = Round(item.LineTotalTaxInclusive * share, unit, TaxRoundingMode.HalfUp);
            }
            data.LineItems = figures.Select(f => f.Item).ToList();
            data.TotalTax = fit.Buckets.Sum(b => b.Tax);
            // The tax-exclusive figures of freight and discount, as they came.
            decimal freightBase = fit.Inclusive ? Round(fit.Freight / (1 + fit.FreightRate / 100), unit, TaxRoundingMode.HalfUp) : fit.Freight;
            data.TaxExclusiveFreight = data.Freight = freightBase;
            data.TaxInclusiveFreight = fit.Inclusive ? fit.Freight : Round(fit.Freight * (1 + fit.FreightRate / 100), unit, TaxRoundingMode.HalfUp);
            data.SubTotal = fit.Buckets.Sum(b => b.Base) - freightBase;
            data.CalculatedLinesTotal = data.SubTotal.Value + data.TotalDiscount;
            data.RoundingAmount = fit.Rounding;
            data.TaxSubtotals = fit.Buckets.Select(b => new TaxSubtotal(Code(data, b.Rate), b.Rate, b.Base, b.Tax, false)).ToList();
            data.TaxRounding = fit.Method;
        }

        private static string Code(Invoice data, decimal rate) =>
            data.PrintedTaxSubtotals?.FirstOrDefault(s => s.RatePercent == rate)?.Code
            ?? (RegionPackRegistry.TryGet(data.CountryCode, out var pack) ? pack.RatesOn(data.InvoiceDate).FirstOrDefault(r => r.RatePercent == rate && !r.IsExcise)?.Code : null) ?? "TAX";

        /// <summary>To a whole number of units. Down and up are toward and away from zero, so a credit note rounds as its invoice did.</summary>
        internal static decimal Round(decimal value, decimal unit, TaxRoundingMode mode)
        {
            // What is left of a division ("8.0000…01") is not a fraction to round up.
            decimal units = Math.Round(Math.Abs(value) / unit, 9);
            units = mode switch { TaxRoundingMode.Down => Math.Floor(units), TaxRoundingMode.Up => Math.Ceiling(units), _ => Math.Round(units, MidpointRounding.AwayFromZero) };
            return Math.Sign(value) * units * unit;
        }

        /// <summary>Nothing is worked out again: the figures already are the printed ones.</summary>
        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            if (data.LineItems.Count == 0) return data;
            LineAgreement.Mark(data, 1);
            data.Confidence = InvoiceConfidence.Explain(data).Confidence;
            if (data.DocType == DocumentType.Type.CreditNote && data.TotalAmount < 0)
            {
                ConvertNegativeCreditNote(data);
                data.TaxSubtotals = data.TaxSubtotals?.Select(s => s with { TaxableBase = -s.TaxableBase, TaxAmount = -s.TaxAmount }).ToList();
                // Here the subtotal is the lines less the discount, and follows them.
                data.SubTotal = Math.Abs(data.SubTotal ?? 0);
            }
            return data;
        }
    }
}