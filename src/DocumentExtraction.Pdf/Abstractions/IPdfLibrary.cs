using System.Drawing;

namespace DocumentExtraction.Pdf.Abstractions
{
    // The plug-in contract: what a PDF library supplies.
    //
    // A library reports raw page facts and repairs its own defects. It does not decide anything the template
    // engine depends on: which words fall in a region, how they group into lines, how gaps become spaces, line
    // breaks, and the layout of full-page text all belong to DocumentExtraction.Pdf.Core.PdfTextReader, which is written
    // once and runs over any library.
    //
    // Coordinates, for every member: PDF points, origin bottom-left, Y grows upward, and a box's Y is its bottom
    // edge. A library with another convention converts inside its plug-in.

    /// <summary>A word with its font. Coordinates are PDF-native (origin bottom-left, Y = box bottom).</summary>
    /// <param name="FontSize">Average glyph point size across the word.</param>
    /// <param name="FontName">The word's dominant font as named in the PDF resources, e.g. <c>F0</c> or <c>Helvetica-Bold</c>. Not always the real face name.</param>
    /// <param name="Rotation">Text rotation in degrees. Non-zero on rotated pages and stamps,
    /// where X/Y geometry doesn't follow reading direction, so the letter-spacing repairs skip such words.</param>
    public readonly record struct PdfWordInfo(string Text, float X, float Y, float W, float H, float FontSize, string FontName, bool Bold, float Rotation = 0f);

    /// <summary>One glyph with its font metadata. <paramref name="Text"/> is a string so code points above U+FFFF survive.</summary>
    public readonly record struct PdfGlyph(string Text, float X, float Y, float W, float H, float FontSize, string FontName);

    /// <summary>One page annotation. Each string is null when the PDF entry is absent.</summary>
    /// <param name="Subtype">The PDF <c>/Subtype</c> name, e.g. <c>Text</c>, <c>Link</c>, <c>Widget</c>, <c>StrikeOut</c>.</param>
    /// <param name="Title">The <c>/T</c> entry: the author on markup annotations, the field name on widgets.</param>
    /// <param name="Contents">The <c>/Contents</c> entry.</param>
    /// <param name="Uri">The target of a link's <c>/URI</c> action.</param>
    public readonly record struct PdfAnnotation(string Subtype, string? Title, string? Contents, string? Uri);

    /// <summary>An AcroForm field.</summary>
    /// <param name="Name">Fully qualified (<c>parent.child</c>).</param>
    /// <param name="FieldType"><c>Choice</c> for a choice field (<c>/FT /Ch</c>); other values are not interpreted.</param>
    /// <param name="Value">The field's value as plain text (a name as <c>/x</c>), or null when it has none.</param>
    public readonly record struct PdfFormField(string Name, string FieldType, string? Value);

    /// <summary>A PDF library, as a plug-in. Everything specific to the library sits behind this and the document it opens.</summary>
    public interface IPdfLibrary
    {
        /// <summary>The name the library is chosen by, in configuration and in <see cref="PdfReaders"/>.</summary>
        string Name { get; }

        /// <summary>Opens a PDF. The document keeps its own copy of the bytes; whoever opened it disposes it.</summary>
        IPdfLibraryDocument Open(Stream pdf, PdfReaderOptions options);
    }

    /// <summary>
    /// An open PDF, as raw page facts. This is all a library must supply. The interfaces below are optional: a
    /// document implements the ones its library can serve, and the core reader does without the others.
    /// </summary>
    public interface IPdfLibraryDocument : IDisposable
    {
        int PageCount { get; }

        /// <summary>The page's size in points.</summary>
        (float Width, float Height) PageSize(int pageIndex);

        /// <summary>The page's words. Order is not significant; the core reader sorts them.</summary>
        IReadOnlyList<PdfWordInfo> Words(int pageIndex);
    }

    /// <summary>Optional: every glyph on a page, including explicit space glyphs. Enables letter-spacing repair.</summary>
    public interface IPdfGlyphs
    {
        /// <summary>False when the library can't supply glyphs right now; the core reader then skips what needs them.</summary>
        bool GlyphsAvailable { get; }

        IReadOnlyList<PdfGlyph> Glyphs(int pageIndex);
    }

    /// <summary>Optional: the library's own flowing text of a page. Without it the core reader lays the page out from its words.</summary>
    public interface IPdfPageText
    {
        /// <summary>Any line-break style; the core reader normalises it.</summary>
        string PageText(int pageIndex);
    }

    /// <summary>Optional: annotations and form fields, for the text printed before full-page text.</summary>
    public interface IPdfAnnotations
    {
        bool AnnotationsAvailable { get; }

        /// <summary>The page's annotations in <c>/Annots</c> order.</summary>
        IReadOnlyList<PdfAnnotation> Annotations(int pageIndex);

        /// <summary>The document's form fields.</summary>
        IReadOnlyList<PdfFormField> FormFields();
    }

    /// <summary>
    /// Optional: the library's own text search. Used only under <see cref="PdfTextSearch.Library"/>; a library
    /// without it gets the core's search over <see cref="IPdfLibraryDocument.Words"/>, as does every library
    /// under <see cref="PdfTextSearch.Words"/>.
    /// </summary>
    public interface IPdfTextSearch
    {
        /// <summary>Bounding boxes of every occurrence of <paramref name="text"/> on the page.</summary>
        IReadOnlyList<RectangleF> FindAll(int pageIndex, string text, bool caseSensitive);
    }

    /// <summary>Optional: OCR of a whole page.</summary>
    /// <remarks>
    /// The library performs OCR; the core decides when to ask (a region read asked for with OCR). OCR here is
    /// page-level: the whole page's text, with no positions.
    /// </remarks>
    public interface IPdfOcr
    {
        /// <summary>True when an OCR engine is set up for this document.</summary>
        bool OcrAvailable { get; }

        /// <summary>
        /// Why OCR is not available, when it was asked for (<see cref="PdfReaderOptions.OcrDataDirectory"/> set) and
        /// couldn't be set up. Null otherwise. For diagnostics: reading falls back to the page's own text.
        /// </summary>
        string? OcrProblem { get; }

        /// <summary>False when OCR isn't set up or the page has text of its own.</summary>
        bool TryOcrPage(int pageIndex, out string text);
    }

    /// <summary>Optional: the tables the library itself detects, as rows of cell text. A hint only.</summary>
    public interface IPdfTables
    {
        IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> TableTexts(int pageIndex);
    }
}
