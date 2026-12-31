using System.Globalization;
using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Processing
{
    /// <summary>
    /// Compares each calculated line with the figures printed on it, and sets <see cref="LineItemDb.IsAccurate"/>. A strategy
    /// that derives a quantity or a price always balances, so the totals alone don't show that a line contradicts itself.
    /// </summary>
    public static class LineAgreement
    {
        // One line's own rounding, as in PrintedAgreement.
        private const double MoneyTolerance = 0.02;

        /// <param name="specialTaxMultiply">What a strategy multiplies a special-tax (WET) line's price by.</param>
        public static void Mark(Invoice invoice, double specialTaxMultiply)
        {
            // Prices and line totals are each printed with tax or without, but the same way on every line: the way that
            // most lines agree with is the invoice's. Otherwise a total misprinted by exactly the tax would pass.
            bool[]? best = null;
            foreach (bool priceWithTax in new[] { false, true })
                foreach (bool totalWithTax in new[] { false, true })
                {
                    var agree = invoice.LineItems.Select(l => Agrees(l, priceWithTax, totalWithTax, invoice, specialTaxMultiply)).ToArray();
                    if (best == null || agree.Count(a => a) > best.Count(a => a)) best = agree;
                }
            for (int i = 0; i < invoice.LineItems.Count; i++) invoice.LineItems[i].IsAccurate = best![i];
        }

        // A figure that was not read contradicts nothing. Amounts only: a credit note may be printed in negatives.
        private static bool Agrees(LineItem line, bool priceWithTax, bool totalWithTax, Invoice invoice, double specialTaxMultiply)
        {
            if (line.Printed is not { } printed) return true;
            double quantity = Math.Abs(line.Quantity);
            double price = Math.Abs(priceWithTax ? line.UnitPriceTaxInclusive : line.UnitPriceTaxExclusive);
            double total = Math.Abs(totalWithTax ? line.LineTotalTaxInclusive : line.LineTotalTaxExclusive);
            double printedPrice = Math.Abs(printed.UnitPrice);
            // Special tax may be printed in the price or only added below; the strategies always add it.
            double[] shares = line.HasSpecialTax == true ? new[] { 1, 1 / specialTaxMultiply } : new[] { 1.0 };
            // A price printed as 3.33 may stand for 3.333, and the strategies round theirs too.
            double priceTolerance = Math.Max(HalfUnit(printedPrice), 0.5 * Math.Pow(10, -invoice.DecimalPointUnitPrice)) + 1e-9;

            if (printed.Quantity != 0)
            {
                double tolerance = 0.5 * Math.Pow(10, -invoice.DecimalPointQuantity);
                if (price > 0) tolerance = Math.Max(tolerance, MoneyTolerance / price);
                if (Math.Abs(quantity - Math.Abs(printed.Quantity)) > tolerance + 1e-9) return false;
            }
            // A price derived from the total carries the total's own half cent.
            double derived = priceTolerance + (quantity > 0 ? 0.005 / quantity : 0);
            if (printed.UnitPrice != 0 && !shares.Any(s => Math.Abs(price * s - printedPrice) <= derived)) return false;
            if (printed.LineTotal is { } printedTotal && printedTotal != 0)
            {
                double net = printed.HasDiscount ? 1 - Math.Abs(line.Discount) / 100 : 1, extras = Math.Abs(line.AdditionalFees) + Math.Abs(line.Freight);
                // Printed before or after the line's discount, with or without its own fees.
                var totals = from share in shares from discount in new[] { 1, net } from extra in new[] { 0, extras } select total * share * discount + extra;
                if (!totals.Any(t => Math.Abs(t - Math.Abs(printedTotal)) <= MoneyTolerance + 1e-9)) return false;
            }
            return true;
        }

        // Half of the last printed decimal, and of a cent at most.
        private static double HalfUnit(double value)
        {
            string text = ((decimal)Math.Min(value, 1e15)).ToString(CultureInfo.InvariantCulture);
            int point = text.IndexOf('.');
            return 0.5 * Math.Pow(10, -Math.Max(2, point < 0 ? 0 : text.Length - point - 1));
        }
    }
}
