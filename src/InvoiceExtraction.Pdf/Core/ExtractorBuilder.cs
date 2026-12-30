using InvoiceRipper.Abstractions;

namespace InvoiceRipper.Core
{
    /// <summary>
    /// Base class for all PDF extractors. Owns the IPdfTextReader lifetime and exposes
    /// factory methods used by BaseInvoiceExtractor, BaseStatementExtractor, and all
    /// customised extractors.
    ///
    /// Replaces the Bytescout-backed ExtractorBuilder in InvoiceRipper (net48), keeping
    /// identical method names so subclasses require only minimal changes.
    /// </summary>
    public class ExtractorBuilder : IDisposable
    {
        protected Stream? document;

        private IPdfTextReader? _sharedReader;
        // False when the shared reader is another builder's (ShareReaderOf): that builder disposes it.
        private bool _ownsSharedReader = true;
        private bool _disposed;
        private PdfReaderOptions? _readerOptions;

        /// <summary>
        /// Options for every reader this builder opens. Null (the default) means <see cref="PdfReaders.DefaultOptions"/>,
        /// which is what saved templates run with. Set it before the shared reader is first opened.
        /// </summary>
        public PdfReaderOptions? ReaderOptions
        {
            get => _readerOptions;
            set
            {
                if (_sharedReader != null)
                    throw new InvalidOperationException("Reader options must be set before the shared reader is opened.");
                _readerOptions = value;
            }
        }

        public ExtractorBuilder(Stream document)
        {
            this.document = document;
        }

        /// <param name="readerOptions">Options for every reader this builder opens (see <see cref="ReaderOptions"/>).</param>
        public ExtractorBuilder(Stream document, PdfReaderOptions? readerOptions)
        {
            this.document = document;
            _readerOptions = readerOptions;
        }

        /// <summary>
        /// Reads through <paramref name="owner"/>'s shared reader instead of parsing the document again (2026-10-18: an
        /// extractor and its detector each parsed the same PDF). Same document, same options; <paramref name="owner"/>
        /// keeps ownership and disposes it. For builders used together on one thread (a reader is not thread-safe).
        /// </summary>
        public void ShareReaderOf(ExtractorBuilder owner)
        {
            if (_sharedReader != null && _ownsSharedReader) _sharedReader.Dispose();
            _readerOptions = owner._readerOptions;
            _sharedReader = owner.GetTextExtractor();
            _ownsSharedReader = false;
        }

        /// <summary>
        /// Returns the shared IPdfTextReader for this document.
        /// Pass getNewInstance=true to get a separate, independently disposable reader
        /// (caller is responsible for disposing it).
        /// The isOCRTemplate flag is retained for API compatibility; OCR is applied
        /// per-call via GetTextFromPage(page, rect, useOcr: true) instead.
        /// </summary>
        public IPdfTextReader? GetTextExtractor(bool getNewInstance = false, bool isOCRTemplate = false)
        {
            if (document == null) return null;

            if (getNewInstance)
            {
                document.Position = 0;
                return PdfReaders.Open(document, _readerOptions);
            }

            if (_sharedReader == null)
            {
                document.Position = 0;
                _sharedReader = PdfReaders.Open(document, _readerOptions);
            }

            return _sharedReader;
        }

        /// <summary>
        /// Overload used by callers that previously passed an OCR mode integer
        /// (e.g. Bytescout OCRMode enum value). OCR is now handled via the useOcr
        /// parameter on IPdfTextReader.GetTextFromPage; this overload returns the
        /// shared reader unchanged and OCR is applied at the call site.
        /// </summary>
        public IPdfTextReader? GetTextExtractor(int? ocrMode, float? ocrResolution = null, bool isOCRTemplate = false)
            => GetTextExtractor(getNewInstance: false, isOCRTemplate: isOCRTemplate);

        // ── Structured / table extractors ─────────────────────────────────────
        // These previously returned separate Bytescout extractor objects.
        // Word- and table-level data is now accessed directly through IPdfTextReader
        // (or PdfDocument.ExtractWords / ExtractTables) in the classes that need it.
        // Methods are kept as stubs so the compiler surfaces any remaining callers
        // that have not yet been migrated.

        [Obsolete("Use GetTextExtractor().GetTextFromPage() with a region rect instead. " +
                  "PDFOxide exposes word-level data via PdfDocument.ExtractWords().")]
        public IPdfTextReader? GetStructuredExtractor() => GetTextExtractor();

        [Obsolete("Use GetTextExtractor() and PdfDocument.ExtractTables() directly.")]
        public IPdfTextReader? GetCSVExtractor() => GetTextExtractor();

        [Obsolete("Use GetTextExtractor() and PdfDocument.ExtractTables() directly.")]
        public IPdfTextReader? GetTableDetector() => GetTextExtractor();

        // ── IDisposable ───────────────────────────────────────────────────────

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (_disposed) return;
            if (disposing && _ownsSharedReader)
                _sharedReader?.Dispose();
            _disposed = true;
        }
    }
}
