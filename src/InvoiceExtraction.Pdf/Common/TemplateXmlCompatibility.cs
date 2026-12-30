using InvoiceRipperV3.Shared.Helpers;

namespace InvoiceRipper.Common
{
    /// <summary>
    /// Template XML written before the RegexPattern unification. The legacy <c>InvoiceRipper.Common.RegexPattern</c>
    /// was deleted for <see cref="RegexPattern"/>, which moved its data-contract namespace,
    /// so <c>DataContractSerializer</c> silently skipped every pattern in a stored <c>template.xml</c> (V1 templates,
    /// the 1.49 migration): it loaded with no regex patterns at all (found by StoredTemplateRoundTripTests, 2026-10-18).
    /// The legacy namespace is mapped onto the current one before reading; nothing else in the document uses it.
    /// </summary>
    public static class TemplateXmlCompatibility
    {
        private const string ContractRoot = "http://schemas.datacontract.org/2004/07/";
        public const string LegacyRegexPatternNamespace = ContractRoot + "InvoiceRipper.Common";
        public static readonly string RegexPatternNamespace = ContractRoot + typeof(RegexPattern).Namespace;

        /// <summary>The XML with legacy contract namespaces replaced by the current ones.</summary>
        public static string Upgrade(string xml) =>
            string.IsNullOrEmpty(xml) || !xml.Contains(LegacyRegexPatternNamespace, StringComparison.Ordinal)
                ? xml
                : xml.Replace(LegacyRegexPatternNamespace, RegexPatternNamespace, StringComparison.Ordinal);
    }
}
