using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;

namespace DocumentExtraction.Pipeline
{
    /// <summary>
    /// A PDF from bytes to a decision per document: extract, reconcile, check. Keeps nothing. The web API, the tests and any
    /// other host call this, so they all decide alike.
    /// </summary>
    public sealed class DocumentPipeline
    {
        private readonly InvoiceReconciler _reconciler;

        public DocumentPipeline(InvoiceReconciler reconciler) => _reconciler = reconciler;

        public async Task<DocumentBundle> RunAsync(byte[] pdf, string fileName, ProcessingRegion region, CancellationToken cancellationToken = default)
        {
            var extraction = AutoExtraction.Extract(pdf, region.TaxRate, region.Culture, cancellationToken: cancellationToken);
            var invoices = extraction.ExtractedInvoices();
            using var reader = PdfReaders.Open(pdf, AutoExtraction.ReaderOptions);
            int pageCount = reader.GetPageCount();
            var segments = new List<DocumentSegment>();
            var results = new List<DocumentPipelineResult>();

            if (invoices.Count == 0)
            {
                segments.Add(Segment(0, new PageRange(1, Math.Max(1, pageCount)), DocumentAdapter.KindOf(extraction.Detection.Kind)));
                results.Add(Decide(0, null, null, 0, new DecisionTrace("Extraction", false, extraction.Info)));
            }

            for (int i = 0; i < invoices.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var invoice = invoices[i];
                // One document ends where the next starts. Only the engine separates documents so far.
                int start = Math.Clamp(invoice.PageIndex, 0, Math.Max(0, pageCount - 1));
                int next = invoices.Select(x => x.PageIndex).Where(p => p > start).DefaultIfEmpty(pageCount).Min();
                var page = start == extraction.Detection.PageIndex ? extraction.Detection : AutoExtraction.Detect(reader, start);
                var document = DocumentAdapter.ToDocument(invoice, page, new PageRange(start + 1, Math.Max(start + 1, next)), extraction.Source, region.CountryCode);

                ReconciliationResult? reconciliation = null;
                if (document is TransactionDocument)
                {
                    string json = TemplateExtractionEnvelope.Build(new[] { invoice }, TemplateExtractionEnvelope.SourceAutoExtract, Array.Empty<string>());
                    reconciliation = DocumentAdapter.ToResult(await _reconciler.ReconcileAsync(json, region, fileName));
                }
                segments.Add(Segment(i, document.Pages, document.Kind));
                results.Add(Decide(i, document, reconciliation, AutoExtraction.DetectorLineCount(page),
                    new DecisionTrace("Extraction", true, $"{document.Source}: {extraction.Info}")));
            }
            return new DocumentBundle(fileName, pageCount, segments, results);

            DocumentSegment Segment(int index, PageRange pages, DocumentKind kind)
            {
                bool image = Enumerable.Range(pages.StartPage - 1, pages.Count).Where(p => p < pageCount)
                    .All(p => string.IsNullOrWhiteSpace(reader.GetTextFromPage(p)));
                return new DocumentSegment(index, pages, kind, region.CountryCode, image, image ? new[] { "No text on these pages." } : Array.Empty<string>());
            }
        }

        private static DocumentPipelineResult Decide(int index, ExtractedDocument? document, ReconciliationResult? reconciliation, int detectedLines,
            DecisionTrace extraction)
        {
            var (decision, failures, trace) = AcceptanceGate.Evaluate(document, reconciliation, detectedLines);
            return new DocumentPipelineResult(index, document, reconciliation, decision, failures, trace.Prepend(extraction).ToList());
        }
    }
}
