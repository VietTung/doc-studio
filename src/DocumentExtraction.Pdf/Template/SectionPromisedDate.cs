using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionPromisedDate : InvoiceSection
    {
        public SectionPromisedDate()
        {
            this.DataFormat = SectionDataFormat.Date;
            this.EnableFollowingMonthDueDateOption = true;
        }

        public override FindStringResult FindString(string text)
        {
            string keywords = this.Keywords;

            return new DateStringFinder().FindText(text, keywords);
        }

        public override string ResolveKeyword(string text)
        {
            return new DateStringFinder().ResolveKeyword(text);
        }

    }
}
