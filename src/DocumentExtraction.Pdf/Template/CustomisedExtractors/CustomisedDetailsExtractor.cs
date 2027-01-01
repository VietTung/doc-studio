using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Linq;
using DocumentExtraction.Pdf.Util.TemplateFunctions;
using System.IO;

namespace DocumentExtraction.Pdf.Template.CustomisedExtractors
{
    public class CustomisedDetailsExtractor : InvoiceDetailsExtractor
    {
        protected const int DUPLICATE_OFFSET_LIMIT = 3;
        private const string HAVING_TAX = "having tax";
        private const string HAVING_WET = "having wet";

        protected InvoiceSection? root = null;
        protected SectionInvoiceDetails? section = null;

        private ExtractorBuilder? _extractorBuilder = null;
        protected IPdfTextReader textExtractor;
        protected IInvoiceDetector detector;

        private int _taxRate;
        public int GetTaxRate() {
            return _taxRate; // 10
        }

        public double GetTaxMultiply()
        {
            return 1 + (double)_taxRate / 100; //1.1
        }
        public double GetTaxPercentage()
        {
            return (double)_taxRate / 100; //0.1
        }

        //unused for now
        public double GetWETPercentage()
        {
            return ApplicationConstant.DEFAULT_TAX_RATE.WET_PERCENTAGE;
        }
        public double GetWETMultiply()
        {
            return ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY;
        }

        public MathRounder MathRounder { get; set; }

        public string[] FeeInLineValues { get; set; }

        public string[] PageBreakValues { get; set; }

        public InvoicePageTemplate InvoiceTemplate { get; set; }
        public Stream DocumentStream { get; set; }

        protected string[] taxIndicators = ApplicationConstant.TAX_KEYWORD;

        public string[] UnitConversionForUnitCodes { get; set; }

        public string[] exclusiveConverts { get; set; } = new string[] { };
        public string[] blackListConverts { get; set; } = new string[] { };

        public CustomisedDetailsExtractor(InvoiceSection root, IPdfTextReader extractor, IInvoiceDetector detector
            , int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS
            , InvoicePageTemplate? invoiceTemplate = null
            , Stream? documentStream = null)
        {
            if (root != null)
            {
                if (root is SectionInvoiceDetails)
                {
                    this.section = root as SectionInvoiceDetails;
                }
                else
                {
                    this.root = root;

                    var sect = root.FindChildByType(typeof(SectionInvoiceDetails));
                    if (sect != null)
                    {
                        this.section = sect as SectionInvoiceDetails;
                    }
                }
            }
            this.textExtractor = extractor;
            this.detector = detector;
            this._taxRate = taxRate;

            this.FeeInLineValues = new string[] { };
            var feeInLineValues = root?.FindChild<SectionInvoiceAcceptValue>();
            if (feeInLineValues != null && !string.IsNullOrWhiteSpace(feeInLineValues.Text))
            {
                this.FeeInLineValues = feeInLineValues.Text.Split(';').Where(p => string.IsNullOrWhiteSpace(p) == false).Select(p => p.ToLower().Trim()).ToArray();
            }

            this.PageBreakValues = new string[] { };
            InvoiceSection? sectionPageBreakValues = root?.FindChild<SectionPageBreakValue>();
            if (sectionPageBreakValues != null && !string.IsNullOrWhiteSpace(sectionPageBreakValues.Text))
            {
                this.PageBreakValues = sectionPageBreakValues.Text.Split(';').Where(p => string.IsNullOrWhiteSpace(p) == false).Select(p => p.ToLower().Trim()).ToArray();
            }

            this.UnitConversionForUnitCodes = new string[] { };
            InvoiceSection? unitConversionSection = root?.FindChild<SectionInvoiceDetailsUnit>();
            if (unitConversionSection != null)
            {
                this.UnitConversionForUnitCodes = unitConversionSection.DefaultUnitConversionUnitCodeList.Split(';').Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray();
                this.UnitConversionForUnitCodes = Regex.Split(unitConversionSection.DefaultUnitConversionUnitCodeList, "[;,]").Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray();
                if (this.UnitConversionForUnitCodes.Any())
                {
                    this.exclusiveConverts = UnitConversionForUnitCodes.Where(x => !x.Contains('!')).ToArray();
                    this.blackListConverts = UnitConversionForUnitCodes.Where(x => x.Contains('!')).Select(x => x.TrimStart('!')).ToArray();
                }
            }

            this.InvoiceTemplate = invoiceTemplate;

            if (this.InvoiceTemplate != null)
                this.MathRounder = new MathRounder((int)this.InvoiceTemplate.DecimalPoint, this.InvoiceTemplate.FindSectionInvoiceDetails());
            else
                this.MathRounder = new MathRounder(ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT);

            if (documentStream != null)
            {
                this.DocumentStream = documentStream;
                _extractorBuilder = new ExtractorBuilder(documentStream);

                if (this.InvoiceTemplate != null)
                {
                    bool isOCRTemplate = this.InvoiceTemplate.IsOCRTemplate();
                    _extractorBuilder.GetTextExtractor(true, isOCRTemplate);
                }
            }

            this.ExtractedRegions = new List<RectangleF>();
        }

        protected IPdfTextReader GetTextExtractor(int? useOcr = null, float? ocrResolution = 0, bool isOCRTemplate = false)
        {
            if (_extractorBuilder == null)
            {
                return this.textExtractor;
            }
            else if (useOcr != null)
            {
                return _extractorBuilder.GetTextExtractor(useOcr, ocrResolution, isOCRTemplate); 
            }
            else
            {
                return this.textExtractor;
            }
        }

        //public override void LoadDocumentFromStream(System.IO.Stream document)
        //{
        //    IPdfTextReader ext = new IPdfTextReader(ExtractorProductKey.RegName, ExtractorProductKey.RegKey);

        //    //
        //    document.Position = 0;
        //    ext.LoadDocumentFromStream(document);

        //    textExtractor = ext;
        //}


        public override IList<InvoiceDetail> ExtractDetails(int pageIndex)
        {
            this.ExtractedRegions = new List<RectangleF>();

            //check if the template is valid
            if (section == null || section.Region == null || section.Region.IsEmpty)
                return null;

            //if the description section is empty, it is most likely that this template is invalid
            var sectionDescription = section.FindChildByType(typeof(SectionInvoiceDetailsDescription));
            if (sectionDescription == null || sectionDescription.Region == null || sectionDescription.Region.IsEmpty) return null;

            if (textExtractor == null)
                return null;
            //set back if changed
            //            //RectangleF r = DetectHeadingHeight(pageIndex, rect);
            //float hHeading = r.Height;
            float hHeading = 0;
            if (hHeading >= 0)
            {
                //the code below is for debugging
                //totaldetection = 0;
                //totalround = 0;
                //totalextraction = 0;
                DateTime t = DateTime.Now;
                //debugging

                IList<InvoiceDetail> result = null;
                RectangleF extractedRegion = new RectangleF();

                //try to detect the details section
                if (detector != null)
                {
                    InvoiceSection sect = this.root;
                    if (sect == null) sect = this.section;

                    bool isOCRTemplate = this.InvoiceTemplate != null ? this.InvoiceTemplate.IsOCRTemplate() : false;
                    bool enableAutoDetectDetailsTable = this.InvoiceTemplate != null ? (bool)this.InvoiceTemplate.EnableAutoDetectDetailsTable : ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_AUTO_DETECT_DETAILS_TABLE;

                    // Do not auto-detect details table if the template is OCR
                    if (!isOCRTemplate && enableAutoDetectDetailsTable)
                    {
                        if (detector.FindInvoiceDetailsTable(pageIndex, sect))
                        {
                            RectangleF rect = detector.FoundRectangle;
                            if (rect.Height < MINIMUM_ROW_HEIGHT)
                            {
                                rect.Height = textExtractor.GetPageHeight(pageIndex) - rect.Y;
                            }
                            //string text = detector.FoundText;

                            extractedRegion = rect;
                            result = ExtractRows(pageIndex, hHeading, rect);
                        }
                        else if (detector.FindInvoiceDetailsTable(pageIndex))
                        {
                            RectangleF rect = detector.FoundRectangle;

                            //this area is found by the table detector, it might not cover all area of details,
                            //therefore it needs to be adjusted

                            float top = section.Region.RectangleF.Top;
                            if (top > rect.Top) top = rect.Top;

                            float bottom = 0;
                            if (this.root != null)
                            {
                                bottom = detector.FindInvoiceDetailsTableBottom(pageIndex, this.root);
                            }
                            if (bottom < rect.Bottom) bottom = rect.Bottom;
                            if (bottom < section.Region.RectangleF.Bottom) bottom = section.Region.RectangleF.Bottom;

                            rect = new RectangleF(rect.Left, top, rect.Width, bottom - top);

                            extractedRegion = rect;
                            result = ExtractRows(pageIndex, hHeading, rect);
                        }
                    }
                }

                if (result == null || result.Count == 0)
                {
                    RectangleF rect = section.Region.RectangleF;
                    extractedRegion = rect;
                    result = ExtractRows(pageIndex, hHeading, rect, this.section);
                }

                this.ExtractedRegions.Add(extractedRegion);

                return result;
            }
            else
                return null;
        }


        //private int totaldetection = 0;
        //private int totalround = 0;
        //private int totalextraction = 0;

        /// <summary>
        /// find the height of next row
        /// </summary>
        /// <param name="pageIndex">the index of the page</param>
        /// <param name="rect">the rectangle of the area to look for</param>
        /// <param name="offsetY">the offset of height from the top of the area</param>
        /// <returns></returns>
        protected virtual RectangleF DetectRowHeight(int pageIndex, RectangleF rect, float offsetY)
        {
            return DetectRowHeight(pageIndex, rect, offsetY, null);
        }
        protected virtual RectangleF DetectRowHeight(int pageIndex, RectangleF rect, float offsetY, InvoiceSection? detailSection)
        {
            if (detector == null) return DetectRowHeightByNewLine(pageIndex, rect, offsetY, detailSection);

            var keySection = this.section.FindChildByType(typeof(SectionInvoiceDetailsItemNumber));
            var result0 = DetectRowHeightBySection(pageIndex, rect, offsetY, keySection, detailSection);

            keySection = this.section.FindChildByType(typeof(SectionInvoiceDetailsDescription));
            var result1 = DetectRowHeightBySection(pageIndex, rect, offsetY, keySection, detailSection);

            if (!result0.IsEmpty && !result1.IsEmpty)
            {
                //if item number and description are in different line,
                //return the line on top
                if (Math.Abs(result0.Y - result1.Y) > MINIMUM_ROW_HEIGHT)
                {
                    if (result0.Y < result1.Y)
                        return result0;
                    else
                        return result1;
                }
                else
                {
                    if (result0.Height > result1.Height)
                        return result0;
                    else
                        return result1;
                }
            }
            else if (!result0.IsEmpty)
                return result0;
            else if (!result1.IsEmpty)
                return result1;
            else
                return DetectRowHeightByNewLine(pageIndex, rect, offsetY, detailSection);

        }

        private string[] InvalidDescription = { "gst", "balance due" };
        protected virtual InvoiceDetail ExtractDetailFromSection(SectionInvoiceDetails section)
        {
            if (section.IsValid() == false) return null;

            InvoiceDetail detail = new InvoiceDetail();

            var itemNumberSection = section.FindChildByType(typeof(SectionInvoiceDetailsItemNumber));
            if (itemNumberSection != null && itemNumberSection.Region.IsEmpty == false)
                detail.ItemNumber = itemNumberSection.Text;

            detail.Description = section.FindChildByType(typeof(SectionInvoiceDetailsDescription)).Text;

            //revalidate description
            if (InvalidDescription.Any(x => detail.Description.ToLower().Contains(x))) return null;


            // if both of the item code and description are empty, then consider this line as invalid. It happens sometimes
            if (string.IsNullOrEmpty(detail.ItemNumber) && string.IsNullOrEmpty(detail.Description)) return null;

            //if the description contain 'discount' keyword will be treated as a new line with minus amount for deduction. 
            var descriptionText = detail.Description + " " + detail.ItemNumber;
            descriptionText = descriptionText.ToLower();
            if (descriptionText.Contains("discount") || descriptionText.Contains("delivery"))
            {
                var sectionSubTotal = section.FindChildByType(typeof(SectionInvoiceDetailsSubTotal)) as SectionInvoiceDetailsSubTotal;

                if (sectionSubTotal != null)
                {
                    if (sectionSubTotal.CheckValue() == false) return null;

                    detail.SubTotal = sectionSubTotal.GetValue();

                    detail.TaxExclusiveTotal = detail.SubTotal;
                    detail.TaxInclusiveTotal = detail.SubTotal;

                    detail.TaxExclusiveUnitPrice = detail.SubTotal;
                    detail.TaxInclusiveUnitPrice = detail.TaxExclusiveUnitPrice;

                    detail.Quantity = 1;
                }
            }
            else
            {
                // normal process
                bool hasPriceSection = false;
                var sectionPrice = section.FindChildByType(typeof(SectionInvoiceDetailsUnitPrice)) as SectionInvoiceDetailsUnitPrice;
                if (sectionPrice != null && sectionPrice.Region != null && !sectionPrice.Region.IsEmpty)
                {
                    hasPriceSection = true;

                    if (sectionPrice.CheckValue())
                        detail.TaxExclusiveUnitPrice = sectionPrice.GetValue(); // TextHelper.GetCurrencyFromString(sectionPrice.Text);
                }

                var sectionPriceTaxInclusive = section.FindChildByType(typeof(SectionInvoiceDetailsTaxInclusiveUnitPrice)) as SectionInvoiceDetailsTaxInclusiveUnitPrice;
                if (sectionPriceTaxInclusive != null && sectionPriceTaxInclusive.Region != null && !sectionPriceTaxInclusive.Region.IsEmpty)
                {
                    hasPriceSection = true;

                    if (sectionPriceTaxInclusive.CheckValue())
                        detail.TaxInclusiveUnitPrice = sectionPriceTaxInclusive.GetValue();
                }

                if (descriptionText.Contains("freight"))
                {
                    //always assume the price is tax exclusive for freight
                    if (detail.TaxInclusiveUnitPrice > detail.TaxExclusiveUnitPrice) detail.TaxExclusiveUnitPrice = detail.TaxInclusiveUnitPrice;
                    detail.TaxInclusiveUnitPrice = 0;
                }

                var temporaryPrice = detail.TaxExclusiveUnitPrice != 0 ? detail.TaxExclusiveUnitPrice : detail.TaxInclusiveUnitPrice;

                //if we cannot read unit price then this line look like an invalid line
                if (hasPriceSection && temporaryPrice == 0) return null;


                var weightSection = section.FindChildByType(typeof(SectionInvoiceDetailsWeight)) as SectionInvoiceDetailsWeight;

                var sectionQuantity = section.FindChildByType(typeof(SectionInvoiceDetailsQuantity)) as SectionInvoiceDetailsQuantity;
                if (sectionQuantity != null && sectionQuantity.Region != null && !sectionQuantity.Region.IsEmpty)
                {
                    detail.Quantity = sectionQuantity.GetValue(); // TextHelper.GetNumberFromString(sectionQuantity.Text);
                    if (detail.Quantity == 0)
                    {
                        double weight = 0;
                        //try to get quantity from weight
                        if (weightSection != null && weightSection.Region != null && weightSection.Region.IsEmpty == false)
                        {
                            weight = weightSection.GetValue();
                        }

                        if (weight == 0)
                        {
                            //is it freigt charge?
                            if (descriptionText.Contains("freight"))
                                detail.Quantity = 1;
                        }
                        else
                        {
                            detail.Quantity = weight;
                            //set the text of weight section to empty so it will be ignored later
                            weightSection.Text = "";
                        }

                    }
                    //when quantity = 0 and unit price = 0 -> no record.
                    if (detail.Quantity == 0) //if the quantity is 0 
                    {
                        if (string.IsNullOrEmpty(TextHelper.FindCurrencyInText(sectionQuantity.Text))) //the quantity string is empty
                        {
                            if (temporaryPrice == 0) return null;
                        }
                    }
                }
                else
                {
                    detail.Quantity = 1;
                }

                //deal with capacity
                //capacity is the number of units in a package 
                string capacityString = null;
                var sectionUnit = section.FindChildByType(typeof(SectionInvoiceDetailsUnit));
                if (sectionUnit != null)
                {
                    if (sectionUnit.Region != null && !sectionUnit.Region.IsEmpty)
                    {
                        detail.Unit = sectionUnit.Text;

                        //if the unit string contains a number then try to get the capacity from it
                        capacityString = TextHelper.GetNumberStringFromText(detail.Unit, System.Text.RegularExpressions.RegexOptions.RightToLeft);
                    }
                    else if (sectionQuantity != null)//try to get unit from quantity
                    {
                        var r = sectionUnit.FindString(sectionQuantity.Text);
                        if (r.Found) detail.Unit = r.Text;
                    }
                }
                if (!string.IsNullOrEmpty(detail.Unit))
                {
                    detail.Unit = detail.Unit.Trim(new char[] { '.', ':' });
                }



                var sectionSubTotal = section.FindChildByType(typeof(SectionInvoiceDetailsSubTotal)) as SectionInvoiceDetailsSubTotal;
                // A template without a line-total section reads 0 (it threw, and the engine dropped the page).
                detail.SubTotal = sectionSubTotal?.GetValue() ?? 0; // TextHelper.GetCurrencyFromString(sectionSubTotal.Text);

                //---------------TEMPORRAY SOLUTION ---------------
                if (detail.Quantity == 0)
                {
                    if (detail.SubTotal != 0 && temporaryPrice != 0)
                    {
                        // 0 when the discount leaves it open: processing works it out then, and the line goes to review.
                        var discount = section.FindChildByType(typeof(SectionInvoiceDetailsDiscount)) as SectionInvoiceDetailsDiscount;
                        bool hasDiscount = discount != null && discount.IsMapped();
                        detail.Quantity = MissingQuantity.Solve(detail.SubTotal, temporaryPrice, hasDiscount ? discount.GetValue() : 0,
                            hasDiscount ? discount.Text : null, hasDiscount ? discount.Keywords : null) ?? 0;
                        //( => means minus
                        if (detail.Quantity > 0 && sectionSubTotal.Text.Contains("("))
                        {
                            detail.Quantity *= -1;
                        }
                    }

                }

                //if it is a credit note or a return, the subtotal could be negative
                //previously:
                //if (detail.SubTotal < 0) detail.SubTotal = 0;

                //if (detail.Quantity < 0 && detail.SubTotal > 0) detail.SubTotal *= -1;
                //
                if (detail.SubTotal < 0)
                {
                    if (detail.Quantity * temporaryPrice > 0) detail.Quantity = detail.Quantity * -1;
                }

                //check whether the capacity needs to be put under consideration
                if (!string.IsNullOrEmpty(capacityString) && detail.SubTotal != 0)
                {
                    double capacity = 1.0;
                    if (double.TryParse(capacityString, out capacity))
                    {
                        var total = temporaryPrice * detail.Quantity;
                        var differ = (total - detail.SubTotal) / detail.SubTotal;

                        if (Math.Abs(differ) > 0.4) //the amount of difference is big than GST + Wet Tax
                        {
                            var totalWithCapacity = temporaryPrice * detail.Quantity * capacity;
                            var differWithCapacity = (totalWithCapacity - detail.SubTotal) / detail.SubTotal;

                            if (Math.Abs(differWithCapacity / differ) < 0.5) //the difference with the capacity is much smaller than that without the capacity
                            {
                                detail.Quantity = Math.Round(detail.Quantity * capacity, 2, MidpointRounding.AwayFromZero);

                                if (!string.IsNullOrEmpty(detail.Unit) && detail.Unit.Contains(capacityString))
                                {
                                    detail.Unit = detail.Unit.Replace(capacityString, "");
                                }
                            }
                        }
                    }
                }

                //deal with the weight field                
                if (weightSection != null)
                {
                    var weight = weightSection.GetValue(); // TextHelper.GetNumberFromString(weightSection.Text);
                    if (weight != 0) //the weight contains value
                    {
                        // we will find a value that is close to the calculated quantity if we have value in SubTotal and UnitPrice
                        if (detail.Quantity != 0 && Math.Abs(detail.SubTotal) > 0 && Math.Abs(temporaryPrice) >= 0.01)
                        {
                            double calc = detail.SubTotal / temporaryPrice;
                            if (Math.Abs(calc - weight) < Math.Abs(calc - detail.Quantity))  //which one is close to the calcuated result?
                                detail.Quantity = weight;
                        }
                        else
                        {
                            detail.Quantity = weight;
                        }
                    }
                }

                //dealing with discount
                var sectionDiscount = section.FindChildByType(typeof(SectionInvoiceDetailsDiscount)) as SectionInvoiceDetailsDiscount;
                if (sectionDiscount != null && sectionDiscount.IsMapped())
                {
                    // we might need to consider the case in which discount is specified by value
                    //var discText = sectionDiscount.Text.Trim();
                    //var discKeyword = sectionDiscount.Keywords;

                    detail.DiscountPercentage = sectionDiscount.GetValue(); // TextHelper.GetNumberFromString(sectionDiscount.Text);
                }

                var sectionTaxAmount = section.FindChildByType(typeof(SectionInvoiceDetailsTaxAmount)) as SectionInvoiceDetailsTaxAmount;
                if (sectionTaxAmount != null)
                {
                    var taxText = sectionTaxAmount.Text.Trim();
                    var taxKeyword = sectionTaxAmount.Keywords;

                    //tax is specified with percentage
                    if (taxKeyword.Contains("%") || taxKeyword.ToLower().Contains("percent") || taxText.Contains("%"))
                    {
                        double taxPerentage = 0;
                        if (taxIndicators.Contains(taxText))
                            if (taxText.Equals("GW"))
                                taxPerentage = 41.9;
                            else
                                taxPerentage = 10;
                        else
                            taxPerentage = sectionTaxAmount.GetValueFromText(taxText);

                        if (taxPerentage > 0 && taxPerentage <= 42 && detail.SubTotal != 0) // 42 is a reasonable rate as 29% Wet * 10% GST (41.6)
                        {
                            detail.CalculateGSTAmountByTaxPercentage(taxPerentage);
                        }
                        else
                        {
                            detail.TaxBasisAmount = 0;
                        }
                    }
                    else // the tax might be given as an amount
                    {
                        if (taxIndicators.Contains(taxText))
                        {
                            if (taxText.Equals("GW"))
                                detail.CalculateGSTAmountByTaxPercentage(41.9);
                            else
                                detail.CalculateGSTAmountByTaxPercentage(10);
                        }
                        else
                        {
                            var taxAmount = sectionTaxAmount.GetValueFromText(taxText);
                            if (taxAmount > 0)
                                detail.CalculateGSTAmountByTaxAmount(taxAmount);
                            else
                                detail.TaxBasisAmount = taxAmount;
                        }
                    }
                }
                else
                {
                    detail.TaxBasisAmount = 0;
                }

                // always assume the amount of freight is tax exclusive
                if (descriptionText.Contains("freight") && detail.TaxBasisAmount == 0 && detail.SubTotal > 0)
                {
                    detail.TaxBasisAmount = detail.SubTotal * 0.1;
                    detail.SubTotal += detail.TaxBasisAmount;
                }

                //check discount again
                if (detail.DiscountPercentage == 0)
                {
                    if (detail.SubTotal > 0 && detail.TaxExclusiveUnitPrice > 0 && detail.Quantity > 0 && detail.TaxBasisAmount >= 0)
                    {
                        var calcAmount = detail.TaxExclusiveUnitPrice * detail.Quantity;
                        var subTotalExcl = detail.SubTotal;
                        if (calcAmount < subTotalExcl) // it looks like a tax exclusive price
                            subTotalExcl = subTotalExcl - detail.TaxBasisAmount;

                        if (subTotalExcl > 0)
                        {
                            var diff = (calcAmount - subTotalExcl) / calcAmount;
                            if (diff > 0.01 && diff <= 1.0) // it looks like a discount
                            {
                                detail.DiscountPercentage = Math.Round(diff * 100, 0, MidpointRounding.AwayFromZero);
                            }
                        }
                    }
                }
                if (detail.DiscountPercentage < 0) detail.DiscountPercentage = 0;
                else if (detail.DiscountPercentage > 100) detail.DiscountPercentage = 100;

                //check if the subtotal matches the result of unit price times quantity
                if (detail.TaxBasisAmount == 0)
                {
                    if (detail.SubTotal != 0 && detail.TaxExclusiveUnitPrice != 0 && detail.Quantity != 0)
                    {
                        var calcAmount = detail.Quantity * detail.TaxExclusiveUnitPrice;
                        // take discount into consideration
                        if (detail.DiscountPercentage > 0 && detail.DiscountPercentage < 100)
                        {
                            calcAmount = calcAmount * (100 - detail.DiscountPercentage) / 100;
                        }
                        var diff = (detail.SubTotal - calcAmount) / calcAmount;
                        if (diff > 0.099 && diff < 0.4) //the difference is more than 10%, it looks like a GST
                        {
                            detail.TaxBasisAmount = detail.SubTotal - calcAmount;
                        }
                    }
                }


                detail.TaxInclusiveTotal = detail.SubTotal;
                detail.TaxExclusiveTotal = Math.Round(detail.SubTotal - detail.TaxBasisAmount, 2, MidpointRounding.AwayFromZero);


                //deal with the un-assigned prices
                if (detail.Quantity != 0)
                {
                    if (detail.TaxExclusiveTotal != 0)
                    {
                        var priceExcl = detail.TaxExclusiveTotal / detail.Quantity;

                        //if there is discount, calculate the price before discount
                        if (detail.DiscountPercentage > 0 && detail.DiscountPercentage < 100)
                        {
                            priceExcl = (priceExcl * 100) / (100 - detail.DiscountPercentage);
                        }

                        priceExcl = Math.Round(priceExcl, 3, MidpointRounding.AwayFromZero);

                        if (detail.TaxExclusiveUnitPrice == 0) //the price is not found
                        {
                            detail.TaxExclusiveUnitPrice = priceExcl;
                        }
                        else //consider the WET
                        {
                            var differ = Math.Abs(detail.TaxExclusiveUnitPrice - priceExcl);
                            var differPercent = differ / detail.TaxExclusiveUnitPrice;
                            if (differPercent > 0.1 && differPercent < 0.3) //it looks like there is a wet tax (the rate is 29%)
                                detail.TaxExclusiveUnitPrice = priceExcl;
                        }
                    }

                    if (detail.TaxInclusiveTotal != 0 && detail.TaxInclusiveUnitPrice == 0)
                    {
                        var priceIncl = detail.TaxInclusiveTotal / detail.Quantity;
                        if (detail.DiscountPercentage > 0 && detail.DiscountPercentage < 100)
                        {
                            priceIncl = (priceIncl * 100) / (100 - detail.DiscountPercentage);
                        }

                        detail.TaxInclusiveUnitPrice = Math.Round(priceIncl, 3, MidpointRounding.AwayFromZero);
                    }
                }

                if (detail.SubTotal == 0)
                {
                    if (detail.TaxExclusiveUnitPrice != 0 && detail.Quantity != 0)
                    {
                        detail.SubTotal = detail.TaxExclusiveUnitPrice * detail.Quantity + detail.TaxBasisAmount;
                        if (detail.DiscountPercentage > 0)
                            detail.SubTotal = detail.SubTotal * (100 - detail.DiscountPercentage) / 100;

                        detail.SubTotal = Math.Round(detail.SubTotal, 2, MidpointRounding.AwayFromZero);
                    }
                }


                //if price, quantity and subtotal are 0, then consider this item is invalid
                if (Math.Abs(detail.TaxExclusiveUnitPrice) + Math.Abs(detail.TaxInclusiveUnitPrice) + Math.Abs(detail.SubTotal) < 0.001) return null;

                if (detail.DiscountPercentage == 100)
                {
                    detail.SubTotal = 0;
                }

                //the item number has a length limit
                int maxLength = 48;
                if (!string.IsNullOrEmpty(detail.ItemNumber) && detail.ItemNumber.Length > maxLength)
                    detail.ItemNumber = detail.ItemNumber.Substring(0, maxLength);

            }
            RecordTaxCells(section, detail);
            return detail;
        }

        // The tax, WET and discount cells as printed, for the line's flags (see LineCells). Only mapped sections count: an
        // unmapped section means the template has no such column.
        private void RecordTaxCells(SectionInvoiceDetails section, InvoiceDetail detail)
        {
            var tax = section.FindChildByType(typeof(SectionInvoiceDetailsTaxAmount));
            var wet = section.FindChildByType(typeof(SectionInvoiceDetailsWetAmount));
            var discount = section.FindChildByType(typeof(SectionInvoiceDetailsDiscount));
            string? taxText = tax != null && tax.IsMapped() ? (tax.Text ?? string.Empty).Trim() : null;
            string? wetText = wet != null && wet.IsMapped() ? (wet.Text ?? string.Empty).Trim() : null;
            string? discountText = discount != null && discount.IsMapped() ? (discount.Text ?? string.Empty).Trim() : null;
            var total = section.FindChildByType(typeof(SectionInvoiceDetailsSubTotal));
            string? totalText = total != null && total.IsMapped() ? (total.Text ?? string.Empty).Trim() : null;
            if (taxText != null || wetText != null || discountText != null || totalText != null)
                LineCells[detail.UID] = new LineTaxCells(taxText, wetText, wet?.Keywords, Discount: discountText, DiscountKeyword: discount?.Keywords, LineTotal: totalText);
        }

        protected virtual bool ExtractFeeInLineItem(InvoiceDetail detail, SectionInvoiceDetails sectionInvoiceDetails, bool isTaxExclusiveItem = true)
        {
            bool foundFeeItem = false;

            // checking whether the line item is special fee or not
            if (this.FeeInLineValues.Length > 0)
            {
                string code = detail.ItemNumber ?? string.Empty;
                string desc = detail.Description ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(code) || !string.IsNullOrWhiteSpace(desc))
                {
                    foreach (var feeKeyword in this.FeeInLineValues)
                    {
                        string trimmedFeeText = feeKeyword.Replace(HAVING_TAX, string.Empty).Replace(HAVING_WET, string.Empty).Trim();
                        if (desc.ToLower().Contains(trimmedFeeText) 
                            || code.ToLower().Contains(trimmedFeeText))
                        {
                            double feeTotal = 0;

                            detail.Description = string.IsNullOrWhiteSpace(detail.Description) ? detail.ItemNumber : detail.Description;

                            var subTotalSection = sectionInvoiceDetails.FindChild<SectionInvoiceDetailsSubTotal>();
                            if (subTotalSection != null && subTotalSection.IsMapped())
                            {
                                double subtotal = this.GetSubtotal(sectionInvoiceDetails.FindChild<SectionInvoiceDetailsSubTotal>(), true);
                                if (subtotal != 0)
                                {
                                    feeTotal = subtotal;
                                }
                                else
                                {
                                    var unitPriceSection = sectionInvoiceDetails.FindChild<SectionInvoiceDetailsUnitPrice>();
                                    double unitPrice = this.GetUnitPrice(sectionInvoiceDetails.FindChild<SectionInvoiceDetailsUnitPrice>(), true);
                                    if (unitPrice != 0)
                                    {
                                        feeTotal = unitPrice;
                                    }
                                }
                            }

                            if (feeTotal != 0)
                            {
                                bool hasWet = false;
                                bool hasTax = false;
                                detail.Quantity = 1;
                                detail.TaxExclusiveTotal = feeTotal;
                                detail.TaxExclusiveUnitPrice = feeTotal;

                                if (feeKeyword.Contains(HAVING_TAX))
                                {
                                    var taxSection = sectionInvoiceDetails.FindChild<SectionInvoiceDetailsTaxAmount>();
                                    var subtotalSection = sectionInvoiceDetails.FindChild<SectionInvoiceDetailsSubTotal>();

                                    if (taxSection != null && taxSection.IsMapped())
                                    {
                                        hasWet = this.itemHasWET(taxSection, subtotalSection, this.GetTaxRate(), this.MathRounder.DecimalPoint);
                                    }

                                    hasTax = true;
                                }
                                else if (feeKeyword.Contains(HAVING_WET))
                                {
                                    hasWet = true;
                                    hasTax = true;
                                }

                                if (isTaxExclusiveItem)
                                {
                                    detail.TaxExclusiveUnitPrice = hasWet ? this.MathRounder.Round(feeTotal * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY) : feeTotal;
                                    detail.TaxExclusiveTotal = detail.TaxExclusiveUnitPrice;
                                    detail.TaxInclusiveUnitPrice = hasTax ? this.MathRounder.Round(detail.TaxExclusiveUnitPrice * this.GetTaxMultiply()) : detail.TaxExclusiveUnitPrice;
                                    detail.TaxInclusiveTotal = detail.TaxInclusiveUnitPrice;
                                }
                                else
                                {
                                    detail.TaxInclusiveUnitPrice = hasWet ? this.MathRounder.Round(feeTotal * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY) : feeTotal;
                                    detail.TaxInclusiveTotal = detail.TaxInclusiveUnitPrice;
                                    detail.TaxExclusiveUnitPrice = hasTax ? this.MathRounder.Round(detail.TaxInclusiveUnitPrice / this.GetTaxMultiply()) : detail.TaxInclusiveUnitPrice;
                                    detail.TaxExclusiveTotal = detail.TaxExclusiveUnitPrice;
                                }


                                detail.TaxBasisAmount = this.MathRounder.Round(detail.TaxInclusiveTotal - detail.TaxExclusiveTotal);
                                detail.SubTotal = detail.TaxInclusiveTotal;

                                foundFeeItem = true;
                            }
                        }
                    }
                }
            }

            return foundFeeItem;
        }

        /// <summary>
        /// Which line the row search settles on when its search window holds more than one.
        /// The search window starts at the scan position and reaches <see cref="InvoiceDetailsExtractor.MAXIMUM_ROW_HEIGHT"/>
        /// points up the page, and the reader returns its lines top-down. The scan moves up the page, so the line
        /// nearest the scan position is the last one. Taking the first (the default, kept from the top-left
        /// reader) skips every row that shares a window with the row above it.
        /// </summary>
        protected virtual bool RowSearchTakesLowestLine => false;

        protected RectangleF DetectRowHeightBySection(int pageIndex, RectangleF rect, float offsetY, InvoiceSection section, InvoiceSection? detailSection = null)
        {
            RectangleF result = new RectangleF(0, 0, 0, 0);

            if (section == null || section.Region == null || section.Region.IsEmpty)
                return result;

            if (detector == null) return result;

            //RectangleF result = new RectangleF(rect.X, rect.Y, rect.Width, 0);
            float start = MAXIMUM_ROW_HEIGHT;
            float top = rect.Y + offsetY;
            
            if (detailSection != null)
            {
                textExtractor = this.GetTextExtractor(detailSection.OCRMode, detailSection.OCRResolution);
            }

            var searchArea = new RectangleF(section.Region.X, top, section.Region.Width, start);
            string text = textExtractor.GetTextFromPage(pageIndex, searchArea);
            text = text.Trim();

            if (string.IsNullOrEmpty(text)) return result;

            //remove carriage return
            int pos = text.IndexOf(Environment.NewLine);
            if (RowSearchTakesLowestLine)
            {
                // The reader returns lines top-down, and the scan moves up the page: the row to settle on is the last line.
                string[] lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                if (lines.Length > 0) text = lines[lines.Length - 1];
            }
            else if (pos > 0) text = text.Substring(0, pos);

            //remove double space
            pos = text.IndexOf("  ");
            if (pos > 0) text = text.Substring(0, pos);

            //if the text used for searching is too short, then return empty result
            if (text.Length < 3) return result;

            var positions = detector.findTextPositions(text, pageIndex);
            if (positions.Count == 0) //not found
            {
                return result;
            }
            else if (positions.Count == 1)
            {
                var p = positions[0];
                // A lone hit is taken wherever it is. With the bottom-left corrections on, one exception: a hit far
                // taller than a row that doesn't start in the search window is a watermark printed across the
                // rows, not a row (a 72-point "Office" stamp, for example).
                if (RowSearchTakesLowestLine && p.Height > 2 * MAXIMUM_ROW_HEIGHT
                    && !(p.Top + MINIMUM_LINE_SPACE >= top && p.Top < top + start))
                    return result;
                result = new RectangleF(rect.X, p.Top, rect.Width, p.Height);
                return result;
            }
            else
            {
                //here we leave a adjustment for the position in Y demension
                float ajust = MINIMUM_LINE_SPACE;
                foreach (var p in positions)
                {
                    //if the position found is in the region we are searching
                    if (p.Top + ajust >= top && p.Top < top + start && p.X >= section.Region.X && p.Width <= section.Region.Width)
                        return new RectangleF(rect.X, p.Top, rect.Width, p.Height);
                }
                return result;
            }
        }

        /// <summary>
        /// try to find a line of text in the specified page and area
        /// </summary>
        /// <param name="pageIndex">the page index</param>
        /// <param name="rect">the area to search</param>
        /// <param name="offsetY">the offset of Y dimension to start search</param>
        /// <returns></returns>
        protected RectangleF DetectRowHeightByNewLine(int pageIndex, RectangleF rect, float offsetY, InvoiceSection? detailSection = null)
        {
            //the code beblow is for debugging
            //DateTime t = DateTime.Now;
            //Debug.Print("start detecting row height...");
            //int round = 0;
            //int extraction = 0;

            //totaldetection++;
            //debugging

            RectangleF result = new RectangleF(rect.X, rect.Y + offsetY, rect.Width, 0);

            float start = MINIMUM_ROW_HEIGHT;
            float step = 10;

            //float deadLine = section.Region.Height;
            float deadLine = rect.Height;

            //while (start < section.Region.Height)
            while (start < rect.Height)
            {
                //Debug.Print(string.Format("  Round {0}, start: {1}, step: {2}" ,round++, start, step));

                if (start + step >= deadLine)
                {
                    step = step / 2;
                    continue;
                }

                //Debug.Print("  Extracting #" + extraction++);

                start += step;

                if (detailSection != null)
                {
                    textExtractor = this.GetTextExtractor(detailSection.OCRMode, detailSection.OCRResolution);
                }


                var searchArea = new RectangleF(result.X, result.Y, result.Width, start);
                string text = textExtractor.GetTextFromPage(pageIndex, searchArea);
                text = text.Trim();

                // do it until it gets a new line
                if (text.IndexOf(Environment.NewLine) >= 0)
                {
                    if (start <= MINIMUM_ROW_HEIGHT)
                    {
                        result.Height = start;
                        break;
                    }

                    if (deadLine > start)
                        deadLine = start;

                    start -= step;
                    step = step / 2;
                }
                else
                {
                    if (start > MAXIMUM_ROW_HEIGHT)
                    {
                        result.Height = start;
                        break;
                    }
                }

                if (step < MINIMUM_LINE_SPACE)
                {
                    result.Height = start;
                    break;
                }
            }

            //code beblow is for debugging
            //totalround += round;
            //totalextraction += extraction;

            //TimeSpan span = DateTime.Now - t;
            //Debug.Print(string.Format("End of detecting row height. Duration: {0}, result: {1}", span.ToString(), result.Height));
            //Debug.Print("Total round: {0}; Total Extracting Operation: {1}", round, extraction);
            //debugging

            return result;
        }

        protected float GetRowHeightForOCRDetection(int pageIndex, InvoiceSection detailSection)
        {
            float rowHeight = MINIMUM_ROW_HEIGHT;
            int unitPrecision = 3;

            if (this.InvoiceTemplate != null)
            {
                unitPrecision = this.InvoiceTemplate.UnitPrecision ?? 3;
            }

            if (detailSection != null)
            {
                // Legacy XML OCR font-size detection is omitted in the standalone text-PDF demo.
            }

            return rowHeight;
        }

        protected RectangleF DetectRowHeightByFontSize(int pageIndex, RectangleF rect, float offsetY, float lastValidOffset, InvoiceSection detailSection, float defaultRowHeight)
        {
            return new RectangleF(rect.X, rect.Y + offsetY, rect.Width, 0);
        }

        protected string FixOCRDistortedNumbers(string text, InvoiceSection section)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                if (section.EnableFixDistortedNumbers != null && section.EnableFixDistortedNumbers == true)
                {
                    foreach (var distortedNumber in ApplicationConstant.OCR_DISTORTED_NUMBERS)
                    {
                        text = text.ReplaceIgnoreCase(distortedNumber.Key, distortedNumber.Value, false);
                    }
                }

                return text.Trim();
            }
            else
            {
                return string.Empty;
            }
        }

        public void FixDistortedNegativeSymbol(InvoiceSection section)
        {
            if (section.DataFormat == SectionDataFormat.Number || section.DataFormat == SectionDataFormat.Currency)
            {
                section.Text = TextHelper.FixDistortedNegativeSymbol(section.Text);
            }
        }

        /// <summary>
        /// Where the row scan starts, as an offset from the bottom edge of the details rectangle. The default is the
        /// bottom of the page, so an invoice with more rows than the one the template was mapped on is still read.
        /// </summary>
        protected virtual float ScanStartOffset(RectangleF rectSectionInvoiceDetails) => -rectSectionInvoiceDetails.Y;

        protected virtual IList<InvoiceDetail> ExtractRows(int pageIndex, float hHeading, RectangleF rect)
        {
            return ExtractRows(pageIndex, hHeading, rect, null);
        }
        protected virtual IList<InvoiceDetail> ExtractRows(int pageIndex, float hHeading, RectangleF rectSectionInvoiceDetails, InvoiceSection? detailSection)
        {
            IList<InvoiceDetail> result = new List<InvoiceDetail>();
            List<RectangleF> detectedTopsAndHeights = new List<RectangleF>();

            float offset = hHeading;
            int failedCount = 0;
            int duplicateOffsetCounter = 0;

            InvoiceDetail lastLine = null;
            float lastTop = offset - MINIMUM_ROW_HEIGHT;
            float lastBottom = offset;
            float lastNewOffset = 0;

            // Choosing Row-Detection Mode here
            bool enableRowDetectionByFontSize = this.InvoiceTemplate != null ? (bool)this.InvoiceTemplate.EnableRowDetectionByFontSize : false;
            bool enableRowDetectionByNewLine = !enableRowDetectionByFontSize;
            bool enablePreviousRowDuplicationChecking = this.InvoiceTemplate != null ? (bool)this.InvoiceTemplate.EnablePreviousRowDuplicationChecking : ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PREVIOUS_ROW_DUPLICATION_CHECKING;
            int emptyAreaLimit = this.InvoiceTemplate != null ? (int)this.InvoiceTemplate.EmptyAreaLimit : ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_EMPTY_AREA_LIMIT;
            float rowHeightOffset = this.InvoiceTemplate != null ? (float)this.InvoiceTemplate.RowHeightOffset : ApplicationConstant.DEFAULT_TEMPLATE.ROW_DETECTION_ROW_HEIGHT_OFFSET;
            float defaultOcrRowHeight = 0;
            bool isOCRTemplate = this.InvoiceTemplate != null ? this.InvoiceTemplate.IsOCRTemplate() : false;

            if (enableRowDetectionByFontSize)
            {
                defaultOcrRowHeight = this.GetRowHeightForOCRDetection(pageIndex, detailSection);
            }
            else
            {
                defaultOcrRowHeight = MINIMUM_ROW_HEIGHT;
            }

            // Allow scanning below the mapped rect boundary for larger invoices.
            // PDFOxide scans bottom-to-top (Y increases upward). offset=0 places us at
            // rect.Y (the mapped rect's bottom edge). Extra rows on larger invoices live
            // BELOW rect.Y (lower Y on page), so they sit at negative offsets.
            // Starting from -rect.Y puts us at page Y=0 (page bottom), covering all rows.
            // emptyAreaLimit and RowExtractionFailedCountLimit (both guarded with
            // result.Count > 0) handle stopping once the table ends.
            offset = ScanStartOffset(rectSectionInvoiceDetails);
            float lastValidOffset = offset;
            int lookPastBelowFailedCount = 0;
            float lookPastBelowAccumulatedHeight = 0f;

            while (offset < rectSectionInvoiceDetails.Height)
            {
                this.detector.CancelExtractionIfRequested();

                RectangleF detectedRow = new RectangleF();
                float top = 0;
                float height = 0;
                float bottom = 0;

                // Option#1
                if (enableRowDetectionByFontSize)
                {
                    detectedRow = DetectRowHeightByFontSize(pageIndex, rectSectionInvoiceDetails, offset, lastValidOffset, detailSection, defaultOcrRowHeight);

                    // Double-check whether row-detection by font size is working or not
                    if (detectedRow.Height > 0)
                    {
                        enableRowDetectionByNewLine = false;
                        top = detectedRow.Top + rowHeightOffset; // Adjusting row height offset here
                        height = detectedRow.Height;
                        bottom = detectedRow.Bottom;
                        offset = detectedRow.Bottom - rectSectionInvoiceDetails.Y;
                    }
                    else
                        enableRowDetectionByNewLine = true;
                }

                // Option#2 : Can be performed if Option#1 cannot find the row height
                if (enableRowDetectionByNewLine)
                {
                    detectedRow = DetectRowHeight(pageIndex, rectSectionInvoiceDetails, offset, detailSection);

                    //increase the top a little bit to avoid reading the previous line
                    top = detectedRow.Top + rowHeightOffset;
                    height = detectedRow.Height;

                    if (height < MINIMUM_LINE_SPACE)
                    {
                        height = MINIMUM_LINE_SPACE;
                    }
                    else if (height > MINIMUM_ROW_HEIGHT)
                    {
                        float middle = top + height / 2;
                        top = middle - MINIMUM_ROW_HEIGHT / 2;
                        height = MINIMUM_ROW_HEIGHT;
                    }
                    else if (height > MINIMUM_LINE_SPACE * 2)
                    {
                        top += MINIMUM_LINE_SPACE;
                        height -= MINIMUM_LINE_SPACE * 1.1f;
                    }
                }

                // Checking empty area limitation. Cannot find a valid line in a large area.
                // Guard with result.Count > 0: before any row is found we may be traversing the
                // empty space between the table footer (scan origin) and the first data row.
                if (result.Count > 0 && offset - lastValidOffset > emptyAreaLimit)
                    break;

                //read text for each section in details
                foreach (var s in section.Children)
                {
                    this.detector.CancelExtractionIfRequested();

                    if (s.Region == null || s.Region.IsEmpty) continue;

                    RectangleF rr = s.Region.RectangleF;
                    float sectionTop = top;
                    float sectionHeight = height;
                    string extractedText = string.Empty;

                    textExtractor = this.GetTextExtractor(s.OCRMode, s.OCRResolution, isOCRTemplate);

                    if (s.EnablePreserveTextFormat ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_PRESERVE_TEXT_FORMAT)
                    {
                    }

                    
                    // [1342] "Read Text From" config can combine text from multiple lines
                    if (s.EnableReadTextFrom ?? false)
                    {
                        extractedText = ExtractMultiLineText(textExtractor, pageIndex, rr, s, sectionTop, sectionHeight, detectedTopsAndHeights, offset, detectedRow, detailSection, rectSectionInvoiceDetails, lastValidOffset, rowHeightOffset);
                    }
                    else
                    {
                        extractedText = textExtractor.GetTextFromPage(pageIndex, new RectangleF(rr.X, sectionTop, rr.Width, sectionHeight));
                    }

                    //extractedText = this.FixOCRDistortedNumbers(extractedText, s);
                    extractedText = extractedText.FixOcrDistortedNumbers(this.InvoiceTemplate, s);
                    extractedText = extractedText.EnsureOcrDecimalNumber(this.InvoiceTemplate, s);

                    s.Text = extractedText.Trim();
                    FixDistortedNegativeSymbol(s);


                    this.ExtractedRegions.Add(new RectangleF(rr.X, sectionTop, rr.Width, sectionHeight));
                }

                // [1049] "Read Text From" config - keeping "top" (y) and "height" of the current line
                detectedTopsAndHeights.Add(new RectangleF(0, top, 0, height));

                if (this.IsPageBreakItem(section.Children))
                {
                    break;
                }

                var detail = ExtractDetailFromSection(section);
                this.ConvertQuantityByUnit(detail, section);

                if (detail != null)
                {
                    var sectionBrandname = section.FindChildByType(typeof(SectionInvoiceDetailsBrand)) as SectionInvoiceDetailsBrand;
                    detail.BrandName = sectionBrandname?.GetValue();
                    if (detail.IsValid)
                    {
                        bool isDuplicate;

                        if (lastLine == null)
                        {
                            isDuplicate = false;
                        }
                        else
                        {
                            if (enablePreviousRowDuplicationChecking)
                            {
                                if (enableRowDetectionByNewLine)
                                {
                                    //if the amount of increase is less then the mininum row height, it might be the same line
                                    if (top - lastTop >= MINIMUM_ROW_HEIGHT)
                                    {
                                        if (detail.Equals(lastLine))
                                        {
                                            isDuplicate = true;
                                            if (!string.Equals(detail.Description, lastLine.Description)) // Appending descriptions
                                                lastLine.Description += detail.Description;
                                        }
                                        else
                                            isDuplicate = false;
                                    }
                                    else
                                        isDuplicate = false;
                                }
                                else if (enableRowDetectionByFontSize)
                                {
                                    if (top > lastBottom)
                                        isDuplicate = false;
                                    else
                                        isDuplicate = true;
                                }
                                else
                                    isDuplicate = false;
                            }
                            else
                                isDuplicate = false;
                        }

                        if (!isDuplicate)
                        {
                            result.Add(detail);
                            lastLine = detail;
                        }

                        failedCount = 0;

                        //save current top position
                        lastTop = top;
                        lastBottom = bottom;
                    }
                    else
                    {
                        // Only count after the first row; before that we are still in the
                        // pre-data empty space (PDFOxide bottom-to-top scan) and should not
                        // trigger RowExtractionFailedCountLimit prematurely.
                        if (result.Count > 0) failedCount++;
                    }

                    lastValidOffset = offset;
                }
                else
                {
                    if (result.Count > 0) failedCount++;
                }

                // Checking "RowExtractionFailedCountLimit" to stop a possible infinite row extraction
                if (failedCount > this.detector.RowExtractionFailedCountLimit)
                {
                    throw new OperationCanceledException("Extraction timeout");
                }

                //calculate the offset
                float newOffset = this.GetOffsetToDetectNextRow(offset, detectedRow, rectSectionInvoiceDetails);

                // Checking duplicate offset here. Because a big font-size can cause infinite loop when detecting row height by font-size
                if (enableRowDetectionByFontSize)
                {
                    if (lastNewOffset != 0)
                    {
                        if (lastNewOffset == newOffset)
                        {
                            duplicateOffsetCounter++;
                        }
                        else if (lastNewOffset > newOffset)
                        {
                            newOffset = lastNewOffset + MINIMUM_LINE_SPACE;
                            duplicateOffsetCounter = 0;
                        }
                        else
                        {
                            duplicateOffsetCounter = 0;
                        }
                    }
                    else
                    {
                        duplicateOffsetCounter = 0;
                    }

                    if (duplicateOffsetCounter > DUPLICATE_OFFSET_LIMIT)
                    {
                        newOffset += MINIMUM_LINE_SPACE;
                        duplicateOffsetCounter = 0;
                    }

                    lastNewOffset = newOffset;
                }

                // When below the mapped rect boundary and no valid rows found yet, apply
                // early stop conditions so we don't scan the whole page unnecessarily.
                // Jump to rect start when 3 consecutive invalid rows are seen OR when the
                // total height traversed (row heights + spacing) exceeds emptyAreaLimit.
                if (offset < 0 && result.Count == 0)
                {
                    bool detailInvalid = detail == null || !detail.IsValid;
                    lookPastBelowFailedCount = detailInvalid ? lookPastBelowFailedCount + 1 : 0;
                    lookPastBelowAccumulatedHeight += newOffset - offset;

                    if (lookPastBelowFailedCount >= 3 || lookPastBelowAccumulatedHeight > emptyAreaLimit)
                    {
                        offset = 0;
                        lastValidOffset = 0;
                        lastNewOffset = 0;
                        lookPastBelowFailedCount = 0;
                        lookPastBelowAccumulatedHeight = 0f;
                        continue;
                    }
                }

                offset = newOffset;
            }

            // PDFOxide scans bottom-to-top (Y increases upward); reverse to restore reading order.
            return result.Reverse().ToList();
        }

        // [1342] "Read Text From" config can combine text from multiple lines
        protected virtual string ExtractMultiLineText(IPdfTextReader textExtractor, int pageIndex, RectangleF sectionRec, InvoiceSection section
            , float sectionTop, float sectionHeight, List<RectangleF> detectedTopsAndHeights
            , float offset, RectangleF detectedRow, InvoiceSection invoiceDetailsSection, RectangleF invoiceDetailsRec
            , float lastValidOffset
            , float rowHeightOffset = 0)
        {
            string extractedText = string.Empty;
            bool enableReadCurrentLine = section.EnableReadTextFromCurrentLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_CURRENT_LINE;
            bool enableReadNextLine = section.EnableReadTextFromNextLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_NEXT_LINE;
            bool enableReadPreviousLine = section.EnableReadTextFromPreviousLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_PREVIOUS_LINE;
            bool enableMergeOptionSingleSpace = section.EnableMergeOptionSingleSpace ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_SINGLE_SPACE;
            bool enableMergeOptionCheckDuplicate = section.EnableMergeOptionCheckDuplicate ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_MERGE_OPTION_CHECK_DUPLICATE;
            int lookupMaxLine = section.ReadTextFromLookupMaxLine ?? ApplicationConstant.DEFAULT_TEMPLATE.READ_TEXT_FROM_LOOKUP_MAX_LINE;
            bool enableReadTextFromLookupStopIfEmpty = section.EnableReadTextFromLookupStopIfEmpty ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_LOOKUP_STOP_IF_EMPTY;

            int previousLineStepCounter = 0;
            int nextLineStepCounter = 0;

            bool nothingEnabled = !(enableReadCurrentLine || enableReadNextLine || enableReadPreviousLine);
            if (nothingEnabled)
            {
                extractedText = textExtractor.GetTextFromPage(pageIndex, new RectangleF(sectionRec.X, sectionTop, sectionRec.Width, sectionHeight));
            }
            else
            {
                string textCurrentLine = string.Empty;
                string textNextLine = string.Empty;
                string textPreviousLine = string.Empty;

                if (enableReadPreviousLine)
                {
                    if (detectedTopsAndHeights != null && detectedTopsAndHeights.Any())
                    {
                        while (previousLineStepCounter < lookupMaxLine)
                        {
                            int lastIndex = detectedTopsAndHeights.Count - 1 - previousLineStepCounter;
                            if (lastIndex < 0) break;

                            RectangleF previousLine = detectedTopsAndHeights[lastIndex];
                            if (previousLine != null && previousLine.Top > 0 && previousLine.Height > 0)
                            {
                                string tempTextPreviousLine = textExtractor.GetTextFromPage(pageIndex, new RectangleF(sectionRec.X, previousLine.Top, sectionRec.Width, previousLine.Height));
                                if (!string.IsNullOrWhiteSpace(tempTextPreviousLine))
                                {
                                    // Ensuring whether the previous line text is a line-item
                                    // If it is, then return an empty string
                                    if (this.IsPreviousLineALineItem(textExtractor, pageIndex, section, previousLine))
                                    {
                                        break;
                                    }
                                    else
                                    {
                                        textPreviousLine = string.IsNullOrWhiteSpace(textPreviousLine) ? tempTextPreviousLine : textPreviousLine + GetMergeText(enableMergeOptionSingleSpace) + tempTextPreviousLine;
                                    }
                                }
                                else
                                {
                                    if (enableReadTextFromLookupStopIfEmpty) break;
                                }

                                previousLineStepCounter++;
                            }
                        }
                    }
                }

                if (enableReadCurrentLine)
                {
textCurrentLine = textExtractor.GetTextFromPage(pageIndex, new RectangleF(sectionRec.X, sectionTop, sectionRec.Width, sectionHeight));

                    // Removing text of the current line that might appear in the previous line
                    if (enableMergeOptionCheckDuplicate && !string.IsNullOrWhiteSpace(textPreviousLine) && !string.IsNullOrWhiteSpace(textCurrentLine))
                    {
                        string[] currentLineParts = textCurrentLine.Split(new string[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
                        string duplicateText = string.Empty;

                        if (currentLineParts.Length > 1)
                        {
                            duplicateText = currentLineParts[0].Trim();
                        }
                        else
                        {
                            duplicateText = textCurrentLine.Trim();
                        }

                        textPreviousLine = Regex.Replace(textPreviousLine.Trim(), Regex.Escape(duplicateText) + "$", string.Empty);
                    }
                }

                if (enableReadNextLine)
                {
                    float nextLineOffset = this.GetOffsetToDetectNextRow(offset, detectedRow, invoiceDetailsRec);

                    bool foundNextLine = false;
                    RectangleF nextLine = new RectangleF();
                    int duplicateCounter = 0;

                    while(nextLineStepCounter < lookupMaxLine)
                    {
                        while (!foundNextLine)
                        {
                            duplicateCounter++;
                            nextLine = DetectRowHeightByFontSize(pageIndex, invoiceDetailsRec, nextLineOffset, lastValidOffset, invoiceDetailsSection, MINIMUM_ROW_HEIGHT);
                            nextLine.Y = nextLine.Y + rowHeightOffset;

                            if (nextLine.Top > (sectionTop + sectionHeight))
                                foundNextLine = true;
                            else if (duplicateCounter > DUPLICATE_OFFSET_LIMIT)
                                foundNextLine = true;

                            nextLineOffset = this.GetOffsetToDetectNextRow(offset, nextLine, invoiceDetailsRec);
                        }

                        if (nextLine.Top > sectionTop)
                        {
                            if (nextLine.Top > 0 && nextLine.Height > 0)
                            {
                                var detectedNextLine = new RectangleF(sectionRec.X, nextLine.Top, sectionRec.Width, nextLine.Height);

                                string tempTextNextLine = textExtractor.GetTextFromPage(pageIndex, detectedNextLine);
                                if (!string.IsNullOrWhiteSpace(tempTextNextLine))
                                {
                                    // Ensuring whether the next line text is the next line-item
                                    // If it is, then return an empty string
                                    if (this.IsNextLineALineItem(textExtractor, pageIndex, section, detectedNextLine))
                                    {
                                        break;
                                    }
                                    else
                                    {
                                        textNextLine = string.IsNullOrWhiteSpace(textNextLine) ? tempTextNextLine : textNextLine + GetMergeText(enableMergeOptionSingleSpace) + tempTextNextLine;
                                    }
                                }
                                else
                                {
                                    if (enableReadTextFromLookupStopIfEmpty) break;
                                }
                            }
                        }

                        // Removing text of the next line that might appear in the current line
                        if (enableMergeOptionCheckDuplicate && !string.IsNullOrWhiteSpace(textCurrentLine) && !string.IsNullOrWhiteSpace(textNextLine))
                        {
                            string[] currentLineParts = textNextLine.Split(new string[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
                            string duplicateText = string.Empty;

                            if (currentLineParts.Length > 1)
                            {
                                duplicateText = currentLineParts[0].Trim();
                            }
                            else
                            {
                                duplicateText = textNextLine.Trim();
                            }

                            textCurrentLine = Regex.Replace(textCurrentLine.Trim(), Regex.Escape(duplicateText) + "$", string.Empty);
                        }

                        nextLineStepCounter++;
                        foundNextLine = false;
                    }
                }

                extractedText = this.MergeMultipleLineText(textPreviousLine, textCurrentLine, textNextLine, this.GetMergeText(enableMergeOptionSingleSpace));
            }

            return extractedText;
        }

        protected float GetOffsetToDetectNextRow(float currentOffset, RectangleF currentDetectedRow, RectangleF rectSectionInvoiceDetails)
        {
            float newOffset = currentDetectedRow.Bottom + MINIMUM_LINE_SPACE - rectSectionInvoiceDetails.Y;
            if (newOffset < currentOffset + MINIMUM_LINE_SPACE)
                newOffset = currentOffset + MINIMUM_LINE_SPACE;

            return newOffset;
        }

        protected bool IsPageBreakItem(List<InvoiceSection> invoiceSections)
        {
            if (this.PageBreakValues.Length > 0)
            {
                if (invoiceSections != null)
                {
                    foreach (var section in invoiceSections)
                    {
                        if (section.GetType() == typeof(SectionInvoiceDetailsDescription)
                            || section.GetType() == typeof(SectionInvoiceDetailsItemNumber)
                        )
                        {
                            if (!string.IsNullOrWhiteSpace(section.Text))
                            {
                                if (this.PageBreakValues.Any(key => section.Text.ContainsIgnoreCase(key)))
                                {
                                    return true;
                                }
                            }
                        }
                    }
                }
            }

            return false;
        }

        protected string MergeMultipleLineText(string textPreviousLine, string textCurrentLine, string textNextLine, string mergeText)
        {
            string extractedText = string.Empty;

            if (string.IsNullOrEmpty(mergeText))
            {
                extractedText = textPreviousLine + textCurrentLine + textNextLine;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(textPreviousLine) && !string.IsNullOrWhiteSpace(textCurrentLine) && !string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textPreviousLine + mergeText + textCurrentLine + mergeText + textNextLine;
                }
                else if (!string.IsNullOrWhiteSpace(textPreviousLine) && !string.IsNullOrWhiteSpace(textCurrentLine) && string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textPreviousLine + mergeText + textCurrentLine;
                }
                else if (!string.IsNullOrWhiteSpace(textPreviousLine) && string.IsNullOrWhiteSpace(textCurrentLine) && !string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textPreviousLine + mergeText + textNextLine;
                }
                else if (!string.IsNullOrWhiteSpace(textPreviousLine) && string.IsNullOrWhiteSpace(textCurrentLine) && string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textPreviousLine;
                }
                else if (string.IsNullOrWhiteSpace(textPreviousLine) && !string.IsNullOrWhiteSpace(textCurrentLine) && !string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textCurrentLine + mergeText + textNextLine;
                }
                else if (string.IsNullOrWhiteSpace(textPreviousLine) && !string.IsNullOrWhiteSpace(textCurrentLine) && string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textCurrentLine;
                }
                else if (string.IsNullOrWhiteSpace(textPreviousLine) && string.IsNullOrWhiteSpace(textCurrentLine) && !string.IsNullOrWhiteSpace(textNextLine))
                {
                    extractedText = textNextLine;
                }
                else
                {
                    extractedText = textPreviousLine + textCurrentLine + textNextLine;
                }
            }

            return extractedText;
        }

        protected string GetMergeText(bool mergeOptionSingleSpace)
        {
            if (mergeOptionSingleSpace)
            {
                return " ";
            }
            else
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Section Keywords: RELATIVE_SECTION:SectionInvoiceDetailsSubTotal; RELATIVE_SECTION:SectionInvoiceDetailsUnitPrice;
        /// </summary>
        /// <returns></returns>
        protected bool IsNextLineALineItem(IPdfTextReader textExtractor, int pageIndex, InvoiceSection section, RectangleF detectedNextLine)
        {
            bool isLineItem = false;

            try
            {
                if (section.EnableReadTextFromNextLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_NEXT_LINE)
                {
                    var relativeTypesInTitle = section.Keywords;

                    if (Regex.IsMatch(relativeTypesInTitle, ApplicationConstant.REGEX_PATTERN.KEY_VALUE_RELATIVE_SECTION, RegexOptions.IgnoreCase))
                    {
                        var matches = Regex.Matches(relativeTypesInTitle, ApplicationConstant.REGEX_PATTERN.KEY_VALUE_RELATIVE_SECTION, RegexOptions.IgnoreCase);
                        if (matches != null && matches.Count > 0)
                        {
                            foreach (Match match in matches)
                            {
                                string typeText = match.Value;
                                if (!string.IsNullOrWhiteSpace(typeText))
                                {
                                    var relativeType = InvoicePageTemplate.SectionTypeByName(typeText);
                                    var relativeSection = this.section.FindChildByType(relativeType);
                                    if (relativeSection != null && relativeSection.IsMapped())
                                    {
                                        var nextLineRelativeSectionRec = new RectangleF(relativeSection.Region.X, detectedNextLine.Y, relativeSection.Region.Width, detectedNextLine.Height);

                                        var text = textExtractor.GetTextFromPage(pageIndex, nextLineRelativeSectionRec);
                                        if (!string.IsNullOrWhiteSpace(text))
                                        {
                                            isLineItem = true;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                isLineItem = false;
            }

            return isLineItem;
        }

        /// <summary>
        /// Section Keywords: RELATIVE_SECTION:SectionInvoiceDetailsSubTotal; RELATIVE_SECTION:SectionInvoiceDetailsUnitPrice;
        /// </summary>
        /// <returns></returns>
        protected bool IsPreviousLineALineItem(IPdfTextReader textExtractor, int pageIndex, InvoiceSection section, RectangleF detectedNextLine)
        {
            bool isLineItem = false;

            try
            {
                if (section.EnableReadTextFromPreviousLine ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_READ_TEXT_FROM_PREVIOUS_LINE)
                {
                    var relativeTypesInTitle = section.Keywords;

                    if (Regex.IsMatch(relativeTypesInTitle, ApplicationConstant.REGEX_PATTERN.KEY_VALUE_RELATIVE_SECTION, RegexOptions.IgnoreCase))
                    {
                        var matches = Regex.Matches(relativeTypesInTitle, ApplicationConstant.REGEX_PATTERN.KEY_VALUE_RELATIVE_SECTION, RegexOptions.IgnoreCase);
                        if (matches != null && matches.Count > 0)
                        {
                            foreach (Match match in matches)
                            {
                                string typeText = match.Value;
                                if (!string.IsNullOrWhiteSpace(typeText))
                                {
                                    var relativeType = InvoicePageTemplate.SectionTypeByName(typeText);
                                    var relativeSection = this.section.FindChildByType(relativeType);
                                    if (relativeSection != null && relativeSection.IsMapped())
                                    {
                                        var nextLineRelativeSectionRec = new RectangleF(relativeSection.Region.X, detectedNextLine.Y, relativeSection.Region.Width, detectedNextLine.Height);

                                        var text = textExtractor.GetTextFromPage(pageIndex, nextLineRelativeSectionRec);
                                        if (!string.IsNullOrWhiteSpace(text))
                                        {
                                            isLineItem = true;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                isLineItem = false;
            }

            return isLineItem;
        }

        protected virtual void ConvertQuantityByUnit(InvoiceDetail invoiceDetail, SectionInvoiceDetails sectionInvoiceDetails)
        {
            if (invoiceDetail == null) return;

            //Adjust logic
            //If only convert for check button is checked => skip items not in unit codes list
            if (sectionInvoiceDetails.EnableUnitConversionOnlyForUnitCodes == true && (exclusiveConverts.Any()))
            {
                if (!Array.Exists(UnitConversionForUnitCodes, element => element.Contains(invoiceDetail.ItemNumber))) return;
                if (!Array.Exists(exclusiveConverts, e => exclusiveConverts.Contains(invoiceDetail.ItemNumber))) return;
            }
            //If in exclude list => skip
            //Else, check whether custom size exist, or covnert according to unit column
            if (blackListConverts.Any() && (Array.Exists(blackListConverts, element => element.Contains(invoiceDetail.ItemNumber)))) return;
            var unitSection = sectionInvoiceDetails.FindChild<SectionInvoiceDetailsUnit>();
            string unitText = this.GetText(unitSection);
            if (unitSection != null && unitSection.EnableUnitConversionOption.HasValue && unitSection.EnableUnitConversionOption.Value == true)
            {
                if (unitSection.EnableUnitConversionNoConversion ?? false) return;

                int quantityConvertIfMoreThan = unitSection.DefaultUnitConversionIfSizeMoreThan ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_IF_QUANTITY_MORE_THAN;

                double unitSize = this.GetNumber(unitSection);
                //Enable replacing text option as well
                //If the above return 0 -> attempt to extract as text then replace value if exist
                if (unitSize == 0 && unitSection.RegexPatterns.Count > 0)
                {
                    

                    foreach (var regex in unitSection.RegexPatterns)
                    {
                        bool isParsable = Double.TryParse(regex.TextReplace, out double numVal);
                        bool isMatched = Regex.IsMatch(unitText, regex.Syntax);
                        if (!string.IsNullOrWhiteSpace(regex.TextReplace) && isParsable && isMatched)
                        {
                            unitSize = numVal;
                            break;
                        }
                    }
                }
                if (exclusiveConverts.Any() && Array.Exists(exclusiveConverts, element => element.Contains(invoiceDetail.ItemNumber)))
                {
                    double customUnitSize;
                    if (double.TryParse(Regex.Match(Array.Find(exclusiveConverts, element => element.Contains(invoiceDetail.ItemNumber)), ApplicationConstant.REGEX_PATTERN.REPLACING_VALUE)?.Value, out customUnitSize))
                    {
                        unitSize = customUnitSize;
                    }
                }

                if (unitSize <= 0)
                {
                    return;
                    //unitSize = unitSection.DefaultUnitConversionSize ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_SIZE;
                }

                int quantityPrecision = unitSection.DefaultUnitConversionQuantityPrecision ?? ApplicationConstant.DEFAULT_TEMPLATE.DEFAULT_UNIT_CONVERSION_QUANTITY_PRECISION;

                //if the quantity is more than the unit size, convert the quantity to case
                //Modify the quantityConvertIfMoreThan variable
                //          If positive => check whether unitSize > quantityConvertIfMoreThan
                //          If negative => check whether unitSize < quantityConvertIfMoreThan * -1
                bool isConvertible = unitSection.DefaultIsConvertible ?? (unitSize >= quantityConvertIfMoreThan && quantityConvertIfMoreThan >= 0) || (unitSize <= (quantityConvertIfMoreThan * (-1)) && quantityConvertIfMoreThan < 0);
                if (unitSection.EnableUnitConversionToBottle ?? false)
                {
                    if (isConvertible)
                    {
                        invoiceDetail.Quantity = Math.Round(invoiceDetail.Quantity * unitSize, quantityPrecision, MidpointRounding.AwayFromZero);
                        invoiceDetail.TaxExclusiveUnitPrice = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(invoiceDetail.TaxExclusiveTotal / invoiceDetail.Quantity);
                    }
                }
                else if (unitSection.EnableUnitConversionToCase ?? false)
                {
                    if (isConvertible)
                    {
                        invoiceDetail.Quantity = Math.Round(invoiceDetail.Quantity / unitSize, quantityPrecision, MidpointRounding.AwayFromZero);
                        invoiceDetail.TaxExclusiveUnitPrice = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(invoiceDetail.TaxExclusiveTotal / invoiceDetail.Quantity);
                    }
                }
                else
                {
                    return;
                }

                invoiceDetail.TaxExclusiveTotal = this.MathRounder.Round<SectionInvoiceDetailsSubTotal>(invoiceDetail.Quantity * invoiceDetail.TaxExclusiveUnitPrice);
                invoiceDetail.RecalculateSubtotal(this.GetTaxRate(), this.MathRounder);
            }
        }
    }
}
