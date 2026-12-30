using System.Drawing;

namespace InvoiceRipper.Abstractions
{
    /// <summary>
    /// What the extraction engine reads from a PDF. There is one implementation, <c>InvoiceRipper.Core.PdfTextReader</c>,
    /// opened with <see cref="PdfReaders.Open(Stream, PdfReaderOptions?, string?)"/> over whichever PDF library is
    /// chosen; a library itself implements <see cref="IPdfLibraryDocument"/>, not this.
    /// <para>Coordinate convention: PDF-native points, origin <b>bottom-left</b>, Y increases <b>upward</b>, and a box's
    /// Y is its <b>bottom</b> edge (it spans Y..Y+H). This is <i>not</i> Bytescout's top-left convention: legacy
    /// template regions are flipped once at load (<c>FlipRegionCoordinates</c>), so code consuming these
    /// coordinates must not assume top-left.</para>
    /// <para>Convenience forms (<c>Find</c>, <c>ExtractWords</c>, <c>ExtractWordsWithFont</c>) are extension methods in
    /// <see cref="PdfTextReaderExtensions"/>, built on the members below.</para>
    /// </summary>
    public interface IPdfTextReader : IDisposable
    {
        int GetPageCount();

        float GetPageWidth(int pageIndex);
        float GetPageHeight(int pageIndex);

        /// <summary>
        /// All text on the page. Lines are CRLF-separated. As with Bytescout, form-field and annotation text
        /// (<c>[Annotation]</c>, <c>[Link]</c> …) comes first, and a non-empty result ends with CRLF.
        /// </summary>
        string GetTextFromPage(int pageIndex);

        /// <summary>
        /// Text within the given rectangle on the page: the region read of every template section. A rectangle
        /// covering the whole page gives the full-page layout, including the form-field and annotation text.
        /// </summary>
        string GetTextFromPage(int pageIndex, RectangleF rect);

        /// <summary>Text within the given rectangle, optionally using OCR.</summary>
        string GetTextFromPage(int pageIndex, RectangleF rect, bool useOcr, float ocrResolution = 300f);

        /// <summary>
        /// Bounding rectangles of all occurrences of <paramref name="text"/> on the page.
        /// Replaces the Bytescout Find / FindNext / FoundText.Bounds pattern.
        /// </summary>
        IReadOnlyList<RectangleF> FindAll(int pageIndex, string text, bool caseSensitive);

        /// <summary>
        /// The page's words with their boxes and fonts: point size, dominant font name, bold, rotation. FontSize is
        /// the true glyph point size (average over the word), as Bytescout reported it; the template
        /// <c>FontSizeRatio</c> default (0.75) is calibrated against that.
        /// </summary>
        IReadOnlyList<PdfWordInfo> ExtractWordInfos(int pageIndex);

        /// <summary>
        /// The page's tables as the PDF library detects them: for each table, its rows of cell text, with no
        /// positions. Empty when the library detects none or has no table detection. A hint only; see
        /// <c>InvoiceRipper.AutoDetect.LineItemTableDetector</c> for the detector that uses word positions.
        /// </summary>
        IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> ExtractTableTexts(int pageIndex);
    }

    /// <summary>The convenience forms of <see cref="IPdfTextReader"/>: one implementation each, for every reader.</summary>
    public static class PdfTextReaderExtensions
    {
        /// <summary>True if the text occurs anywhere on the page.</summary>
        public static bool Find(this IPdfTextReader reader, int pageIndex, string text, bool caseSensitive) =>
            reader.FindAll(pageIndex, text, caseSensitive).Count > 0;

        /// <summary>Word boxes only.</summary>
        public static IReadOnlyList<(string Text, float X, float Y, float W, float H)> ExtractWords(this IPdfTextReader reader, int pageIndex) =>
            reader.ExtractWordInfos(pageIndex).Select(w => (w.Text, w.X, w.Y, w.W, w.H)).ToList();

        /// <summary>
        /// Word boxes plus point size, for font-based line-item row detection
        /// (<c>CustomisedDetailsExtractor.DetectRowHeightByFontSize</c>, via the keyword mapper's XML document).
        /// </summary>
        public static IReadOnlyList<(string Text, float X, float Y, float W, float H, float FontSize)> ExtractWordsWithFont(this IPdfTextReader reader, int pageIndex) =>
            reader.ExtractWordInfos(pageIndex).Select(w => (w.Text, w.X, w.Y, w.W, w.H, w.FontSize)).ToList();
    }
}
