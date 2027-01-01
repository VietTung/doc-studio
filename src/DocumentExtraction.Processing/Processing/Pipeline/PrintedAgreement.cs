using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Processing.Pipeline
{
    /// <summary>
    /// How well a strategy's result agrees with the invoice as printed: what decides between several strategies that all
    /// balance to the total. Smaller is better, compared part by part; equal results keep the order they ran in.
    /// </summary>
    /// <param name="Misses">How many printed totals (total, tax, subtotal) the result does not reproduce.</param>
    /// <param name="DerivesALineFigure">1 when the strategy replaces the printed quantity or unit price with its own.</param>
    /// <param name="WrongBasis">1 when the page was read as tax-inclusive and the strategy treats it as exclusive.</param>
    public readonly record struct PrintedAgreement(int Misses, int DerivesALineFigure, int WrongBasis) : IComparable<PrintedAgreement>
    {
        // Each line's own rounding may move a total by a cent or two; that must not favour a strategy that derives a
        // figure, since a derived figure always fits.
        private const decimal TolerancePerLine = 0.02m;

        /// <summary>Nothing that runs later can agree better.</summary>
        public bool IsPerfect => this == default;

        public static PrintedAgreement Of(Invoice result, string strategy)
        {
            var printed = result.Printed ?? PrintedTotals.From(result);
            decimal tolerance = TolerancePerLine * (result.LineItems.Count + 1);
            // Amounts only: a negative credit note is restated in positives.
            bool Near(decimal a, decimal b) => Math.Abs(Math.Abs(a) - Math.Abs(b)) <= tolerance + 1e-9m;

            int misses = Math.Abs(result.RoundingAmount) > tolerance + 1e-9m ? 1 : 0;
            // 0 is "not read" as often as "none": it says nothing about which strategy is right.
            if (printed.TotalTax != 0 && !Near(printed.TotalTax, result.TotalTax)) misses++;
            if (printed.SubTotal != 0)
            {
                // Printed before or after tax, before or after discount.
                decimal net = Math.Abs(result.SubTotal ?? 0), tax = Math.Abs(result.TotalTax), discount = Math.Abs(result.TotalDiscount);
                if (!new[] { net, net + tax, net + discount, net + discount + tax }.Any(s => Near(printed.SubTotal, s))) misses++;
            }

            // TaxByRate tries both, and the flag tells which one it took.
            bool inclusive = strategy == nameof(Core.TaxByRate) ? result.IsSubtotalTaxInclusive : strategy.StartsWith("TaxInclusive", StringComparison.Ordinal);
            // Only "inclusive" is evidence: extraction leaves the flag off when it does not know.
            return new(misses, strategy.Contains("Calculate", StringComparison.Ordinal) ? 1 : 0, printed.IsTaxInclusive && !inclusive ? 1 : 0);
        }

        public int CompareTo(PrintedAgreement other) =>
            (Misses, DerivesALineFigure, WrongBasis).CompareTo((other.Misses, other.DerivesALineFigure, other.WrongBasis));
    }
}
