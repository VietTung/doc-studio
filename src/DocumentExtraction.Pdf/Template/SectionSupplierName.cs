using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionSupplierName : InvoiceSection
    {
        public SectionSupplierName()
        {
            this.DataFormat = SectionDataFormat.MultiWords;
        }

        public override FindStringResult FindString(string text)
        {
            string keywords = this.Keywords;

            FindStringResult result = TextHelper.FindFollowingString(text,
                            keywords,
                            s => @"^[\w|\s|&]+\s+" + s,
                            RegexOptions.IgnoreCase | RegexOptions.RightToLeft);

            result.Text = result.Match;
            return result;
        }

        public override string ResolveKeyword(string text)
        {
            return base.ResolveKeyword(text);
        }

    }
}
