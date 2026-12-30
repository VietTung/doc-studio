using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionReferenceNumber : InvoiceSection
    {
        private string pattern = @"\w+";

        public SectionReferenceNumber()
        {
            this.DataFormat = SectionDataFormat.Number;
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
