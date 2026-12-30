
using InvoiceRipper.Util;
namespace InvoiceRipper.Template
{
    public class SectionTotalDiscount: InvoiceSection
    {
        public SectionTotalDiscount()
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
