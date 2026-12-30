using InvoiceRipper.Abstractions;
using PdfOxide.Core;
using System.Drawing;
using System.Text;

namespace InvoiceRipper.Libraries.Oxide
{
    /// <summary>
    /// PdfOxide as a plug-in: registered with <see cref="PdfReaders"/> by one line there, and named nowhere else
    /// outside this folder.
    /// </summary>
    public sealed class PdfOxideLibrary : IPdfLibrary
    {
        public const string LibraryName = "PdfOxide";

        public string Name => LibraryName;

        public IPdfLibraryDocument Open(Stream pdf, PdfReaderOptions options) =>
            // The workaround in question is FontWidthInliner (PdfOxide's process-wide font cache).
            new PdfOxideDocument(pdf, PdfOxideOcr.For(options.OcrDataDirectory), inlineFontWidths: options.ApplyLibraryWorkarounds);
    }

    /// <summary>
    /// A PDF opened with PdfOxide, as raw page facts for <see cref="InvoiceRipper.Core.PdfTextReader"/>.
    /// This class and the files beside it hold everything that is specific to PdfOxide:
    /// <list type="bullet">
    /// <item>the native shim for data the managed API hides (<see cref="PdfOxideNative"/>);</item>
    /// <item>the fix for its native-document leak (<see cref="PdfOxideNative.AdoptNativeLifetime"/>);</item>
    /// <item>the workaround for its process-wide font cache (<see cref="FontWidthInliner"/>);</item>
    /// <item>decoding its Rust-Debug form-field values (<see cref="FieldValue"/>).</item>
    /// </list>
    /// PdfOxide uses PDF-native coordinates (origin bottom-left, Y grows upward), so nothing is converted.
    /// <para>OCR: PdfOxide's OcrEngine is page-level only (no region variant, no positions). It is loaded from
    /// <see cref="PdfReaderOptions.OcrDataDirectory"/> by <see cref="PdfOxideOcr"/>; without one,
    /// <see cref="TryOcrPage"/> is false and the reader uses the page's own text.</para>
    /// </summary>
    public sealed class PdfOxideDocument : IPdfLibraryDocument, IPdfGlyphs, IPdfPageText, IPdfAnnotations, IPdfTextSearch, IPdfOcr, IPdfTables
    {
        private readonly PdfDocument _doc;
        private readonly PdfOxideOcr.Loaded _ocr;
        private readonly byte[] _pdfBytes;

        /// <param name="stream">PDF stream. It is copied; the caller may close it afterwards.</param>
        /// <param name="ocr">The OCR engine for this document's options, or why there is none (<see cref="PdfOxideOcr.For"/>).</param>
        /// <param name="inlineFontWidths">
        /// Rewrite fonts with an indirect <c>/Widths</c> before PdfOxide opens the document, so its process-wide font
        /// cache can't hand this document another document's glyph widths (see <see cref="FontWidthInliner"/>).
        /// On by default. Pass false to give PdfOxide the bytes unchanged.
        /// </param>
        internal PdfOxideDocument(Stream stream, PdfOxideOcr.Loaded? ocr = null, bool inlineFontWidths = true)
        {
            stream.Position = 0;
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                _pdfBytes = ms.ToArray();
            }
            var openBytes = _pdfBytes;
            if (inlineFontWidths)
            {
                openBytes = FontWidthInliner.Apply(_pdfBytes, out var outcome);
                FontWidths = outcome;
            }
            _doc = PdfDocument.Open(new MemoryStream(openBytes));
            // PdfOxide 0.3.78 never frees the native document (~1.3 MB leaked per open). From here on,
            // disposing or collecting _doc frees it. See PdfOxideNative.AdoptNativeLifetime.
            NativeLifetime = PdfOxideNative.AdoptNativeLifetime(_doc);
            _ocr = ocr ?? PdfOxideOcr.For(null);
        }

        /// <summary>How this document's native side gets freed (diagnostics; pinned by a gate test).</summary>
        internal PdfOxideNative.Lifetime NativeLifetime { get; }

        /// <summary>What <see cref="FontWidthInliner"/> did to this document before PdfOxide opened it (diagnostics).</summary>
        internal FontWidthInliner.Outcome FontWidths { get; }

        // Set once the native font calls fail (e.g. a PdfOxide bump removed an export). After that words fall back
        // to box height as a font-size stand-in, and glyphs, annotations and tables report themselves unavailable.
        // The gate's PdfOxideNativeTests catch this first.
        private static volatile bool s_nativeFontUnavailable;

        // ── IPdfLibraryDocument ───────────────────────────────────────────────

        public int PageCount => _doc.PageCount;

        /// <summary>
        /// Page dimensions from the PDF MediaBox (PdfOxide's native API: the managed one has no page size).
        /// Falls back to word bounding-box estimation if PdfOxide can't read it,
        /// and to A4 (595 × 842 pt) when no words are extractable.
        /// </summary>
        public (float Width, float Height) PageSize(int pageIndex)
        {
            // The MediaBox is always the correct physical page size. From the document PdfOxide already has open (until
            // 2026-10-17, iTextSharp parsed the whole PDF again for it).
            if (PdfOxideNative.PageMediaBox(_doc, pageIndex) is { } mediaBox) return mediaBox;

            var words = _doc.ExtractWords(pageIndex);

            float w = 595f;  // A4 default
            float h = 842f;

            if (words is { Length: > 0 })
            {
                w = words.Max(word => word.X + word.W);
                h = words.Max(word => word.Y + word.H);
            }

            return (w, h);
        }

        /// <summary>PdfOxide's words: native with font metadata, or managed as a fallback.</summary>
        public IReadOnlyList<PdfWordInfo> Words(int pageIndex)
        {
            if (!s_nativeFontUnavailable)
            {
                // True point size from the native layer. This is what Bytescout reported and what the
                // legacy FontSizeRatio default (0.75) was calibrated against.
                try { return PdfOxideNative.ExtractWords(_doc, pageIndex); }
                catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException or NotSupportedException)
                {
                    s_nativeFontUnavailable = true;
                }
            }

            // Fallback (pre-H1 behaviour): managed words, with box height standing in for font size and no font name.
            var words = _doc.ExtractWords(pageIndex);
            if (words == null || words.Length == 0) return Array.Empty<PdfWordInfo>();
            return words.Select(w => new PdfWordInfo(w.Text, w.X, w.Y, w.W, w.H, w.H, string.Empty, false, w.RotationDegrees)).ToList();
        }

        // ── Optional capabilities ─────────────────────────────────────────────

        public bool GlyphsAvailable => !s_nativeFontUnavailable;

        public IReadOnlyList<PdfGlyph> Glyphs(int pageIndex) => PdfOxideNative.ExtractGlyphs(_doc, pageIndex);

        /// <summary>PdfOxide's own page text. It uses bare LF; the reader normalises line breaks.</summary>
        public string PageText(int pageIndex) => _doc.ExtractText(pageIndex) ?? string.Empty;

        public bool AnnotationsAvailable => !s_nativeFontUnavailable;

        public IReadOnlyList<PdfAnnotation> Annotations(int pageIndex) => PdfOxideNative.ExtractAnnotations(_doc, pageIndex);

        public IReadOnlyList<PdfFormField> FormFields() =>
            _doc.GetFormFields().Select(f => new PdfFormField(f.Name ?? "", f.FieldType ?? "", FieldValue(f.Value ?? ""))).ToList();

        public IReadOnlyList<RectangleF> FindAll(int pageIndex, string text, bool caseSensitive)
        {
            var results = _doc.SearchPage(pageIndex, text, caseSensitive);
            if (results == null || results.Length == 0) return Array.Empty<RectangleF>();
            return results.Select(r => new RectangleF(r.X, r.Y, r.W, r.H)).ToList();
        }

        public bool OcrAvailable => _ocr.Engine != null;

        public string? OcrProblem => _ocr.Problem;

        public bool TryOcrPage(int pageIndex, out string text)
        {
            text = string.Empty;
            if (_ocr.Engine == null || !OcrEngine.PageNeedsOcr(_doc, pageIndex)) return false;
            lock (_ocr.CallGate) text = _ocr.Engine.ExtractText(_doc, pageIndex) ?? string.Empty;
            return true;
        }

        public IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>> TableTexts(int pageIndex) =>
            s_nativeFontUnavailable
                ? Array.Empty<IReadOnlyList<IReadOnlyList<string>>>()
                : PdfOxideNative.ExtractTables(_doc, pageIndex);

        // ── Form-field values ─────────────────────────────────────────────────

        /// <summary>
        /// Decodes PdfOxide's Debug-formatted field value: <c>Text("x")</c> and <c>Name("x")</c> (a name prints as
        /// <c>/x</c>, as Bytescout printed the raw token), <c>Array(["a", "b"])</c> (joined with spaces). <c>None</c> and
        /// anything unrecognised return null.
        /// </summary>
        internal static string? FieldValue(string debug)
        {
            if (debug.StartsWith("Text(", StringComparison.Ordinal)) return DebugStrings(debug).FirstOrDefault();
            if (debug.StartsWith("Name(", StringComparison.Ordinal)) return DebugStrings(debug).Select(s => "/" + s).FirstOrDefault();
            if (debug.StartsWith("Array(", StringComparison.Ordinal)) return string.Join(" ", DebugStrings(debug));
            return null;
        }

        // Every Rust-Debug-quoted string in s, unescaped (\" \\ \n \r \t \' \0 \u{XXXX}).
        private static IEnumerable<string> DebugStrings(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '"') continue;
                var sb = new StringBuilder();
                for (i++; i < s.Length && s[i] != '"'; i++)
                {
                    if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
                    char e = s[++i];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case '0': sb.Append('\0'); break;
                        case 'u' when i + 1 < s.Length && s[i + 1] == '{':
                            int close = s.IndexOf('}', i);
                            if (close > 0 && int.TryParse(s.AsSpan(i + 2, close - i - 2), System.Globalization.NumberStyles.HexNumber, null, out int cp)
                                && cp <= 0x10FFFF && (cp < 0xD800 || cp > 0xDFFF))
                            {
                                sb.Append(char.ConvertFromUtf32(cp));
                                i = close;
                            }
                            else sb.Append(e);
                            break;
                        default: sb.Append(e); break;
                    }
                }
                yield return sb.ToString();
            }
        }

        // ── IDisposable ───────────────────────────────────────────────────────

        public void Dispose()
        {
            // Also frees the native document when NativeLifetime == Adopted (installed finalizer).
            _doc?.Dispose();
            // The OCR engine is shared by every document opened with the same directory; it lives for the process.
        }
    }
}
