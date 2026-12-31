using System.Globalization;
using DocumentExtraction.Domain.Documents;

namespace DocumentExtraction.Pipeline
{
    /// <summary>
    /// Decides whether a document can be used without a person looking at it. Every check must pass, and a printed total that
    /// was not read is a failure, not an agreement.
    /// </summary>
    public static class AcceptanceGate
    {
        public const decimal MaxRounding = 1.00m;
        public const double MinConfidence = 0.80;
        private const decimal Tolerance = 0.02m;

        /// <param name="detectedLines">The line items seen on the document's first page, read independently of the result.</param>
        public static (GateDecision Decision, IReadOnlyList<CheckFailure> Failures, IReadOnlyList<DecisionTrace> Trace) Evaluate(
            ExtractedDocument? document, ReconciliationResult? result, int detectedLines)
        {
            var failures = new List<CheckFailure>();
            var trace = new List<DecisionTrace>();
            void Check(AcceptanceCheck check, bool passed, string detail, params string[] fields)
            {
                trace.Add(new DecisionTrace(check.ToString(), passed, detail));
                if (!passed) failures.Add(new CheckFailure(check, detail, fields));
            }

            if (document is TransactionDocument transaction)
            {
                decimal total = result?.Totals.GrandTotal ?? 0;
                int lines = result?.Lines.Count ?? 0;
                double confidence = result?.Confidence.Confidence ?? 0;
                var printed = transaction.Totals.GrandTotal;

                Check(AcceptanceCheck.Reconciled, result?.SelectedStrategy != null && Math.Abs(result.RoundingVariance) < MaxRounding,
                    result?.SelectedStrategy == null ? "No strategy balanced the figures." : Text($"{result.SelectedStrategy} leaves a rounding of {result.RoundingVariance:0.00}."),
                    "lines", "totals");
                Check(AcceptanceCheck.Confidence, confidence >= MinConfidence, Text($"Confidence {confidence:0.00}; {MinConfidence:0.00} is needed."), "lines", "totalTax");
                // Amounts only: a credit note printed in negatives is restated in positives.
                Check(AcceptanceCheck.PageTotal, printed != null && result != null && Math.Abs(Math.Abs(total) - Math.Abs(printed.Value)) <= Tolerance,
                    printed == null ? "No printed total was read on the page." : Text($"Printed total {printed.Value:0.00}; reconciled total {total:0.00}."), "grandTotal");
                Check(AcceptanceCheck.LineCount, lines >= detectedLines, $"{lines} line(s) read; {detectedLines} seen on the page.", "lines");
                // Each line on its own: one wrong line in many hardly moves the confidence.
                var wrong = (result?.Lines ?? Array.Empty<ReconciledLine>()).Select((l, i) => (Line: l, Number: i + 1)).Where(l => !l.Line.AgreesWithPage).ToList();
                Check(AcceptanceCheck.LineFigures, wrong.Count == 0, wrong.Count == 0
                    ? "No line contradicts the figures printed on it."
                    : $"The quantity, price and total printed on these lines don't agree: {string.Join(", ", wrong.Select(l => $"{l.Number} ({l.Line.ItemCode ?? l.Line.Description})"))}.", "lines");
                Check(AcceptanceCheck.KnownKind, document.Kind != DocumentKind.Unknown,
                    document.Kind == DocumentKind.Unknown ? "No title says what the document is." : $"The title says {document.Kind}.", "kind");
            }
            else if (document is StatementDocument)
                Check(AcceptanceCheck.StatementBalance, false, "Statement entries are not read yet, so the balance cannot be checked.", "entries");
            else
                Check(AcceptanceCheck.NothingExtracted, false, "Nothing could be read from these pages.");

            return (failures.Count == 0 ? GateDecision.Accepted : GateDecision.ManualReview, failures, trace);
        }

        private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
