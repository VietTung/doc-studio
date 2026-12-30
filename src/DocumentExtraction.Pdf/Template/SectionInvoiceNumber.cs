using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionInvoiceNumber : InvoiceSection
    {
        private string pattern = @"\w+"; // match format 'Number: IN001234', 'Invoice No. : D001234', etc.

        public SectionInvoiceNumber()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableRemoveNewLineCodeOption = true;
        }

        public override FindStringResult FindString(string text)
        {
            string keywords = this.Keywords;

            FindStringResult result = TextHelper.FindFollowingString(text,
                            keywords,
                            s => @"\b(" + s + @")\W+(" + pattern + ")",
                            RegexOptions.IgnoreCase);

            return result;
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
