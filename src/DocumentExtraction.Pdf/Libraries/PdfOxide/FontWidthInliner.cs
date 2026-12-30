using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace DocumentExtraction.Pdf.Libraries.Oxide
{
    /// <summary>
    /// Works around a font-cache collision in PdfOxide 0.3.78 that makes one document's text depend on which
    /// documents the process read before it.
    ///
    /// <para><b>The bug.</b> PdfOxide keeps a process-wide cache of parsed fonts. Its key covers a font's name,
    /// subtype, encoding and character range, and the <c>/Widths</c> array only when that array is written inline in
    /// the font dictionary. When <c>/Widths</c> is an indirect reference (<c>/Widths 12 0 R</c>), the widths are left
    /// out of the key. Two non-embedded fonts named <c>Arial</c> with different widths then share one cache entry, and
    /// the document read second gets the first one's glyph advances. Word gaps move: one sample read after another
    /// gives <c>toler ance</c> and <c>bone- in</c>. In the sample corpus, 48 of 2,247 files changed output with
    /// processing order. The cache can't be cleared or disabled from .NET: the native library doesn't export it.</para>
    ///
    /// <para><b>The fix.</b> Before PdfOxide opens a PDF, rewrite it so every simple font carries its
    /// <c>/Widths</c> inline. The cache key then includes the widths, so different fonts stop colliding while
    /// identical fonts still share. Nothing else in the document changes. Measured on the corpus: order dependence
    /// 48 → 0 files; about 10% of files need the rewrite, at about 3 ms each. It also corrects five files
    /// that PdfOxide misread even on their own, measuring bold text with regular widths.</para>
    ///
    /// <para><b>How (since 2026-10-17).</b> PDFsharp only parses the file to find those fonts; the rewrite is an
    /// incremental update appended to the original bytes: each such font dictionary again, with its widths inline,
    /// and a cross-reference section for them. Every original byte stays as it was. Until 2026-10-17 iTextSharp 4.1.6
    /// re-saved the whole file; it was not safe on several threads at once and could loop for good under load. A full
    /// PDFsharp re-save was tried and rejected: it changed what PdfOxide reads beyond the fonts (one sample lost
    /// "Signature:"), as a comparison with Pdfium showed.</para>
    ///
    /// <para>PDFsharp is stricter than PdfOxide: a file it can't parse (a broken trailer, say) is
    /// first re-saved by PdfOxide's own editor, and the update goes onto that clean copy. Encrypted files are left
    /// alone (an update would have to be encrypted too). On any failure the original bytes are returned, so the worst
    /// case is the old behaviour.</para>
    /// </summary>
    internal static class FontWidthInliner
    {
        internal enum Outcome { NotNeeded, Inlined, Skipped }

        private static readonly byte[] EncryptKey = Encoding.ASCII.GetBytes("/Encrypt");

        private static readonly byte[] WidthsKey = Encoding.ASCII.GetBytes("/Widths");
        private static readonly byte[] ObjectStreamKey = Encoding.ASCII.GetBytes("/ObjStm");

        internal static byte[] Apply(byte[] pdf) => Apply(pdf, out _);

        /// <summary>Returns <paramref name="pdf"/> itself unless a font needed its widths inlined.</summary>
        internal static byte[] Apply(byte[] pdf, out Outcome outcome)
        {
            outcome = Outcome.NotNeeded;
            if (!MayHaveIndirectWidths(pdf)) return pdf;
            // An update to an encrypted file would have to be encrypted too.
            if (pdf.AsSpan().IndexOf(EncryptKey) >= 0) { outcome = Outcome.Skipped; return pdf; }

            if (TryInline(pdf, out var inlined) is { } done) { outcome = done; return inlined ?? pdf; }
            // PDFsharp couldn't parse it: update PdfOxide's clean copy instead.
            if (PdfOxideNative.Resave(pdf) is { } clean && TryInline(clean, out inlined) == Outcome.Inlined)
            {
                outcome = Outcome.Inlined;
                return inlined!;
            }
            outcome = Outcome.Skipped;
            return pdf;
        }

        /// <summary>
        /// Inlines the widths as an incremental update: Inlined (with the new bytes), NotNeeded (no such font after
        /// all), or null when PDFsharp can't parse the file.
        /// </summary>
        private static Outcome? TryInline(byte[] pdf, out byte[]? inlined)
        {
            inlined = null;
            try
            {
                using var input = new MemoryStream(pdf, writable: false);
                using var document = PdfReader.Open(input, PdfDocumentOpenMode.Import);
                var objects = document.Internals.GetAllObjects();
                // A dangling reference resolves to nothing; such a font is left as it is.
                var fonts = objects.OfType<PdfDictionary>()
                    .Where(d => d.IsIndirect && IsSimpleFontWithIndirectWidths(d) && d.Elements[WidthsName] is PdfReference { Value: PdfArray })
                    .ToList();
                if (fonts.Count == 0) return Outcome.NotNeeded;
                var root = PdfInternals.GetReference(document.Internals.Catalog);
                if (root == null || LastStartXref(pdf) is not { } previous) return null;
                int size = Math.Max(objects.Max(o => PdfInternals.GetObjectNumber(o)) + 1, LastSize(pdf));
                inlined = AppendUpdate(pdf, fonts, root, previous, size);
                return Outcome.Inlined;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return null;
            }
        }

        // ── The incremental update (PDF 32000-1 §7.5.6) ──────────────────────────────────────────────

        private static byte[] AppendUpdate(byte[] pdf, IReadOnlyList<PdfDictionary> fonts, PdfReference root, long previousXref, int size)
        {
            using var output = new MemoryStream(pdf.Length + fonts.Count * 1024 + 256);
            output.Write(pdf);
            var latin1 = Encoding.Latin1;
            void Write(string text) => output.Write(latin1.GetBytes(text));
            Write("\n");

            var offsets = new List<(int Number, int Generation, long Offset)>();
            foreach (var font in fonts.OrderBy(f => PdfInternals.GetObjectNumber(f)))
            {
                var id = PdfInternals.GetObjectID(font);
                offsets.Add((id.ObjectNumber, id.GenerationNumber, output.Position));
                var body = new StringBuilder();
                body.Append(id.ObjectNumber).Append(' ').Append(id.GenerationNumber).Append(" obj\n<<");
                foreach (var key in font.Elements.Keys)
                {
                    var value = font.Elements[key];
                    if (value == null) continue;
                    body.Append(Name(key)).Append(' ');
                    // The fix itself: the widths array written in place of its reference.
                    Item(body, key == WidthsName && value is PdfReference { Value: PdfArray widths } ? widths : value);
                }
                body.Append(">>\nendobj\n");
                Write(body.ToString());
            }

            long xref = output.Position;
            var table = new StringBuilder("xref\n");
            foreach (var (number, generation, offset) in offsets)
                table.Append(number).Append(" 1\n").Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(' ')
                     .Append(generation.ToString("D5", CultureInfo.InvariantCulture)).Append(" n\r\n");
            table.Append("trailer\n<< /Size ").Append(size).Append(" /Root ").Append(root.ObjectNumber).Append(' ').Append(root.GenerationNumber)
                 .Append(" R /Prev ").Append(previousXref).Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
            Write(table.ToString());
            return output.ToArray();
        }

        /// <summary>One PDF value in PDF syntax. Throws on a kind a font dictionary doesn't hold, so the file is skipped.</summary>
        private static void Item(StringBuilder sb, PdfItem item)
        {
            switch (item)
            {
                case PdfReference r: sb.Append(r.ObjectNumber).Append(' ').Append(r.GenerationNumber).Append(" R"); break;
                case PdfName n: sb.Append(Name(n.Value)); break;
                case PdfInteger i: sb.Append(i.Value.ToString(CultureInfo.InvariantCulture)); break;
                case PdfLongInteger l: sb.Append(l.Value.ToString(CultureInfo.InvariantCulture)); break;
                case PdfReal d: sb.Append(Number(d.Value)); break;
                case PdfBoolean b: sb.Append(b.Value ? "true" : "false"); break;
                case PdfNull: sb.Append("null"); break;
                case PdfString s:
                    sb.Append('<');
                    foreach (char c in s.Value)
                    {
                        if (c > 0xFF) throw new NotSupportedException("A string outside Latin-1 in a font dictionary.");
                        sb.Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                    }
                    sb.Append('>');
                    break;
                case PdfArray a:
                    sb.Append('[');
                    for (int k = 0; k < a.Elements.Count; k++)
                    {
                        if (k > 0) sb.Append(' ');
                        Item(sb, a.Elements[k]);
                    }
                    sb.Append(']');
                    break;
                case PdfDictionary d when !d.IsIndirect && d.Stream == null:
                    sb.Append("<<");
                    foreach (var key in d.Elements.Keys)
                    {
                        if (d.Elements[key] is not { } value) continue;
                        sb.Append(Name(key)).Append(' ');
                        Item(sb, value);
                    }
                    sb.Append(">>");
                    break;
                default:
                    throw new NotSupportedException("Unexpected " + item.GetType().Name + " in a font dictionary.");
            }
        }

        private static string Number(double value) =>
            value == Math.Floor(value) && Math.Abs(value) < 1e15 ? ((long)value).ToString(CultureInfo.InvariantCulture)
                : value.ToString("0.##########", CultureInfo.InvariantCulture);

        /// <summary>A name in PDF syntax: characters outside ! to ~, delimiters and # written as #xx.</summary>
        private static string Name(string name)
        {
            var sb = new StringBuilder("/");
            foreach (char c in name.StartsWith('/') ? name.AsSpan(1) : name.AsSpan())
            {
                if (c > 0xFF) throw new NotSupportedException("A name outside Latin-1.");
                if (c < 0x21 || c > 0x7E || "()<>[]{}/%#".Contains(c)) sb.Append('#').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static long? LastStartXref(byte[] pdf)
        {
            var m = Regex.Matches(Encoding.Latin1.GetString(pdf, Math.Max(0, pdf.Length - 2048), Math.Min(2048, pdf.Length)), @"startxref\s+(\d+)");
            return m.Count == 0 ? null : long.Parse(m[^1].Groups[1].Value, CultureInfo.InvariantCulture);
        }

        private static int LastSize(byte[] pdf)
        {
            var m = Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Size\s+(\d+)");
            return m.Count == 0 ? 0 : m.Select(x => int.TryParse(x.Groups[1].Value, out int n) ? n : 0).Max();
        }

        private const string WidthsName = "/Widths";

        // Type 0 and Type 3 fonts have no /Widths of this kind, and PdfOxide never shares Type 3 fonts across documents.
        private static bool IsSimpleFontWithIndirectWidths(PdfDictionary dict)
        {
            if (dict.Elements[WidthsName] is not PdfReference || dict.Elements["/BaseFont"] == null) return false;
            return dict.Elements["/Subtype"] is PdfName subtype && subtype.Value is "/TrueType" or "/Type1" or "/MMType1";
        }

        /// <summary>
        /// Cheap test on the raw bytes, so the ~90% of files that need nothing aren't parsed twice. True when the
        /// file has a <c>/Widths n g R</c> entry in plain sight, or has object streams, whose compressed font
        /// dictionaries this scan can't see.
        /// </summary>
        internal static bool MayHaveIndirectWidths(ReadOnlySpan<byte> pdf)
        {
            if (pdf.IndexOf(ObjectStreamKey) >= 0) return true;
            int from = 0;
            while (true)
            {
                int at = pdf.Slice(from).IndexOf(WidthsKey);
                if (at < 0) return false;
                from += at + WidthsKey.Length;
                if (IsIndirectReference(pdf.Slice(from))) return true;
            }
        }

        // Matches: optional whitespace, digits, whitespace, digits, whitespace, 'R'.
        private static bool IsIndirectReference(ReadOnlySpan<byte> s)
        {
            int i = SkipWhitespace(s, 0);
            int digits = SkipDigits(s, i);
            if (digits == i) return false;
            i = SkipWhitespace(s, digits);
            if (i == digits) return false;
            digits = SkipDigits(s, i);
            if (digits == i) return false;
            i = SkipWhitespace(s, digits);
            return i > digits && i < s.Length && s[i] == (byte)'R';
        }

        private static int SkipWhitespace(ReadOnlySpan<byte> s, int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\r' || s[i] == '\n' || s[i] == '\t' || s[i] == '\f' || s[i] == 0)) i++;
            return i;
        }

        private static int SkipDigits(ReadOnlySpan<byte> s, int i)
        {
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            return i;
        }
    }
}
