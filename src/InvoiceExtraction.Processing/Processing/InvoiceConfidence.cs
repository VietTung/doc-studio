using InvoiceRipperV3.Domain.Entities;

namespace InvoiceRipperV3.Contracts.Processing
{
    /// <summary>One part of an invoice's confidence: what it measured, its 0–1 value, its weight and the points it gave.</summary>
    /// <param name="Part">"Line items", "Tax" or "Rounding".</param>
    /// <param name="Value">0–1: how well this part checked out.</param>
    /// <param name="Weight">Its share of the confidence (0.4, 0.4, 0.2).</param>
    /// <param name="Points">Value × weight: what it added to the confidence.</param>
    /// <param name="Detail">The figures behind the value, in words.</param>
    public sealed record ConfidencePart(string Part, double Value, double Weight, double Points, string Detail);

    /// <summary>An invoice's confidence and how it was reached (<see cref="InvoiceConfidence"/>).</summary>
    public sealed record ConfidenceBreakdown(double Confidence, IReadOnlyList<ConfidencePart> Parts, string Formula);

    /// <summary>
    /// The processed invoice's confidence (0–1), as <see cref="BaseLogicClass"/> sets it after a core processor runs, with
    /// its breakdown for the UI (2026-10-18). Out of 100 points:
    /// <list type="bullet">
    /// <item>Line items, 40: the share of line items flagged <c>IsAccurate</c> (no line items: 0).</item>
    /// <item>Tax, 40: 1 − |declared tax − sum of line tax| / the larger of the two (both 0: full marks).</item>
    /// <item>Rounding, 20: 1 − |rounding| (capped at 1).</item>
    /// </list>
    /// The sum is rounded to 2 decimals; NaN, infinity or a negative result give 0.
    /// </summary>
    public static class InvoiceConfidence
    {
        public const double LineItemsWeight = 0.4;
        public const double TaxWeight = 0.4;
        public const double RoundingWeight = 0.2;
        public const string Formula = "0.4 × accurate line share + 0.4 × (1 − tax difference ratio) + 0.2 × (1 − |rounding|), rounded to 2 decimals";

        public static ConfidenceBreakdown Explain(Invoice invoice) =>
            Explain(invoice.LineItems.Count(x => x.IsAccurate), invoice.LineItems.Count, invoice.TotalTax, invoice.LineItems.Sum(x => x.Tax), invoice.RoundingAmount);

        public static ConfidenceBreakdown Explain(int accurateLines, int lines, double declaredTax, double lineItemsTax, double rounding)
        {
            // Line item accuracy - 40%. As a double, so 3 of 4 accurate scores 0.75, not 0.
            double accurateRatio = lines > 0 ? (double)accurateLines / lines : 0.0;
            // Tax accuracy - 40%. A zero declared tax is valid (GST-free invoice): scale the residual against the larger of
            // declared / line tax, so a matching zero gets full credit instead of NaN (0/0) and a real mismatch still costs.
            double taxDenominator = Math.Max(Math.Abs(declaredTax), Math.Abs(lineItemsTax));
            double taxRatio = taxDenominator > 0 ? Math.Abs(declaredTax - lineItemsTax) / taxDenominator : 0.0;
            double taxValue = 1 - Math.Min(taxRatio, 1);
            // Rounding accuracy - 20%.
            double roundingValue = 1 - Math.Min(Math.Abs(rounding), 1);

            var confidence = Math.Round(accurateRatio * LineItemsWeight + taxValue * TaxWeight + roundingValue * RoundingWeight, 2);
            if (double.IsNaN(confidence) || double.IsInfinity(confidence) || confidence < 0) confidence = 0.0;

            var parts = new List<ConfidencePart>
            {
                new("Line items", accurateRatio, LineItemsWeight, accurateRatio * LineItemsWeight,
                    lines == 0 ? "No line items." : $"{accurateLines} of {lines} line item(s) flagged accurate."),
                new("Tax", taxValue, TaxWeight, taxValue * TaxWeight,
                    taxDenominator == 0
                        ? "No tax declared and none on the lines: full marks."
                        : $"Declared tax {declaredTax:0.00} vs line tax {lineItemsTax:0.00}: difference {Math.Abs(declaredTax - lineItemsTax):0.00} ({taxRatio:P1} of {taxDenominator:0.00})."),
                new("Rounding", roundingValue, RoundingWeight, roundingValue * RoundingWeight,
                    Math.Abs(rounding) >= 1 ? $"Rounding {rounding:0.00}: 1 or more scores 0." : $"Rounding {rounding:0.00}: each cent off costs 0.002."),
            };
            return new ConfidenceBreakdown(confidence, parts, Formula);
        }
    }
}
