using InvoiceRipper.Abstractions;
using System.Linq;
using System.Text;

namespace InvoiceRipper.Core
{
    /// <summary>
    /// Builds the form-field and annotation text that Bytescout put <b>before</b> the page text whenever the extraction
    /// area covered the whole page. This is a port of Bytescout 8.0's
    /// <c>_EA3C._E258</c> (widgets) and <c>_E259</c> (other annotations), with every option at its default (on):
    /// <list type="bullet">
    /// <item>Markup annotations (<c>Text Line Square Circle Polygon PolyLine Highlight Underline Squiggly StrikeOut</c>) give
    /// <c>[Annotation]</c>, then <c>" " + /T</c> if present, then <c>CRLF + /Contents</c> if present.</item>
    /// <item><c>Stamp</c> gives the same shape with <c>[Stamp]</c>.</item>
    /// <item>A <c>Link</c> with a <c>/URI</c> action gives <c>[Link]</c>, then <c>" " + /T</c> if present, then <c>CRLF + URI</c>.</item>
    /// <item>A choice-field widget (<c>/FT /Ch</c>) gives <c>[ComboBox /T]</c>, then <c>" " + /V</c> if present. Text,
    /// button and signature widgets give nothing, as in Bytescout.</item>
    /// <item>Everything else (FreeText, Popup, Ink, FileAttachment …) gives nothing, as in Bytescout.</item>
    /// <item>Widgets come first, then the other annotations, each in <c>/Annots</c> order. Each non-empty entry ends with CRLF.</item>
    /// </list>
    /// <para><b>Known gaps</b> with the PdfOxide plug-in, because PdfOxide 0.3.78's native API doesn't expose the data:
    /// <list type="bullet">
    /// <item>Text rendered from appearance streams (<c>/AP</c>) is missing.</item>
    /// <item>The <c>/RC</c> rich-text fallback for an empty <c>/Contents</c> is missing.</item>
    /// <item>A stamp's <c>/Name</c> fallback is missing.</item>
    /// <item>A choice field's <c>/Opt</c> list and <c>/I</c> selection are missing.</item>
    /// <item>Links that also carry <c>/Dest</c> aren't excluded.</item>
    /// <item>A widget is matched to its field by name, so choice-field detection is approximate.</item>
    /// </list>
    /// Across the sample corpus (2,247 PDFs), 582 files have annotations: 1,182 URI links, 23 sticky notes,
    /// 2 highlights and 21 text-field widgets. None has a choice field, stamp or <c>/RC</c>-only note, so these gaps
    /// don't change corpus output except for AP text.</para>
    /// </summary>
    internal static class AnnotationText
    {
        internal const string CrLf = "\r\n";

        private static readonly HashSet<string> MarkupSubtypes = new(StringComparer.Ordinal)
        {
            "Text", "Line", "Square", "Circle", "Polygon", "PolyLine", "Highlight", "Underline", "Squiggly", "StrikeOut",
        };

        /// <param name="annotations">The page's annotations in <c>/Annots</c> order.</param>
        /// <param name="getFormFields">The document's form fields. Only called when the page has a widget.</param>
        internal static string Build(IReadOnlyList<PdfAnnotation> annotations, Func<IReadOnlyList<PdfFormField>> getFormFields)
        {
            if (annotations.Count == 0) return string.Empty;
            var sb = new StringBuilder();

            // _E258: widgets. Only choice fields produce text.
            IReadOnlyList<PdfFormField>? fields = null;
            foreach (var a in annotations)
            {
                if (a.Subtype != "Widget" || a.Title == null) continue;
                fields ??= getFormFields();
                var field = ChoiceField(fields, a.Title);
                if (field == null) continue;
                sb.Append("[ComboBox ").Append(a.Title).Append(']');
                string? value = field.Value.Value;
                if (value != null) sb.Append(' ').Append(value);
                EndEntry(sb);
            }

            // _E259: markup annotations, links and stamps.
            foreach (var a in annotations)
            {
                if (MarkupSubtypes.Contains(a.Subtype) || a.Subtype == "Stamp")
                {
                    sb.Append(a.Subtype == "Stamp" ? "[Stamp]" : "[Annotation]");
                    if (a.Title != null) sb.Append(' ').Append(a.Title);
                    if (a.Contents != null) sb.Append(CrLf).Append(a.Contents);
                }
                else if (a.Subtype == "Link" && a.Uri != null)
                {
                    sb.Append("[Link]");
                    if (a.Title != null) sb.Append(' ').Append(a.Title);
                    sb.Append(CrLf).Append(a.Uri);
                }
                EndEntry(sb);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Bytescout's <c>_E25D</c> output: the prefix, then the page text, each ending with CRLF when non-empty.
        /// Used only when the extraction area covers the whole page.
        /// </summary>
        internal static string Envelope(string prefix, string text)
        {
            var sb = new StringBuilder(prefix.Length + text.Length + 4);
            sb.Append(prefix);
            EndEntry(sb);
            sb.Append(text);
            if (text.Length > 0) EndEntry(sb);
            return sb.ToString();
        }

        /// <summary>Line breaks as Bytescout emitted them: CRLF, never a bare LF or CR.</summary>
        internal static string ToCrLf(string text) =>
            text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0
                ? text
                : text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", CrLf);

        private static void EndEntry(StringBuilder sb)
        {
            if (sb.Length > 0 && !(sb.Length > 1 && sb[^2] == '\r' && sb[^1] == '\n')) sb.Append(CrLf);
        }

        // Fields are named fully qualified ("parent.child"), while a widget's /T is its own partial name.
        private static PdfFormField? ChoiceField(IReadOnlyList<PdfFormField> fields, string title)
        {
            foreach (var f in fields)
                if (f.FieldType == "Choice" && (f.Name == title || f.Name.EndsWith("." + title, StringComparison.Ordinal)))
                    return f;
            return null;
        }
    }
}
