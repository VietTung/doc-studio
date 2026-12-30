using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionTotalAmountExclGST : InvoiceSection
    {
        public SectionTotalAmountExclGST()
        {
            this.DataFormat = SectionDataFormat.Currency;
            this.EnableOcrNumberOptions = true;
        }

        public override FindStringResult FindString(string text)
        {
            string keywords = this.Keywords;

            return new CurrencyStringFinder().FindText(text, keywords);
        }

        public override string ResolveKeyword(string text)
        {
            return new CurrentKeywordResolver().ResolveKeyword(text);
        }

    }
}
