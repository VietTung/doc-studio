namespace DocumentExtraction.Domain.Shared.Helpers
{
    /// <summary>
    /// Splits a mapped boundary's extracted text into a keyword part and a value part, mirroring
    /// the WinForms mapping tool's slicing (FormInvoiceConfig.pdfViewer_SelectionRectangleChanged).
    ///
    /// The rationale: a mapping rectangle usually captures both the field's label and its value.
    /// - **Metadata sections** are laid out horizontally: "&lt;keyword words&gt; &lt;value&gt;" — the rightmost
    ///   whitespace token is the value, the rest are keywords.
    /// - **Invoice-detail columns** are laid out vertically: "&lt;column header&gt;\n&lt;value1&gt;\n&lt;value2&gt;…" —
    ///   the first line is the keyword (column header), the remaining lines are the value(s).
    /// - The **details container** (and unknown/absent types) take the whole text as the value with
    ///   no keyword.
    ///
    /// Lives in Shared so both the web Template API and the WinForms tool can converge on the same
    /// slicing behaviour.
    /// </summary>
    public static class MappingTextSlicer
    {
        private enum SliceMode { None, Horizontal, Vertical }

        public static (string Keywords, string Value) Slice(string? text, string? sectionType)
        {
            var trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0)
                return (string.Empty, string.Empty);

            switch (ClassifyMode(sectionType))
            {
                case SliceMode.Vertical:
                {
                    var lines = trimmed.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0)
                        return (string.Empty, string.Empty);
                    var keywords = lines[0].Trim();
                    var value = string.Join("\n", lines.Skip(1).Select(l => l.Trim())).Trim();
                    return (keywords, value);
                }
                case SliceMode.Horizontal:
                {
                    // Split on any whitespace; the rightmost token is the value, the rest are keywords.
                    var tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length <= 1)
                        return (string.Empty, trimmed); // single token → no keyword, value is the word
                    var value = tokens[^1];
                    var keywords = string.Join(" ", tokens.Take(tokens.Length - 1));
                    return (keywords, value);
                }
                default:
                    return (string.Empty, trimmed);
            }
        }

        private static SliceMode ClassifyMode(string? sectionType)
        {
            if (string.IsNullOrWhiteSpace(sectionType))
                return SliceMode.None;

            // Tolerate the DataContract discriminator form "SectionX:#Namespace".
            var t = sectionType.Split(':')[0].Trim();

            if (t.Equals("SectionInvoiceDetails", StringComparison.Ordinal))
                return SliceMode.None; // the details table container — whole area, no keyword
            if (t.StartsWith("SectionInvoiceDetails", StringComparison.Ordinal))
                return SliceMode.Vertical; // a detail column (Quantity/UnitPrice/Description/…)

            return SliceMode.Horizontal; // metadata field (InvoiceNumber/Date/Total/…)
        }
    }
}
