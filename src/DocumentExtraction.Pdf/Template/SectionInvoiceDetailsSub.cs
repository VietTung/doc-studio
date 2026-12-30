using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Util;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Pdf.Template
{
    public abstract class SectionInvoiceDetailsSub : InvoiceSection
    {
        public SectionInvoiceDetailsSub()
        {
            this.DataFormat = SectionDataFormat.List;
        }

        public override bool IsValid(string[]? except = null)
        {
            if (this.Region == null || this.Region.IsEmpty)
                return true;
            else
                return CheckValue();
        }

        public abstract bool CheckValue();

        protected bool CheckNumber(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;

            string number = TextHelper.GetNumberStringFromText(text);

            double result = 0.0;
            if (double.TryParse(number, out result))
                return true;
            else
                return false;
        }

        protected bool CheckPrice(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;

            if (text.Contains("%")) return false;

            string priceString = TextHelper.FindMatchString(text, ApplicationConstant.REGEX_PATTERN.NUMBER_NO_NEGATIVE, RegexOptions.RightToLeft, 0).Text;

            return !string.IsNullOrWhiteSpace(priceString);
        }

        protected bool CheckValidValue(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string[] invalidValueWords = new string[] { "total", "gst", "invoice", "date", "phone", "fax", "order", "delivery", "number", "customer" };

            text = text.Trim().ToLower();
            foreach (var word in invalidValueWords)
            {
                if (Regex.IsMatch(text, string.Format(@"\b{0}\b", word)))
                    return false;
            }

            return true;
        }
    }

    public class SectionInvoiceDetailsItemNumber : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsItemNumber()
        {
            this.DataFormat = SectionDataFormat.Word;
            this.EnableReadTextFrom = true;
            this.EnablePreserveTextFormatOption = true;
        }

        public override bool CheckValue()
        {
            return CheckValidValue(this.Text);
        }
    }

    public class SectionInvoiceDetailsDescription : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsDescription()
        {
            this.DataFormat = SectionDataFormat.MultiWords;
            this.EnableReadTextFrom = true;
            this.EnableRemoveNewLineCodeOption = true;
            this.EnablePreserveTextFormatOption = true;
        }

        public override bool CheckValue()
        {
            return CheckValidValue(this.Text);

        }
    }


    public class SectionInvoiceDetailsQuantity : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsQuantity()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableReadTextFrom = true;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return CheckNumber(this.Text);
        }

        public double GetValue()
        {
            return GetValueFromText(this.Text);
        }

        public double GetValueFromText(string text)
        {
            return TextHelper.GetNumberFromString(text);
        }
    }

    public class SectionInvoiceDetailsWeight : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsWeight()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return CheckNumber(this.Text);
        }

        public double GetValue()
        {
            return GetValueFromText(this.Text);
        }

        public double GetValueFromText(string text)
        {
            return TextHelper.GetNumberFromString(text);
        }
    }


    public class SectionInvoiceDetailsUnit : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsUnit()
        {
            this.DataFormat = SectionDataFormat.Word;
            this.EnableUnitConversionOption = true;
            this.EnableReadTextFrom = true;
        }

        public override bool CheckValue()
        {
            return !string.IsNullOrWhiteSpace(this.Text);
        }

        public override FindStringResult FindString(string text)
        {
            var result = new FindStringResult()
            {
                Found = false,
                Text = text
            };

            if (string.IsNullOrEmpty(text)) return result;

            var number = TextHelper.GetNumberStringFromText(text);
            if (!string.IsNullOrEmpty(number))
            {
                var index = text.IndexOf(number);
                if (index >= 0)
                {
                    var start = index + number.Length;
                    var uom = text.Substring(start);
                    if (!string.IsNullOrEmpty(uom))
                    {
                        //get the first word
                        var pat = @"\w+\b";
                        var match = Regex.Match(uom, pat);
                        if (match.Success)
                        {
                            result.Found = true;
                            result.Text = match.Value;
                            result.Match = match.Value;
                            result.Index = start;
                            result.Length = match.Value.Length;

                            return result;
                        }

                    }
                }
            }

            return result;
        }
    }

    public class SectionInvoiceDetailsBrand : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsBrand()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableReadTextFrom = true;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return true;
        }

        public string GetValue()
        {
            return this.Text;
        }
    }

    /// <summary>
    /// Tax-exclusive Price
    /// </summary>
    public class SectionInvoiceDetailsUnitPrice : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsUnitPrice()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableReadTextFrom = true;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return CheckPrice(this.Text);
        }

        public double GetValue()
        {
            return TextHelper.GetUnitPriceFromText(this.Text);
        }        
    }

    /// <summary>
    /// Tax-inclusive Price
    /// </summary>
    public class SectionInvoiceDetailsTaxInclusiveUnitPrice : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsTaxInclusiveUnitPrice()
        {
            this.DataFormat = SectionDataFormat.Number;
        }

        public override bool CheckValue()
        {
            return CheckPrice(this.Text);
        }

        public double GetValue()
        {
            return TextHelper.GetUnitPriceFromText(this.Text);
        }
        
    }

    public class SectionInvoiceDetailsDiscount : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsDiscount()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
            this.EnableReadTextFrom = true;
        }

        public override bool CheckValue()
        {
            return true;
        }

        public double GetValue()
        {
            return GetValueFromText(this.Text);
        }

        public double GetValueFromText(string text)
        {
            return TextHelper.GetNumberFromString(text);
        }
    }

    public class SectionInvoiceDetailsSubTotal : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsSubTotal()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return CheckPrice(this.Text);
        }

        public double GetValue()
        {
            return TextHelper.GetCurrencyFromString(this.Text);
        }
    }

    public class SectionInvoiceDetailsTaxAmount : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsTaxAmount()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
            //this.DecimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.SECTION_TAX_DECIMAL_POINT; // The default value is set in InvoicePageTemplate.BuildDefaultTemplate()
        }

        public override bool CheckValue()
        {
            return true;
        }

        public double GetValue()
        {
            return GetValueFromText(this.Text);
        }

        public double GetValueFromText(string text)
        {
            return TextHelper.GetNumberFromString(text);
        }
    }

    public class SectionInvoiceDetailsWetAmount : SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsWetAmount()
        {
            this.DataFormat = SectionDataFormat.Number;
            this.EnableOcrNumberOptions = true;
            this.EnableDecimalPoint = true;
        }

        public override bool CheckValue()
        {
            return true;
        }

        public double GetValue()
        {
            return GetValueFromText(this.Text);
        }

        public double GetValueFromText(string text)
        {
            return TextHelper.GetNumberFromString(text);
        }
    }

    public class SectionInvoiceDetailsStockCategory: SectionInvoiceDetailsSub
    {
        public SectionInvoiceDetailsStockCategory()
        {
            this.DataFormat = SectionDataFormat.MultiWords;
            this.EnableReadTextFrom = true;
            this.EnableRemoveNewLineCodeOption = true;
            this.EnablePreserveTextFormatOption = true;
        }

        public override bool CheckValue()
        {
            return CheckValidValue(this.Text);

        }
    }
}
