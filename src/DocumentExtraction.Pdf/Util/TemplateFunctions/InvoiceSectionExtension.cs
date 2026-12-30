using DocumentExtraction.Pdf.Template.CustomisedExtractors;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;

namespace DocumentExtraction.Pdf.Util.TemplateFunctions
{
    public static class InvoiceSectionExtension
    {
        /// <summary>
        /// Getting the list of RegexPatterns from a child section (T)
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="invoiceSection"></param>
        /// <returns></returns>
        public static List<RegexPattern> GetRegexPatterns<T>(this InvoiceSection invoiceSection) where T : InvoiceSection
        {
            if (invoiceSection == null) return null;
            if (invoiceSection.Children == null || !invoiceSection.Children.Any()) return invoiceSection.RegexPatterns;

            var theSection = invoiceSection.FindChild<T>();
            if (theSection == null) return null;

            return theSection.RegexPatterns;
        }

        /// <summary>
        /// Checking if the child section (T) contains the list of RegexPatterns
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="invoiceSection"></param>
        /// <returns></returns>
        public static bool HasRegexPatterns<T>(this InvoiceSection invoiceSection) where T : InvoiceSection
        {
            var regexPatterns = invoiceSection.GetRegexPatterns<T>();
            return regexPatterns != null && regexPatterns.Any();
        }
    }
}
