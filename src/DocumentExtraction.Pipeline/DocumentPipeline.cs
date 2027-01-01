using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Processing;

namespace DocumentExtraction.Pipeline
{
    /// <summary>
    /// A PDF from bytes to a decision per document: find the documents, then extract, reconcile and check each. Keeps nothing. The web API, the tests and any
    /// other host call this, so they all decide alike.
    /// </summary>
    public sealed class DocumentPipeline
    {
        private readonly InvoiceReconciler _reconciler;

        public DocumentPipeline(InvoiceReconciler reconciler) => _reconciler = reconciler;

        public async Task<DocumentBundle> RunAsync(byte[] pdf, string fileName, ProcessingRegion region, CancellationToken cancellationToken = default)
        {
            using var reader = PdfReaders.Open(pdf, AutoExtraction.ReaderOptions);
            int pageCount = reader.GetPageCount();
            var found = new Dictionary<int, AutoDetectResult>();
            AutoDetectResult PageAt(int index) => found.TryGetValue(index, out var known) ? known : found[index] = AutoExtraction.Detect(reader, index);

            var parts = AttachmentSegmenter.Segment(reader, PageAt, cancellationToken);
            var segments = new List<DocumentSegment>();
            var results = new List<DocumentPipelineResult>();
            for (int i = 0; i < parts.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var part = parts[i];
                var pages = new PageRange(part.Pages.First + 1, part.Pages.First + part.Pages.Count);

                // One page is one document: nothing was decided.
                var trace = new List<DecisionTrace>();
                string text = string.Join("\n", Enumerable.Range(part.Pages.First, part.Pages.Count).Select(reader.GetTextFromPage));
                string why = string.Empty;
                var own = region.IsAutomatic ? region.FoundIn(text, out why) : region;
                segments.Add(new DocumentSegment(i, pages, DocumentAdapter.KindOf(part.Kind), own.RegionCode, !part.HasText, part.Signals));
                if (pageCount > 1) trace.Add(new DecisionTrace("Segmentation", part.Doubt == null, part.Doubt ?? string.Join(" ", part.Signals)));
                // A cover letter needs nobody, as long as the file also holds what it covers.
                if (part.IsOther && parts.Any(p => !p.IsOther))
                {
                    trace.Add(new DecisionTrace("Extraction", true, "No title, number, line items or amounts: not an invoice or a statement."));
                    results.Add(new DocumentPipelineResult(i, null, null, GateDecision.Ignored, Array.Empty<CheckFailure>(), trace));
                    continue;
                }
                if (region.IsAutomatic && part.HasText) trace.Add(new DecisionTrace("Country", !own.IsAutomatic, why));
                results.Add(part.Kind == PdfDocumentType.STATEMENT
                    ? Statement(reader, part, i, pages, own, text, trace, PageAt)
                    : await TransactionAsync(pdf, reader, part, i, pages, own, text, fileName, trace, PageAt, cancellationToken));
            }
            return new DocumentBundle(fileName, pageCount, segments, results);
        }

        private static DocumentPipelineResult Statement(IPdfTextReader reader, PageSegment part, int index, PageRange pages, ProcessingRegion region, string text,
            List<DecisionTrace> trace, Func<int, AutoDetectResult> pageAt)
        {
            var reading = StatementTableDetector.Detect(reader, part.Pages, region.Culture);
            var document = DocumentAdapter.ToStatement(reading, pageAt(part.Pages.First), pages, region, text);
            var check = StatementReconciler.Reconcile(document, reading.UnreadRows, reading.Contradictions);
            trace.Add(new DecisionTrace("Extraction", reading.Entries.Count > 0, $"{document.Source}: {reading.Entries.Count} entries."));
            return Decide(index, document, null, 0, trace, part.Doubt, region, check);
        }

        private async Task<DocumentPipelineResult> TransactionAsync(byte[] pdf, IPdfTextReader reader, PageSegment part, int index, PageRange pages, ProcessingRegion region,
            string text, string fileName, List<DecisionTrace> trace, Func<int, AutoDetectResult> pageAt, CancellationToken cancellationToken)
        {
            var detection = AutoExtraction.DetectDocument(reader, part.Pages, pageAt);
            region = region.For(ref detection);
            var extraction = AutoExtraction.Extract(pdf, region.TaxRate, region.Culture, cancellationToken: cancellationToken, pages: part.Pages, detected: detection, pack: region.Pack);
            var invoice = extraction.ExtractedInvoices().FirstOrDefault();
            if (invoice == null)
            {
                trace.Add(new DecisionTrace("Extraction", false, part.HasText ? extraction.Info : "No text on these pages: a scan."));
                return Decide(index, null, null, 0, trace, part.Doubt, region);
            }

            var period = Enumerable.Range(part.Pages.First, part.Pages.Count).Select(p => ServicePeriodReader.OnPage(reader, p, region.Culture)).FirstOrDefault(p => p != null);
            var document = DocumentAdapter.ToDocument(invoice, detection, pages, extraction.Source, region, period, text);
            string json = TemplateExtractionEnvelope.Build(new[] { invoice }, TemplateExtractionEnvelope.SourceAutoExtract, Array.Empty<string>());
            var reconciliation = DocumentAdapter.ToResult(await _reconciler.ReconcileAsync(json, region, fileName));
            trace.Add(new DecisionTrace("Extraction", true, $"{document.Source}: {extraction.Info}"));
            return Decide(index, document, reconciliation, AutoExtraction.DetectorLineCount(detection), trace, part.Doubt, region);
        }

        private static DocumentPipelineResult Decide(int index, ExtractedDocument? document, ReconciliationResult? reconciliation, int detectedLines,
            List<DecisionTrace> before, string? doubt, ProcessingRegion region, StatementReconciliation? statement = null)
        {
            var (decision, failures, trace) = AcceptanceGate.Evaluate(document, reconciliation, detectedLines, statement, doubt, region);
            return new DocumentPipelineResult(index, document, reconciliation, decision, failures, before.Concat(trace).ToList(), statement);
        }
    }
}
