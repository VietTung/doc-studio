using InvoiceRipper.Abstractions;
using System.Drawing;
using System.Text;

namespace InvoiceRipper.Core
{
    /// <summary>
    /// The one implementation of <see cref="IPdfTextReader"/>, for every PDF library.
    /// A library supplies raw page facts through
    /// <see cref="IPdfLibraryDocument"/>; everything the template engine depends on is decided here:
    /// <list type="bullet">
    /// <item>which words fall in a region, how they group into lines, and how gaps become padding spaces;</item>
    /// <item>the layout of full-page text: CRLF line ends, form-field and annotation text first;</item>
    /// <item>letter-spacing repair of words and page text, when the library supplies glyphs.</item>
    /// </list>
    /// Coordinates are PDF-native: origin bottom-left, Y grows upward, a box's Y is its bottom edge. Rows are
    /// therefore sorted by descending Y to read top to bottom.
    /// <para>Nothing in this file may name a PDF library; <c>PdfLibraryBoundaryTests</c> checks that.</para>
    /// </summary>
    public sealed class PdfTextReader : IPdfTextReader
    {
        private readonly IPdfLibraryDocument _doc;
        private readonly IPdfGlyphs? _glyphs;
        private readonly Dictionary<int, (float width, float height)> _dimCache = new();

        public PdfTextReader(IPdfLibraryDocument document, PdfReaderOptions? options = null)
        {
            _doc = document ?? throw new ArgumentNullException(nameof(document));
            _glyphs = document as IPdfGlyphs;
            Options = options ?? PdfReaderOptions.Default;
        }

        /// <summary>The options this reader was opened with.</summary>
        public PdfReaderOptions Options { get; }

        /// <summary>The library's document under this reader (diagnostics and the library's own tests).</summary>
        internal IPdfLibraryDocument Document => _doc;

        // Words (after letter-spacing repair) and repaired phrases, per page. Region extraction re-reads a page's
        // words for every region, so the library's word and glyph calls run once per page.
        private readonly Dictionary<int, (IReadOnlyList<PdfWordInfo> Words, IReadOnlyList<LetterSpacingMerger.Phrase> Phrases)> _pageWords = new();

        private (IReadOnlyList<PdfWordInfo> Words, IReadOnlyList<LetterSpacingMerger.Phrase> Phrases) PageWords(int pageIndex)
        {
            if (_pageWords.TryGetValue(pageIndex, out var cached)) return cached;

            var raw = _doc.Words(pageIndex);
            (IReadOnlyList<PdfWordInfo>, IReadOnlyList<LetterSpacingMerger.Phrase>) result =
                (raw, Array.Empty<LetterSpacingMerger.Phrase>());
            // Asked after Words(): a library that just lost its glyph source says so here.
            if (Options.RepairLetterSpacing && _glyphs is { GlyphsAvailable: true })
            {
                var (words, phrases) = LetterSpacingMerger.Merge(raw, () => PageGlyphs(pageIndex));
                result = (words, phrases);
            }
            _pageWords[pageIndex] = result;
            return result;
        }

        private readonly Dictionary<int, IReadOnlyList<PdfGlyph>> _pageGlyphs = new();

        private IReadOnlyList<PdfGlyph> PageGlyphs(int pageIndex)
        {
            if (_glyphs == null) return Array.Empty<PdfGlyph>();
            if (!_pageGlyphs.TryGetValue(pageIndex, out var glyphs))
                _pageGlyphs[pageIndex] = glyphs = _glyphs.Glyphs(pageIndex);
            return glyphs;
        }

        public IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> ExtractTableTexts(int pageIndex) =>
            _doc is IPdfTables tables
                ? tables.TableTexts(pageIndex)
                : Array.Empty<IReadOnlyList<IReadOnlyList<string>>>();

        // ── Page info ─────────────────────────────────────────────────────────

        public int GetPageCount() => _doc.PageCount;

        public float GetPageWidth(int pageIndex)  => GetDimensions(pageIndex).width;
        public float GetPageHeight(int pageIndex) => GetDimensions(pageIndex).height;

        private (float width, float height) GetDimensions(int pageIndex)
        {
            if (!_dimCache.TryGetValue(pageIndex, out var size))
                _dimCache[pageIndex] = size = _doc.PageSize(pageIndex);
            return size;
        }

        // ── Text extraction ───────────────────────────────────────────────────

        /// <summary>
        /// Full-page text, laid out as Bytescout's no-area output:
        /// <list type="bullet">
        /// <item>Form-field and annotation text comes first (<see cref="AnnotationText"/>), unless <see cref="PdfReaderOptions.IncludeAnnotationText"/> is off.</item>
        /// <item>Then the page text.</item>
        /// <item>Lines end with CRLF, and a non-empty result ends with CRLF.</item>
        /// </list>
        /// Callers split this text on <c>Environment.NewLine</c> (the <c>_ReadVertical</c> statement extractors,
        /// <c>FormInvoiceConfig</c>), which only works with CRLF, whatever line breaks the library uses.
        /// </summary>
        public string GetTextFromPage(int pageIndex) =>
            AnnotationText.Envelope(AnnotationPrefix(pageIndex), AnnotationText.ToCrLf(PageText(pageIndex)));

        private string PageText(int pageIndex)
        {
            // A library without flowing page text: lay the page out from its words, as for a region.
            if (_doc is not IPdfPageText source)
                return RegionText(pageIndex, new RectangleF(0f, 0f, GetPageWidth(pageIndex), GetPageHeight(pageIndex)));

            var text = source.PageText(pageIndex) ?? string.Empty;
            if (!Options.RepairLetterSpacing) return text;
            // A library's page text can render letter-spaced headings with single spaces and lose the word break.
            // (1) Replay the glyph-level phrases found for this page (space-glyph letter spacing), then
            // (2) restore page words that the library's text fragmented (Tc letter spacing).
            var (words, phrases) = PageWords(pageIndex);
            if (phrases.Count > 0) text = LetterSpacingMerger.Apply(text, phrases);
            if (_glyphs is not { GlyphsAvailable: true }) return text;
            return LetterSpacingMerger.RepairFragmentedWords(text, words, PageGlyphs(pageIndex));
        }

        private readonly Dictionary<int, string> _annotationPrefix = new();
        private IReadOnlyList<PdfFormField>? _formFields;

        private string AnnotationPrefix(int pageIndex)
        {
            if (!Options.IncludeAnnotationText || _doc is not IPdfAnnotations { AnnotationsAvailable: true } source) return string.Empty;
            if (_annotationPrefix.TryGetValue(pageIndex, out var cached)) return cached;
            string prefix;
            try
            {
                prefix = AnnotationText.ToCrLf(AnnotationText.Build(source.Annotations(pageIndex), () => _formFields ??= source.FormFields()));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A malformed /Annots entry must not cost the page its text. Bytescout skipped such entries too.
                prefix = string.Empty;
            }
            return _annotationPrefix[pageIndex] = prefix;
        }

        /// <summary>
        /// Bytescout's test for "no extraction area" (<c>_EA3C._E00C</c>): the area contains the whole page.
        /// A region this large gets the same output as full-page text, prefix included.
        /// </summary>
        private bool CoversPage(int pageIndex, RectangleF rect) =>
            rect.X <= 0f && rect.Y <= 0f &&
            rect.X + rect.Width >= GetPageWidth(pageIndex) && rect.Y + rect.Height >= GetPageHeight(pageIndex);

        /// <summary>
        /// Region text: words overlapping <paramref name="rect"/> (bottom-left coordinates), laid out row by row with
        /// space padding. If the rect covers the whole page, form-field and annotation text comes first and the result
        /// ends with CRLF, as with Bytescout (see <see cref="CoversPage"/>).
        /// </summary>
        public string GetTextFromPage(int pageIndex, RectangleF rect)
        {
            string text = RegionText(pageIndex, rect);
            return CoversPage(pageIndex, rect) ? AnnotationText.Envelope(AnnotationPrefix(pageIndex), text) : text;
        }

        private string RegionText(int pageIndex, RectangleF rect)
        {
            var allWords = PageWords(pageIndex).Words;
            if (allWords.Count == 0) return string.Empty;

            float rectRight  = rect.X + rect.Width;
            float rectBottom = rect.Y + rect.Height;

            // keep only words that overlap the target rectangle
            var inRect = allWords
                .Where(w => w.X < rectRight && w.X + w.W > rect.X &&
                            w.Y < rectBottom && w.Y + w.H > rect.Y)
                .OrderByDescending(w => w.Y).ThenBy(w => w.X)
                .ToList();

            if (inRect.Count == 0) return string.Empty;

            // group into visual rows: words within 3pt of each other in Y are the same row
            const float rowTol = 3f;
            var rows = new List<(float RowY, List<(string Text, float X, float W, float H)> Words)>();
            foreach (var w in inRect)
            {
                if (rows.Count > 0 && Math.Abs(rows[^1].RowY - w.Y) <= rowTol)
                    rows[^1].Words.Add((w.Text, w.X, w.W, w.H));
                else
                    rows.Add((w.Y, new List<(string, float, float, float)> { (w.Text, w.X, w.W, w.H) }));
            }

            return string.Join("\r\n", rows.Select(r =>
            {
                var sorted = r.Words.OrderBy(w => w.X).ToList();
                if (sorted.Count == 0) return string.Empty;

                var sb = new StringBuilder();

                // Preserve horizontal indent: spaces from rect left edge to first word
                var first = sorted[0];
                int leadSpaces = SpaceCount(first.X - rect.X, CharWidth(first.Text, first.W, first.H));
                if (leadSpaces > 0) sb.Append(' ', leadSpaces);
                sb.Append(first.Text);

                // Preserve inter-word gaps so column spacing is retained
                for (int i = 1; i < sorted.Count; i++)
                {
                    var prev = sorted[i - 1];
                    var curr = sorted[i];
                    float gap = curr.X - (prev.X + prev.W);
                    int spaces = Math.Max(1, SpaceCount(gap, CharWidth(prev.Text, prev.W, prev.H)));
                    sb.Append(' ', spaces);
                    sb.Append(curr.Text);
                }

                return sb.ToString();
            }));
        }

        // Upper bound on padding spaces per gap. A full A4 width (595pt) at a 1pt glyph is under 600.
        private const int MaxPaddingSpaces = 1000;

        /// <summary>
        /// Average glyph width of a word, used to turn point gaps into padding spaces. A library can report a
        /// zero-width box: PdfOxide 0.3.78 does this for a lone '#' in one sample and for
        /// 90°-rotated characters in another. Dividing by that width gives +∞, which .NET 10 saturates
        /// to int.MaxValue, and StringBuilder.Append then threw ArgumentOutOfRangeException for the whole
        /// region. When the width isn't positive and finite, fall back to half the box height (about an
        /// average glyph per em).
        /// </summary>
        private static float CharWidth(string text, float w, float h)
        {
            float cw = w / Math.Max(1f, text.Length);
            if (cw > 0f && float.IsFinite(cw)) return cw;
            return h > 0f && float.IsFinite(h) ? h * 0.5f : 1f;
        }

        private static int SpaceCount(float gap, float charW)
        {
            double n = Math.Round(gap / charW);
            if (double.IsNaN(n) || n <= 0) return 0;
            return (int)Math.Min(n, MaxPaddingSpaces);
        }

        /// <summary>
        /// With <paramref name="useOcr"/> and a library that can OCR the page, returns the page's OCR text: OCR is
        /// page-level, so narrowing to the region is left to the caller's own keyword logic. Otherwise region text.
        /// </summary>
        public string GetTextFromPage(int pageIndex, RectangleF rect, bool useOcr, float ocrResolution = 300f)
        {
            if (useOcr && _doc is IPdfOcr ocr && ocr.TryOcrPage(pageIndex, out string text))
                return text;

            return GetTextFromPage(pageIndex, rect);
        }

        // ── Word extraction ───────────────────────────────────────────────────

        public IReadOnlyList<PdfWordInfo> ExtractWordInfos(int pageIndex) => PageWords(pageIndex).Words;

        /// <summary>
        /// Every glyph on the page, when the library supplies them (empty otherwise). Not part of
        /// <see cref="IPdfTextReader"/>: nothing in the engine reads glyphs; the reader uses them for letter-spacing repair.
        /// </summary>
        public IReadOnlyList<PdfGlyph> ExtractGlyphs(int pageIndex) => PageGlyphs(pageIndex);

        // ── Search ────────────────────────────────────────────────────────────

        /// <summary>
        /// Every place the text occurs on the page. With <see cref="PdfTextSearch.Words"/>, or under a library that
        /// has no search of its own, this is <see cref="WordSearch"/> over the page's words.
        /// </summary>
        public IReadOnlyList<RectangleF> FindAll(int pageIndex, string text, bool caseSensitive) =>
            Options.TextSearch == PdfTextSearch.Library && _doc is IPdfTextSearch search
                ? search.FindAll(pageIndex, text, caseSensitive)
                : SearchIndex(pageIndex).FindAll(text, caseSensitive);

        private readonly Dictionary<int, WordSearch.Index> _searchIndex = new();

        private WordSearch.Index SearchIndex(int pageIndex)
        {
            if (!_searchIndex.TryGetValue(pageIndex, out var index))
                _searchIndex[pageIndex] = index = new WordSearch.Index(PageWords(pageIndex).Words);
            return index;
        }

        // ── IDisposable ───────────────────────────────────────────────────────

        public void Dispose() => _doc.Dispose();
    }
}
