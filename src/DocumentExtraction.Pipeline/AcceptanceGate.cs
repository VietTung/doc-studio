using System.Globalization;
using System.Text.RegularExpressions;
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
        // Tax is rounded per line or once for the invoice, which can be some cents apart.
        private const decimal TaxTolerance = 0.05m;

        /// <param name="detectedLines">The line items seen on the document's pages, read independently of the result.</param>
        /// <param name="statement">The check of a statement; null when it has no entries.</param>
        /// <param name="doubt">Why the document may not start or end where it was cut; null when that is clear.</param>
        /// <param name="region">The country the document was read as; its rates are checked where there are several.</param>
        public static (GateDecision Decision, IReadOnlyList<CheckFailure> Failures, IReadOnlyList<DecisionTrace> Trace) Evaluate(
            ExtractedDocument? document, ReconciliationResult? result, int detectedLines, StatementReconciliation? statement = null, string? doubt = null, ProcessingRegion? region = null)
        {
            var failures = new List<CheckFailure>();
            var trace = new List<DecisionTrace>();
            void Check(AcceptanceCheck check, bool passed, string detail, params string[] fields)
            {
                trace.Add(new DecisionTrace(check.ToString(), passed, detail));
                if (!passed) failures.Add(new CheckFailure(check, detail, fields));
            }

            if (doubt != null) Check(AcceptanceCheck.DocumentBoundary, false, doubt, "pages");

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
                // A strategy can reach the right total with the wrong tax, and the confidence hardly shows it.
                var printedTax = transaction.Totals.TotalTax;
                decimal tax = result?.Totals.Tax ?? 0;
                Check(AcceptanceCheck.PageTax, printedTax == null || (result != null && Math.Abs(Math.Abs(tax) - Math.Abs(printedTax.Value)) <= TaxTolerance),
                    printedTax == null ? "No printed tax was read on the page." : Text($"Printed tax {printedTax.Value:0.00}; reconciled tax {tax:0.00}."), "totalTax");
                Check(AcceptanceCheck.LineCount, lines >= detectedLines, $"{lines} line(s) read; {detectedLines} seen on the page.", "lines");
                // Each line on its own: one wrong line in many hardly moves the confidence.
                var wrong = (result?.Lines ?? Array.Empty<ReconciledLine>()).Select((l, i) => (Line: l, Number: i + 1)).Where(l => !l.Line.AgreesWithPage).ToList();
                Check(AcceptanceCheck.LineFigures, wrong.Count == 0, wrong.Count == 0
                    ? "No line contradicts the figures printed on it."
                    : $"The quantity, price and total printed on these lines don't agree: {string.Join(", ", wrong.Select(l => $"{l.Number} ({l.Line.ItemCode ?? l.Line.Description})"))}.", "lines");
                Check(AcceptanceCheck.KnownKind, document.Kind != DocumentKind.Unknown,
                    document.Kind == DocumentKind.Unknown ? "No title says what the document is." : $"The title says {document.Kind}.", "kind");
                if (region is { Pack.TaxesByRate: true }) CheckRates(transaction, region);
            }
            else if (document is StatementDocument && statement == null)
                Check(AcceptanceCheck.StatementBalance, false, "No statement entries were read, so the balance cannot be checked.", "entries");
            else if (document is StatementDocument)
            {
                Check(AcceptanceCheck.StatementBalance, statement!.Problems.Count == 0, statement.Problems.Count > 0 ? string.Join(" ", statement.Problems)
                    : Text($"Opening balance {statement.OpeningBalance:0.00} and {statement.EntriesTotal:0.00} of entries give the printed closing balance."), "entries", "closingBalance");
                Check(AcceptanceCheck.Confidence, statement.Confidence.Confidence >= MinConfidence,
                    Text($"Confidence {statement.Confidence.Confidence:0.00}; {MinConfidence:0.00} is needed."), "entries");
            }
            else
                Check(AcceptanceCheck.NothingExtracted, false, "Nothing could be read from these pages.");

            // Day first or month first depends on the country, and both readings are dates.
            string? date = (document as TransactionDocument)?.IssueDate?.RawText ?? (document as StatementDocument)?.StatementDate?.RawText;
            if (region is { IsAutomatic: true } && date != null && EitherOrder.Match(date) is { Success: true } d && int.Parse(d.Groups[1].Value) is <= 12 and var a
                && int.Parse(d.Groups[2].Value) is <= 12 and var b && a != b)
                Check(AcceptanceCheck.Region, false, $"Nothing says which country the document is from, and its date {date} can be read in two ways.", "issueDate");

            return (failures.Count == 0 ? GateDecision.Accepted : GateDecision.ManualReview, failures, trace);

            void CheckRates(TransactionDocument transaction, ProcessingRegion region)
            {
                var date = transaction.IssueDate?.Value ?? DateOnly.FromDateTime(DateTime.UtcNow);
                var allowed = region.Pack.RatesOn(date).Select(r => r.RatePercent).ToHashSet();
                var printed = transaction.TaxSubtotals.Select(s => s.RatePercent).Concat(transaction.Lines.SelectMany(l => l.Taxes).Select(t => t.RatePercent).OfType<decimal>()).Distinct().ToList();
                var wrong = printed.Where(r => !allowed.Contains(r)).ToList();
                bool taxesPrinted = transaction.TaxSubtotals.Any(s => s.TaxAmount is not (null or 0));
                if (wrong.Count > 0)
                    Check(AcceptanceCheck.TaxRates, false, Text($"{string.Join(", ", wrong.Select(r => Text($"{r:0.##}%")))} was not a rate of {region.Pack.Name} on {date:yyyy-MM-dd}. Around a change of rate the earlier one may be right."), "taxSubtotals", "issueDate");
                else if (taxesPrinted && result?.SelectedStrategy != "TaxByRate")
                    Check(AcceptanceCheck.TaxRates, false, "The printed tax of each rate does not follow from the lines.", "taxSubtotals", "lines");
                else Check(AcceptanceCheck.TaxRates, true, printed.Count == 0 ? "No rate is printed." : Text($"The printed rates applied in {region.Pack.Name} on {date:yyyy-MM-dd}."));
            }
        }

        private static readonly Regex EitherOrder = new(@"^\s*(\d{1,2})[/.\-](\d{1,2})[/.\-]\d{2,4}", RegexOptions.Compiled);

        private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
