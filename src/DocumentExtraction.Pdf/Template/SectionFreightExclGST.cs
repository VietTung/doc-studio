using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionFreightExclGST : InvoiceSection 
    {
        public SectionFreightExclGST()
        {
            this.DataFormat = SectionDataFormat.Currency;
            this.EnableOcrNumberOptions = true;
            this.EnableTaxTypeOption = true;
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
