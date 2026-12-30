using DocumentExtraction.Pdf.Abstractions;
using PdfOxide.Core;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DocumentExtraction.Pdf.Libraries.Oxide
{
    /// <summary>
    /// Direct P/Invoke shim over PdfOxide's native library (<c>pdf_oxide</c>) for data the managed API doesn't expose,
    /// plus a fix for a native memory leak.
    ///
    /// <para><b>Why native.</b> The managed <c>ExtractWords</c>/<c>ExtractChars</c> return only text and box. Font size,
    /// font name and bold exist in the native library but aren't surfaced: 540 of the 858 functions the managed
    /// <c>NativeMethods</c> declares aren't even exported by the 0.3.38 DLL. Every entry point used here was checked
    /// against the PdfOxide <b>v0.3.78</b> FFI source (<c>src/ffi.rs</c>): strings come back as owned <c>CString</c>s
    /// freed with <c>free_string</c>, and lists are boxes freed with <c>*_list_free</c>.
    /// <see cref="RequiredExports"/> is pinned by a gate test, so a package bump that renames or drops one fails the
    /// build gate instead of failing at runtime.</para>
    ///
    /// <para><b>Leak fix.</b> PdfOxide 0.3.78's <c>PdfDocument.Dispose()</c> never calls <c>pdf_document_free</c>.
    /// Its <c>NativeHandle</c> comes from the marshaller's parameterless constructor, so it has no finalizer and
    /// <c>ReleaseHandle</c> does nothing. Measured: about <b>1.3 MB of native memory leaked per opened document</b>
    /// (3,000 opens of 5Ways1 → +3.8 GB; with the free → +2 MB). <see cref="AdoptNativeLifetime"/> installs
    /// <c>pdf_document_free</c> as that handle's finalizer, only when it has none, so a PdfOxide release that fixes
    /// this is never double-freed. Freeing then follows PdfOxide's own handle exactly: <c>Dispose()</c> frees it, and
    /// a reader nobody disposed is freed by the SafeHandle's GC finalizer. No separate owner object exists that could
    /// be collected while a <c>PdfDocument</c> call is still running.</para>
    /// </summary>
    internal static class PdfOxideNative
    {
        private const string Lib = "pdf_oxide";

        /// <summary>Every native export this shim calls. Pinned by <c>PdfOxideNativeTests</c>.</summary>
        internal static readonly string[] RequiredExports =
        {
            "pdf_document_free", "free_string",
            "pdf_document_extract_words", "pdf_oxide_word_count", "pdf_oxide_word_get_text", "pdf_oxide_word_get_bbox",
            "pdf_oxide_word_get_font_size", "pdf_oxide_word_get_font_name", "pdf_oxide_word_is_bold", "pdf_oxide_word_get_rotation", "pdf_oxide_word_list_free",
            "pdf_document_extract_chars", "pdf_oxide_char_count", "pdf_oxide_char_get_char", "pdf_oxide_char_get_bbox",
            "pdf_oxide_char_get_font_size", "pdf_oxide_char_get_font_name", "pdf_oxide_char_list_free",
            "pdf_document_get_page_annotations", "pdf_oxide_annotation_count", "pdf_oxide_annotation_get_subtype",
            "pdf_oxide_annotation_get_author", "pdf_oxide_annotation_get_content", "pdf_oxide_link_annotation_get_uri",
            "pdf_oxide_annotation_list_free",
            "pdf_document_extract_tables", "pdf_oxide_table_count", "pdf_oxide_table_get_row_count",
            "pdf_oxide_table_get_col_count", "pdf_oxide_table_get_cell_text", "pdf_oxide_table_list_free",
            "pdf_page_get_media_box",
            "document_editor_open_from_bytes", "document_editor_save_to_bytes", "document_editor_free",
        };

        // ── Native imports (all blittable, cdecl, as in PdfOxide's own NativeMethods) ──────────────

        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_document_free(nint doc);
        [DllImport(Lib, ExactSpelling = true)] private static extern void free_string(nint s);

        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_document_extract_words(nint doc, int page, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_word_count(nint words);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_word_get_text(nint words, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_word_get_bbox(nint words, int i, out float x, out float y, out float w, out float h, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern float pdf_oxide_word_get_font_size(nint words, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_word_get_font_name(nint words, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern byte pdf_oxide_word_is_bold(nint words, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern float pdf_oxide_word_get_rotation(nint words, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_word_list_free(nint words);

        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_document_extract_chars(nint doc, int page, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_char_count(nint chars);
        [DllImport(Lib, ExactSpelling = true)] private static extern uint pdf_oxide_char_get_char(nint chars, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_char_get_bbox(nint chars, int i, out float x, out float y, out float w, out float h, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern float pdf_oxide_char_get_font_size(nint chars, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_char_get_font_name(nint chars, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_char_list_free(nint chars);

        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_document_get_page_annotations(nint doc, int page, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_annotation_count(nint annots);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_annotation_get_subtype(nint annots, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_annotation_get_author(nint annots, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_annotation_get_content(nint annots, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_link_annotation_get_uri(nint annots, int i, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_annotation_list_free(nint annots);

        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_document_extract_tables(nint doc, int page, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_table_count(nint tables);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_table_get_row_count(nint tables, int table, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern int pdf_oxide_table_get_col_count(nint tables, int table, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern nint pdf_oxide_table_get_cell_text(nint tables, int table, int row, int col, out int err);
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_oxide_table_list_free(nint tables);

        [DllImport(Lib, ExactSpelling = true)] private static extern void document_editor_free(nint editor);

        // v0.3.78 src/ffi.rs page_box_fn!: the page's MediaBox from PdfDocument::get_page_media_box. Despite the FFI's
        // parameter names it returns the box's corners (llx, lly, urx, ury): a box of [8 8 603 850] comes back as 603 wide.
        [DllImport(Lib, ExactSpelling = true)] private static extern void pdf_page_get_media_box(nint doc, int page, out float llx, out float lly, out float urx, out float ury, out int err);

        // ── Reaching PdfOxide's native document handle (internal in 0.3.78; public in 0.3.38) ─────

        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly PropertyInfo? NativeHandleProperty = typeof(PdfDocument).GetProperty("NativeHandle", Instance);
        private static readonly FieldInfo? FinalizerField = NativeHandleProperty?.PropertyType.GetField("_finalizer", Instance);

        /// <summary>True when the reflection points this shim relies on resolve. Pinned by a gate test.</summary>
        internal static bool CanReachHandle =>
            NativeHandleProperty != null && typeof(SafeHandle).IsAssignableFrom(NativeHandleProperty.PropertyType) && FinalizerField != null;

        internal enum Lifetime { Adopted, AlreadyManaged, Unsupported }

        /// <summary>
        /// Makes disposing or collecting <paramref name="doc"/> free its native document (see class doc). Returns how
        /// the lifetime is handled: <c>Adopted</c> = we installed the free; <c>AlreadyManaged</c> = PdfOxide frees it
        /// itself (fixed upstream), so nothing was touched; <c>Unsupported</c> = internals changed, so the document leaks
        /// as before and the gate test flags it.
        /// </summary>
        internal static Lifetime AdoptNativeLifetime(PdfDocument doc)
        {
            if (!CanReachHandle) return Lifetime.Unsupported;
            var handle = (SafeHandle?)NativeHandleProperty!.GetValue(doc);
            if (handle == null || handle.IsInvalid) return Lifetime.Unsupported;
            if (FinalizerField!.GetValue(handle) != null) return Lifetime.AlreadyManaged;
            FinalizerField.SetValue(handle, (Action<nint>)pdf_document_free);
            return Lifetime.Adopted;
        }

        private static readonly FieldInfo? EditorHandleField = typeof(DocumentEditor).GetField("_handle", Instance);

        /// <summary>
        /// The PDF re-saved by PdfOxide's editor: a clean file (new cross-reference table and trailer) from one that
        /// only PdfOxide can parse. Null when PdfOxide can't either. The editor's handle has the same missing free as
        /// <see cref="PdfDocument"/>'s, so it gets <c>document_editor_free</c> the same way (<see cref="AdoptNativeLifetime"/>).
        /// </summary>
        internal static byte[]? Resave(byte[] pdf)
        {
            try
            {
                using var editor = DocumentEditor.OpenFromBytes(pdf);
                if (EditorHandleField?.GetValue(editor) is SafeHandle handle && !handle.IsInvalid && FinalizerField?.GetValue(handle) == null)
                    FinalizerField!.SetValue(handle, (Action<nint>)document_editor_free);
                var saved = editor.SaveToBytes();
                return saved.Length > 0 ? saved : null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return null;
            }
        }

        /// <summary>Raw native document pointer. Callers must keep <paramref name="doc"/> alive across the native call (GC.KeepAlive).</summary>
        internal static nint GetHandle(PdfDocument doc)
        {
            if (!CanReachHandle) throw new NotSupportedException("PdfOxide internals changed: PdfDocument.NativeHandle not found.");
            return ((SafeHandle)NativeHandleProperty!.GetValue(doc)!).DangerousGetHandle();
        }

        // ── Extraction ─────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// The page's MediaBox size in points, or null when PdfOxide can't give one. Not exposed by the managed API;
        /// read here since 2026-10-17, replacing a second parse of the whole PDF by iTextSharp.
        /// </summary>
        internal static (float Width, float Height)? PageMediaBox(PdfDocument doc, int page)
        {
            try
            {
                pdf_page_get_media_box(GetHandle(doc), page, out float llx, out float lly, out float urx, out float ury, out int err);
                float w = urx - llx, h = ury - lly;
                return err == 0 && w > 0 && h > 0 ? (w, h) : null;
            }
            finally
            {
                GC.KeepAlive(doc);
            }
        }

        /// <summary>
        /// Same native word list as managed <c>PdfDocument.ExtractWords</c> (same order and boxes), plus font size,
        /// dominant font name, bold and rotation.
        /// </summary>
        internal static List<PdfWordInfo> ExtractWords(PdfDocument doc, int page)
        {
            var result = new List<PdfWordInfo>();
            nint words = pdf_document_extract_words(GetHandle(doc), page, out int err);
            try
            {
                ThrowIfError(err, nameof(pdf_document_extract_words));
                if (words == 0) return result;
                int n = pdf_oxide_word_count(words);
                result.Capacity = n;
                for (int i = 0; i < n; i++)
                {
                    string text = TakeString(pdf_oxide_word_get_text(words, i, out _));
                    pdf_oxide_word_get_bbox(words, i, out float x, out float y, out float w, out float h, out _);
                    float size = pdf_oxide_word_get_font_size(words, i, out _);
                    string font = TakeString(pdf_oxide_word_get_font_name(words, i, out _));
                    bool bold = pdf_oxide_word_is_bold(words, i, out _) != 0;
                    float rotation = pdf_oxide_word_get_rotation(words, i, out _);
                    result.Add(new PdfWordInfo(text, x, y, w, h, size, font, bold, rotation));
                }
                return result;
            }
            finally
            {
                if (words != 0) pdf_oxide_word_list_free(words);
                GC.KeepAlive(doc);
            }
        }

        /// <summary>Every glyph on the page, with its own point size and font name.</summary>
        internal static List<PdfGlyph> ExtractGlyphs(PdfDocument doc, int page)
        {
            var result = new List<PdfGlyph>();
            nint chars = pdf_document_extract_chars(GetHandle(doc), page, out int err);
            try
            {
                ThrowIfError(err, nameof(pdf_document_extract_chars));
                if (chars == 0) return result;
                int n = pdf_oxide_char_count(chars);
                result.Capacity = n;
                for (int i = 0; i < n; i++)
                {
                    uint cp = pdf_oxide_char_get_char(chars, i, out _);
                    pdf_oxide_char_get_bbox(chars, i, out float x, out float y, out float w, out float h, out _);
                    float size = pdf_oxide_char_get_font_size(chars, i, out _);
                    string font = TakeString(pdf_oxide_char_get_font_name(chars, i, out _));
                    result.Add(new PdfGlyph(CodePoint(cp), x, y, w, h, size, font));
                }
                return result;
            }
            finally
            {
                if (chars != 0) pdf_oxide_char_list_free(chars);
                GC.KeepAlive(doc);
            }
        }

        /// <summary>
        /// The page's annotations in <c>/Annots</c> order, as PdfOxide parses them. PdfOxide reads <c>/T</c> and
        /// <c>/Contents</c> as UTF-8 (lossy). For UTF-16BE text strings, which Acrobat writes for comments, that leaves
        /// the byte-order mark as two U+FFFD characters and puts a NUL before each ASCII character. Such strings are
        /// repaired back to their ASCII text (see <see cref="RepairUtf16"/>).
        /// </summary>
        internal static List<PdfAnnotation> ExtractAnnotations(PdfDocument doc, int page)
        {
            var result = new List<PdfAnnotation>();
            nint annots = pdf_document_get_page_annotations(GetHandle(doc), page, out int err);
            try
            {
                ThrowIfError(err, nameof(pdf_document_get_page_annotations));
                if (annots == 0) return result;
                int n = pdf_oxide_annotation_count(annots);
                result.Capacity = n;
                for (int i = 0; i < n; i++)
                {
                    string subtype = TakeString(pdf_oxide_annotation_get_subtype(annots, i, out _));
                    string? title = RepairUtf16(TakeStringOrNull(pdf_oxide_annotation_get_author(annots, i, out _)));
                    string? contents = RepairUtf16(TakeStringOrNull(pdf_oxide_annotation_get_content(annots, i, out _)));
                    string? uri = TakeStringOrNull(pdf_oxide_link_annotation_get_uri(annots, i, out _));
                    result.Add(new PdfAnnotation(subtype, title, contents, uri));
                }
                return result;
            }
            finally
            {
                if (annots != 0) pdf_oxide_annotation_list_free(annots);
                GC.KeepAlive(doc);
            }
        }

        // PdfOxide reports a table as a grid. Larger than this is a misdetection (a whole page of text), not a table.
        private const int MaxTableRows = 500, MaxTableColumns = 60;

        /// <summary>
        /// The page's tables as PdfOxide detects them: for each table, its rows of cell text. PdfOxide gives no cell
        /// positions (<c>pdf_table_get_bounds</c> isn't exported), so this is text only.
        /// </summary>
        internal static List<IReadOnlyList<IReadOnlyList<string>>> ExtractTables(PdfDocument doc, int page)
        {
            var result = new List<IReadOnlyList<IReadOnlyList<string>>>();
            nint tables = pdf_document_extract_tables(GetHandle(doc), page, out int err);
            try
            {
                ThrowIfError(err, nameof(pdf_document_extract_tables));
                if (tables == 0) return result;
                int n = pdf_oxide_table_count(tables);
                for (int t = 0; t < n; t++)
                {
                    int rows = pdf_oxide_table_get_row_count(tables, t, out _);
                    int cols = pdf_oxide_table_get_col_count(tables, t, out _);
                    if (rows <= 0 || cols <= 0 || rows > MaxTableRows || cols > MaxTableColumns) continue;
                    var grid = new List<IReadOnlyList<string>>(rows);
                    for (int r = 0; r < rows; r++)
                    {
                        var row = new string[cols];
                        for (int c = 0; c < cols; c++) row[c] = TakeString(pdf_oxide_table_get_cell_text(tables, t, r, c, out _));
                        grid.Add(row);
                    }
                    result.Add(grid);
                }
                return result;
            }
            finally
            {
                if (tables != 0) pdf_oxide_table_list_free(tables);
                GC.KeepAlive(doc);
            }
        }

        /// <summary>
        /// Undoes PdfOxide's lossy UTF-8 read of a UTF-16BE string: drops the mangled byte-order mark and the NUL high
        /// bytes. Characters outside ASCII were already lost natively and stay U+FFFD.
        /// </summary>
        internal static string? RepairUtf16(string? s)
        {
            if (s == null || !s.StartsWith("\uFFFD\uFFFD", StringComparison.Ordinal)) return s;
            return s.Substring(2).Replace("\0", string.Empty);
        }

        private static string TakeString(nint p) => TakeStringOrNull(p) ?? string.Empty;

        private static string? TakeStringOrNull(nint p)
        {
            if (p == 0) return null;
            try { return Marshal.PtrToStringUTF8(p); }
            finally { free_string(p); }
        }

        // Managed ExtractChars truncates with (char)cp; keep astral code points, and map invalid ones to U+FFFD.
        private static string CodePoint(uint cp) =>
            cp <= 0x10FFFF && (cp < 0xD800 || cp > 0xDFFF) ? char.ConvertFromUtf32((int)cp) : "�";

        private static void ThrowIfError(int err, string call)
        {
            if (err != 0) throw new InvalidOperationException($"PdfOxide native call {call} failed with error code {err}.");
        }
    }
}
