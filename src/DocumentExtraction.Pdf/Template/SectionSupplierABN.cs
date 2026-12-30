using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionSupplierABN : InvoiceSection
    {
        private string pattern = @"\d{2}\s\d{3}\s\d{3}\s\d{3}";  // ABN format in 'A.B.N 12 345 678 901'

        public SectionSupplierABN()
        {
            this.DataFormat = SectionDataFormat.Number;
        }

        public override FindStringResult FindString(string text)
        {
            string keywords = this.Keywords;

            return new ABNStringFinder().FindText(text, keywords);
        }

        public override string ResolveKeyword(string text)
        {
            string result = TextHelper.FindMatchString(text,
                                @"(.*)[\s|:](" + pattern + ")",
                                RegexOptions.RightToLeft,
                                1).Text;

            result = result.Trim();
            return result;
        }

    }
}
