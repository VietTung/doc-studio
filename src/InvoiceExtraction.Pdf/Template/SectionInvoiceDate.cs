using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using InvoiceRipper.Common;
using InvoiceRipper.Util;

namespace InvoiceRipper.Template
{
    public class SectionInvoiceDate : InvoiceSection
    {
        public SectionInvoiceDate()
        {
            this.DataFormat = SectionDataFormat.Date;
            this.EnableRemoveNewLineCodeOption = true;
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
