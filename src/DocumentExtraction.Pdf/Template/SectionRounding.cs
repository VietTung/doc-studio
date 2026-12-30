
using DocumentExtraction.Pdf.Util;
namespace DocumentExtraction.Pdf.Template
{
    public class SectionRounding: InvoiceSection
    {
        public SectionRounding()
        {
            this.DataFormat = SectionDataFormat.Currency;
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
