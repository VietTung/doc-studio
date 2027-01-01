using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Processing
{
    /// <summary>
    /// The processed invoice's confidence (0–1), as <see cref="BaseLogicClass"/> sets it after a core processor runs, with
    /// its breakdown for the UI (2026-10-18). Out of 100 points:
    /// <list type="bullet">
    /// <item>Line items, 40: the share of line items that agree with the figures printed on them (<see cref="LineAgreement"/>; no line items: 0).
    /// A line that prints an amount alone counts <see cref="AmountOnlyValue"/>: it contradicts nothing, but nothing on it confirms it either.</item>
    /// <item>Tax, 40: 1 − |printed tax − calculated tax| / the larger of the two (both 0: full marks). The printed tax is
    /// the invoice's own (<see cref="Invoice.Printed"/>); the calculated one covers the lines, freight and fees.</item>
    /// <item>Rounding, 20: 1 − |rounding| (capped at 1).</item>
    /// </list>
    /// The sum is rounded to 2 decimals; NaN, infinity or a negative result give 0.
    /// </summary>
    public static class InvoiceConfidence
    {
        public const double LineItemsWeight = 0.4;
        public const double TaxWeight = 0.4;
        public const double RoundingWeight = 0.2;
        /// <summary>What a line without a printed quantity and price is worth; an invoice of such lines gets 0.90 at most.</summary>
        public const double AmountOnlyValue = 0.75;
        public const string Formula = "0.4 × accurate line share + 0.4 × (1 − tax difference ratio) + 0.2 × (1 − |rounding|), rounded to 2 decimals";

        public static ConfidenceBreakdown Explain(Invoice invoice)
        {
            double printedTax = (double)(invoice.Printed?.TotalTax ?? invoice.TotalTax);
            // With no lines nothing was calculated: TotalTax is still the printed one.
            double calculatedTax = invoice.LineItems.Count == 0 ? 0 : (double)invoice.TotalTax;
            if (invoice.DocType == DocumentType.Type.CreditNote)
            {
                // A credit note printed in negatives is restated in positives; only the amounts are compared.
                printedTax = Math.Abs(printedTax);
                calculatedTax = Math.Abs(calculatedTax);
            }
            return Explain(invoice.LineItems.Count(x => x.IsAccurate), invoice.LineItems.Count, printedTax, calculatedTax, (double)invoice.RoundingAmount,
                invoice.LineItems.Count(x => x.IsAccurate && x.Printed?.AmountOnly == true));
        }

        /// <param name="amountOnly">How many of the accurate lines print an amount alone.</param>
        public static ConfidenceBreakdown Explain(int accurateLines, int lines, double printedTax, double calculatedTax, double rounding, int amountOnly = 0)
        {
            // Line item accuracy - 40%. As a double, so 3 of 4 accurate scores 0.75, not 0.
            double accurateRatio = lines > 0 ? (accurateLines - amountOnly * (1 - AmountOnlyValue)) / lines : 0.0;
            // Tax accuracy - 40%. A zero printed tax is valid (GST-free invoice): scale the residual against the larger of
            // the two, so a matching zero gets full credit instead of NaN (0/0) and a real mismatch still costs.
            double taxDenominator = Math.Max(Math.Abs(printedTax), Math.Abs(calculatedTax));
            double taxRatio = taxDenominator > 0 ? Math.Abs(printedTax - calculatedTax) / taxDenominator : 0.0;
            double taxValue = 1 - Math.Min(taxRatio, 1);
            // Rounding accuracy - 20%.
            double roundingValue = 1 - Math.Min(Math.Abs(rounding), 1);

            var confidence = Math.Round(accurateRatio * LineItemsWeight + taxValue * TaxWeight + roundingValue * RoundingWeight, 2);
            if (double.IsNaN(confidence) || double.IsInfinity(confidence) || confidence < 0) confidence = 0.0;

            var parts = new List<ConfidencePart>
            {
                new("Line items", accurateRatio, LineItemsWeight, accurateRatio * LineItemsWeight,
                    lines == 0 ? "No line items." : $"{accurateLines} of {lines} line item(s) agree with the figures printed on them."
                        + (amountOnly == 0 ? "" : $" {amountOnly} print(s) an amount without a quantity and a price, and count(s) {AmountOnlyValue:0.00}.")),
                new("Tax", taxValue, TaxWeight, taxValue * TaxWeight,
                    taxDenominator == 0
                        ? "No tax printed and none calculated: full marks."
                        : $"Printed tax {printedTax:0.00} vs calculated tax {calculatedTax:0.00}: difference {Math.Abs(printedTax - calculatedTax):0.00} ({taxRatio:P1} of {taxDenominator:0.00})."),
                new("Rounding", roundingValue, RoundingWeight, roundingValue * RoundingWeight,
                    Math.Abs(rounding) >= 1 ? $"Rounding {rounding:0.00}: 1 or more scores 0." : $"Rounding {rounding:0.00}: each cent off costs 0.002."),
            };
            return new ConfidenceBreakdown(confidence, parts, Formula);
        }
    }
}
