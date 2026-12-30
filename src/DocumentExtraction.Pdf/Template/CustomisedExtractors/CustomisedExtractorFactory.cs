namespace DocumentExtraction.Pdf.Template.CustomisedExtractors
{
    /// <summary>
    /// Picks the extractor for a customisation code. Customised extractors are registered here by code; there are none
    /// today, so every code gets the standard one.
    /// </summary>
    public class CustomisedExtractorFactory
    {
        private static readonly Dictionary<string, Func<InvoicePageTemplate, Stream, CustomisedInvoiceExtractor>> ByCode =
            new(StringComparer.Ordinal);

        public static CustomisedInvoiceExtractor GetExtractor(string? code, InvoicePageTemplate template, Stream document) =>
            !string.IsNullOrEmpty(code) && ByCode.TryGetValue(code, out var create)
                ? create(template, document)
                : new CustomisedInvoiceExtractor(template, document);
    }
}