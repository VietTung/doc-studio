using DocumentExtraction.Pdf.Configuration;

namespace DocumentExtraction.Pdf.Abstractions
{
    /// <summary>
    /// What a caller may ask of any PDF library when opening a document. Nothing here names a library: a setting
    /// a library has no use for is ignored by it.
    /// </summary>
    public sealed record PdfReaderOptions
    {
        public static readonly PdfReaderOptions Default = new();

        /// <summary>Re-join letter-spaced headings (<c>T A X I N V O I C E</c> → <c>TAX INVOICE</c>). On by default.</summary>
        public bool RepairLetterSpacing { get; init; } = true;

        /// <summary>Put form-field and annotation text before full-page text. On by default.</summary>
        public bool IncludeAnnotationText { get; init; } = true;

        /// <summary>
        /// Let the library apply the workarounds for its own defects before it opens the document. On by default;
        /// switched off only to measure a workaround.
        /// </summary>
        public bool ApplyLibraryWorkarounds { get; init; } = true;

        /// <summary>How text is found on a page (<c>Find</c> / <c>FindAll</c>). See <see cref="PdfTextSearch"/>.</summary>
        public PdfTextSearch TextSearch { get; init; } = PdfTextSearch.Library;

        /// <summary>
        /// A directory holding the files the library's OCR engine needs. Null (the default): no OCR. What the
        /// directory must contain is the library's business; a library without OCR ignores it. With it set, a
        /// region read asked for with OCR returns the OCR text of a page that has no text of its own
        /// (<see cref="IPdfOcr"/>).
        /// </summary>
        public string? OcrDataDirectory { get; init; }

        /// <summary>Show only these pages of the file, numbered from 0. Null (the default): all of them.</summary>
        public PdfPages? Pages { get; init; }
    }

    /// <summary>Where a text search on a page is carried out.</summary>
    public enum PdfTextSearch
    {
        /// <summary>
        /// The library's own search when it has one (<see cref="IPdfTextSearch"/>), else <see cref="Words"/>.
        /// The default until the search over words is approved for saved templates.
        /// </summary>
        Library,

        /// <summary>Our search over the page's words: the same for every library.</summary>
        Words,
    }

    /// <summary>
    /// The one place a PDF reader is created. Core code, the engine, the API and the tools all open a PDF here and
    /// get an <see cref="IPdfTextReader"/>; none of them names a library
    /// (a design principle). The reader is always
    /// <see cref="DocumentExtraction.Pdf.Core.PdfTextReader"/>; the chosen library only supplies the document under it.
    ///
    /// <para>Which library: the <c>library</c> argument, else <see cref="DefaultLibrary"/>, which is the
    /// configuration value <see cref="ConfigurationKey"/> when set, else the first one registered.</para>
    /// </summary>
    public static class PdfReaders
    {
        /// <summary>Configuration key naming the default library, e.g. <c>"PdfReader": { "Library": "PdfOxide" }</c>.</summary>
        public const string ConfigurationKey = "PdfReader:Library";

        private static readonly object Gate = new();
        private static readonly List<IPdfLibrary> Registered = new();
        private static string? _defaultLibrary;

        static PdfReaders()
        {
            // The registration line. A second library is added here, and nowhere else outside its own files.
            Register(new DocumentExtraction.Pdf.Libraries.Oxide.PdfOxideLibrary());
        }

        /// <summary>Adds a library, or replaces the one registered under the same name.</summary>
        public static void Register(IPdfLibrary library)
        {
            ArgumentNullException.ThrowIfNull(library);
            if (string.IsNullOrWhiteSpace(library.Name)) throw new ArgumentException("A PDF library needs a name.", nameof(library));
            lock (Gate)
            {
                Registered.RemoveAll(f => Same(f.Name, library.Name));
                Registered.Add(library);
            }
        }

        /// <summary>Removes a library. For tests that register a stand-in.</summary>
        internal static void Unregister(string name)
        {
            lock (Gate) Registered.RemoveAll(f => Same(f.Name, name));
        }

        /// <summary>Names of the registered libraries, in registration order.</summary>
        public static IReadOnlyList<string> Libraries
        {
            get { lock (Gate) return Registered.Select(f => f.Name).ToList(); }
        }

        /// <summary>
        /// The library used when a call names none. Setting it overrides configuration; setting null goes back to
        /// configuration.
        /// </summary>
        public static string DefaultLibrary
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_defaultLibrary)) return _defaultLibrary!;
                string configured = PdfAppConfiguration.GetValue(ConfigurationKey);
                if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
                lock (Gate) return Registered[0].Name;
            }
            set => _defaultLibrary = value;
        }

        /// <summary>Configuration key for <see cref="PdfReaderOptions.TextSearch"/> when a call passes no options: <c>Library</c> or <c>Words</c>.</summary>
        public const string TextSearchConfigurationKey = "PdfReader:TextSearch";

        /// <summary>Configuration key for <see cref="PdfReaderOptions.OcrDataDirectory"/> when a call passes no options.</summary>
        public const string OcrDataDirectoryConfigurationKey = "PdfReader:OcrDataDirectory";

        private static PdfReaderOptions? _defaultOptions;

        /// <summary>
        /// The options used when a call passes none. Setting it overrides configuration; setting null goes back to
        /// configuration (<see cref="TextSearchConfigurationKey"/>, <see cref="OcrDataDirectoryConfigurationKey"/>), then to
        /// <see cref="PdfReaderOptions.Default"/>.
        /// </summary>
        public static PdfReaderOptions DefaultOptions
        {
            get
            {
                if (_defaultOptions != null) return _defaultOptions;
                var options = PdfReaderOptions.Default;
                if (Enum.TryParse(PdfAppConfiguration.GetValue(TextSearchConfigurationKey), ignoreCase: true, out PdfTextSearch search)
                    && search != options.TextSearch)
                    options = options with { TextSearch = search };
                string ocr = PdfAppConfiguration.GetValue(OcrDataDirectoryConfigurationKey);
                if (!string.IsNullOrWhiteSpace(ocr))
                    options = options with { OcrDataDirectory = ocr.Trim() };
                return options;
            }
            set => _defaultOptions = value;
        }

        /// <summary>Opens a PDF with the named library, or the default one.</summary>
        /// <exception cref="InvalidOperationException">No library is registered under that name.</exception>
        public static IPdfTextReader Open(Stream pdf, PdfReaderOptions? options = null, string? library = null)
        {
            ArgumentNullException.ThrowIfNull(pdf);
            string name = string.IsNullOrWhiteSpace(library) ? DefaultLibrary : library!.Trim();
            IPdfLibrary? chosen;
            lock (Gate) chosen = Registered.FirstOrDefault(f => Same(f.Name, name));
            if (chosen == null)
                throw new InvalidOperationException($"No PDF library is registered as \"{name}\". Registered: {string.Join(", ", Libraries)}.");
            options ??= DefaultOptions;
            // The library opens the document; the reader over it is ours, the same for every library.
            var reader = new DocumentExtraction.Pdf.Core.PdfTextReader(chosen.Open(pdf, options), options);
            return options.Pages is { } pages ? new PageRangeReader(reader, pages) : reader;
        }

        /// <inheritdoc cref="Open(Stream, PdfReaderOptions?, string?)"/>
        public static IPdfTextReader Open(byte[] pdf, PdfReaderOptions? options = null, string? library = null)
        {
            ArgumentNullException.ThrowIfNull(pdf);
            return Open(new MemoryStream(pdf), options, library);
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
