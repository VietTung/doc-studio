using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Pdf.Template;

namespace DocumentExtraction.Pdf.Common
{
    /// <summary>
    /// Template XML saved before the namespaces were renamed. <c>DataContractSerializer</c> writes the .NET namespace into
    /// the XML and silently skips, or refuses, elements in one it doesn't know. The names below are therefore stored data:
    /// they must stay as they were when the templates were saved, and are mapped onto the current ones before reading.
    /// </summary>
    public static class TemplateXmlCompatibility
    {
        private const string ContractRoot = "http://schemas.datacontract.org/2004/07/";

        private static readonly (string Legacy, string Current)[] Namespaces =
        {
            (ContractRoot + "InvoiceRipper.Common", ContractRoot + typeof(RegexPattern).Namespace),
            (ContractRoot + "InvoiceRipperV3.Shared.Helpers", ContractRoot + typeof(RegexPattern).Namespace),
            (ContractRoot + "InvoiceRipper.Template", ContractRoot + typeof(InvoicePageTemplate).Namespace),
        };

        /// <summary>The XML with legacy contract namespaces replaced by the current ones.</summary>
        public static string Upgrade(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return xml;
            foreach (var (legacy, current) in Namespaces) xml = xml.Replace(legacy, current, StringComparison.Ordinal);
            return xml;
        }
    }
}