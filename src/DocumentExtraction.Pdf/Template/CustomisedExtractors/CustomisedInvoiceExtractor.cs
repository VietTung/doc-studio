using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.Remoting;
using System.Globalization;
using DocumentExtraction.Pdf.Common;
using RegexPattern = DocumentExtraction.Domain.Shared.Helpers.RegexPattern;
using RegexPatternType = DocumentExtraction.Domain.Shared.Helpers.RegexPatternType;
using DocumentExtraction.Pdf.Util.TemplateFunctions;

namespace DocumentExtraction.Pdf.Template.CustomisedExtractors
{
    public class CustomisedInvoiceExtractor : BaseInvoiceExtractor
    {
        private string[] DISCOUNT_KEYWORDS = new string[] { "allowance", "discount" };

        protected InvoicePageTemplate _template;
        protected IInvoiceDetector _detector;

        public MathRounder MathRounder { get; set; }

        public string[] UnacceptedValues { get; set; }

        public string[] PageBreakValues { get; set; }

        public string[] ReplacingValues { get; set; }

        public CustomisedInvoiceExtractor(InvoicePageTemplate template, Stream document) : this(template, document, null) { }

        /// <param name="readerOptions">Options for the readers the extractor and its detector use (null: the default).</param>
        public CustomisedInvoiceExtractor(InvoicePageTemplate template, Stream document, PdfReaderOptions? readerOptions) : base(document, template, readerOptions)
        {
            this._template = template;
            var detector = new InvoiceDetector(this.document, template);
            // One parse per template run: the detector reads the same PDF through the extractor's reader (same thread).
            detector.ShareReaderOf(this);
            _detector = detector;

            if (this._template != null)
            {
                this.MathRounder = new MathRounder((int)this._template.DecimalPoint, this._template.FindSectionInvoiceDetails());

                if (document != null)
                {
                    if ((bool)this._template.EnableExtractionIgnoreMargins)
                    {
                        // Legacy KeywordMapper margin stripping is omitted in the standalone demo.
                    }

                    try
                    {
                        var areas = this._template.GetMappedAreas();
                        string jsonAreas = JSONHelper.Serialize<List<RectangleF>>(areas);
                    }
                    catch { }
                }
            }
            else
            {
                this.MathRounder = new MathRounder(ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT);
            }
        }

        public static explicit operator CustomisedInvoiceExtractor(ObjectHandle v)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Get an instance of details extractor.
        /// This function can be overwritten
        /// </summary>
        /// <returns></returns>
        private IReadOnlyDictionary<Guid, LineTaxCells> _lineCells = new Dictionary<Guid, LineTaxCells>();

        /// <summary>The extracted lines' tax and WET cells as printed, by line UID (after <c>ExtractPDF</c>).</summary>
        public IReadOnlyDictionary<Guid, LineTaxCells> LineTaxCells => _lineCells;

        protected virtual InvoiceDetailsExtractor GetDetailsExtractor()
        {
            return new CustomisedDetailsExtractor(_template.RootSection, GetTextExtractor(), _detector);
        }

        protected override IEnumerable<Invoice> doExtraction()
        {
            IList<Invoice> result = new List<Invoice>();
            this.ExtractedRegions = new List<RectangleF>();

            if (_template == null) return result;

            InvoiceSection sectionAbn = _template.FindSectionByType(typeof(SectionSupplierABN));
            InvoiceSection sectionSupplier = _template.FindSectionByType(typeof(SectionSupplierName));
            InvoiceSection sectionInvoiceNumber = _template.FindSectionByType(typeof(SectionInvoiceNumber));
            InvoiceSection sectionReferenceNumber = _template.FindSectionByType(typeof(SectionReferenceNumber));
            InvoiceSection sectionInvoiceDate = _template.FindSectionByType(typeof(SectionInvoiceDate));
            InvoiceSection sectionPromisedDate = _template.FindSectionByType(typeof(SectionPromisedDate));
            InvoiceSection sectionDelieverTo = _template.FindSectionByType(typeof(SectionInvoiceDeliverTo));
            InvoiceSection sectionPurchaseOrderNo = _template.FindSectionByType(typeof(SectionOrderReferenceNumber));

            InvoiceSection sectionTotalExcl = _template.FindSectionByType(typeof(SectionTotalAmountExclGST));
            InvoiceSection sectionTotalGST = _template.FindSectionByType(typeof(SectionTotalGST));
            InvoiceSection sectionTotalIncl = _template.FindSectionByType(typeof(SectionTotalAmountInclGST));
            InvoiceSection sectionTotalFreight = _template.FindSectionByType(typeof(SectionFreightExclGST));
            InvoiceSection sectionTotalDiscount = _template.FindSectionByType(typeof(SectionTotalDiscount));
            InvoiceSection sectionRounding = _template.FindSectionByType(typeof(SectionRounding));
            InvoiceSection sectionAdditionalFee = _template.FindSectionByType(typeof(SectionAdditionalFee));

            this.UnacceptedValues = new string[] { };
            InvoiceSection sectionUnacceptedValues = _template.FindSectionByType(typeof(SectionInvoiceUnacceptedValue));
            if (sectionUnacceptedValues != null && !string.IsNullOrWhiteSpace(sectionUnacceptedValues.Text))
            {
                this.UnacceptedValues = sectionUnacceptedValues.Text.Split(';').Where(p => string.IsNullOrWhiteSpace(p) == false).Select(p => p.ToLower().Trim()).ToArray();
            }

            this.PageBreakValues = new string[] { };
            InvoiceSection sectionPageBreakValues = _template.FindSectionByType(typeof(SectionPageBreakValue));
            if (sectionPageBreakValues != null && !string.IsNullOrWhiteSpace(sectionPageBreakValues.Text))
            {
                this.PageBreakValues = sectionPageBreakValues.Text.Split(';').Where(p => string.IsNullOrWhiteSpace(p) == false).Select(p => p.ToLower().Trim()).ToArray();
            }

            this.ReplacingValues = new string[] { };
            InvoiceSection sectionInvoiceReplacingValues = _template.FindSectionByType(typeof(SectionInvoiceReplacingValue));
            if (sectionInvoiceReplacingValues != null && !string.IsNullOrWhiteSpace(sectionInvoiceReplacingValues.Text))
            {
                this.ReplacingValues = sectionInvoiceReplacingValues.Text.Split(';').Where(p => string.IsNullOrWhiteSpace(p) == false).Select(p => p.ToLower().Trim()).ToArray();
            }

            // Need to pass CancellationToken to Invoicedetector, so it can be used to cancel the extraction process in DetailsExtractor instance
            _detector.CancellationToken = this.CancellationToken;
            _detector.RowExtractionFailedCountLimit = this.RowExtractionFailedCountLimit;

            InvoiceDetailsExtractor detailExtractor = GetDetailsExtractor();
            detailExtractor.CultureInfo = this.CultureInfo;
            _lineCells = detailExtractor.LineCells;

            Invoice lastInvoice = null;

            InvoiceSection sectionIdentifier = _template.FindSectionByType(typeof(SectionInvoiceIdentifier));

            bool isValidFirstTime = false;
            bool isBypassCheckingEmptyInvoiceNumber = false;

            for (int i = 0; i < this.TotalPage; i++)
            {
                //this try block is used to prevent the program from crash when some of the page is damanged 
                try
                {
                    this.ExtractedRegions = new List<RectangleF>();
                    Invoice invoice = new Invoice();
                    bool getAbnFromLastInvoice = false;

                    //check template identifier 
                    if (sectionIdentifier != null && sectionIdentifier.IsMapped())
                    {
                        //Replace and toLower added to prevent case: Tax invoice and taxinvoice dont match
                        //var id = exSectionString(i, sectionIdentifier, false, false).Replace(" ","").ToLower();
                        //if (string.IsNullOrEmpty(id) || !id.ToLower().Trim().Contains(sectionIdentifier.Keywords.ToLower().Replace(" ", "").Trim()))
                        // *** Multiple identifiers are acceptable now. Separating keyword by comma (,)
                        if (IsIdentifierFound(i, sectionIdentifier))
                        {
                            if (_template.DocType == PdfDocumentType.STATEMENT.ToString())
                            {
                                invoice.InvoiceNumber = "01";
                                invoice.InvoiceDate = DateOnly.FromDateTime(DateTime.Now);
                                invoice.PromisedDate = DateOnly.FromDateTime(DateTime.Now);
                                invoice.ImageFilePath = i.ToString();
                                invoice.DocumentType = PdfDocumentType.STATEMENT.ToString();
                                invoice.TotalLines = 0;
                                invoice.TotalTax = 0;
                                invoice.TaxExclusiveFreight = 0;
                                invoice.TotalAmount = 0;

                                result.Add(invoice);
                                //out of loop and return invoice as statement
                                break;
                            }
                        }
                        else
                        {
                            if (!isValidFirstTime)
                            {
                                this.PageExtractedRegions.Add(this.ExtractedRegions);
                                continue;
                            }
                        }
                    }

                    invoice.SupplierABN = exSectionString(i, sectionAbn, true, true);
                    if (!TextHelper.ValidateABN(invoice.SupplierABN))
                    {
                        if (lastInvoice != null)
                        {
                            invoice.SupplierABN = lastInvoice.SupplierABN;
                            invoice.SupplierName = lastInvoice.SupplierName;
                            //invoice.InvoiceNumber = lastInvoice.InvoiceNumber;

                            getAbnFromLastInvoice = true;
                        }
                        else
                        {
                            invoice.SupplierABN = sectionAbn.Text;
                        }

                        if (TextHelper.ValidateABN(invoice.SupplierABN) == false)
                        {
                            if (!isValidFirstTime)
                            {
                                continue;
                            }
                        }
                    }

                    var invoiceNumber = exInvoiceNumber(i, sectionInvoiceNumber, out isBypassCheckingEmptyInvoiceNumber);
                    //if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber)) //cannot get the value from previous invoice, try to get it for its own
                    if (!getAbnFromLastInvoice)
                    {
                        invoice.InvoiceNumber = invoiceNumber;
                    }
                    else //the abn is from the last invoice then the invoice number might not be available
                    {

                        if (string.IsNullOrWhiteSpace(invoiceNumber))
                        {
                            invoice.InvoiceNumber = lastInvoice?.InvoiceNumber;
                        }
                        else
                        {
                            // Invoice number from diff page can have diff length as well, so will remove this statement to see whether other cases will work correctly or not
                            //
                            invoice.InvoiceNumber = invoiceNumber;

                            //if the new value does match the number in the last invoice, then use the new value; otherwise, use the value from the last invoice
                            /*if (invoiceNumber.Length == lastInvoice.InvoiceNumber.Length)
                                invoice.InvoiceNumber = invoiceNumber;
                            else
                                invoice.InvoiceNumber = lastInvoice.InvoiceNumber;
                            */
                        }
                    }

                    var referenceNumber = exInvoiceNumber(i, sectionReferenceNumber);
                    if (!getAbnFromLastInvoice)
                    {
                        invoice.ReferenceNumber = referenceNumber;
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(referenceNumber))
                        {
                            invoice.ReferenceNumber = lastInvoice?.ReferenceNumber;
                        }
                        else
                        {
                            invoice.ReferenceNumber = referenceNumber;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber)
                        && !isBypassCheckingEmptyInvoiceNumber)
                    {
                        if (!isValidFirstTime)
                        {
                            this.PageExtractedRegions.Add(this.ExtractedRegions);
                            continue;
                        }
                    }
                    else
                    {
                        isValidFirstTime = true;
                    }


                    if (string.IsNullOrEmpty(invoice.SupplierName))
                    {
                        invoice.SupplierName = exSectionString(i, sectionSupplier, true, true);
                        if (string.IsNullOrEmpty(invoice.SupplierName)) invoice.SupplierName = sectionSupplier.Text;
                    }

                    DateTime defaultInvoiceDate = DateTime.Today;
                    if (lastInvoice != null)
                    {
                        if (lastInvoice.InvoiceNumber == invoice.InvoiceNumber)
                        {
                            defaultInvoiceDate = lastInvoice.InvoiceDate.ToDateTime(TimeOnly.MinValue);
                        }
                    }

                    invoice.OrderReferenceNumber = exPurchaseOrderNumber(i, sectionPurchaseOrderNo);

                    invoice.InvoiceDate = DateOnly.FromDateTime(exSectionDate(i, sectionInvoiceDate, defaultInvoiceDate));
                    invoice.PromisedDate = DateOnly.FromDateTime(exDueDate(i, sectionPromisedDate, invoice.InvoiceDate.ToDateTime(TimeOnly.MinValue)));

                    if (invoice.PromisedDate < invoice.InvoiceDate)
                        invoice.PromisedDate = invoice.InvoiceDate;

                    if (sectionDelieverTo != null && sectionDelieverTo.IsMapped() && !String.IsNullOrEmpty(sectionDelieverTo.Text))
                    {
                        invoice.DeliverTo = exSectionString(i, sectionDelieverTo, false, false);
                    }

                    CustomizeInvoiceNumber(invoice, this.CustomerEmail);
                    invoice.InvoiceDetails = detailExtractor.ExtractDetails(i);
                    invoice.InvoiceDetails = this.RemoveSpecialCharacters(invoice.InvoiceDetails);
                    invoice.InvoiceDetails = this.ReplaceItems(invoice.InvoiceDetails, sectionInvoiceReplacingValues);
                    invoice.InvoiceDetails = this.RemoveUnacceptedItems(invoice.InvoiceDetails);
                    invoice.InvoiceDetails = this.ValidatePageBreakItems(invoice.InvoiceDetails);
                    invoice.RecalculateInvoiceDetails(this.TaxRate, this.MathRounder);

                    this.ExtractedRegions.AddRange(detailExtractor.ExtractedRegions);

                    float offsetY = 0;
                    if (_detector != null)
                    {
                        //try to adjust the position of section summary
                        InvoiceSection sect = null;

                        if (!string.IsNullOrWhiteSpace(sectionTotalExcl.Keywords)
                            && sectionTotalExcl.Region != null
                            && sectionTotalExcl.Region.IsEmpty == false)
                        {
                            sect = sectionTotalExcl;
                        }
                        else if (!string.IsNullOrWhiteSpace(sectionTotalIncl.Keywords)
                            && sectionTotalIncl.Region != null
                            && sectionTotalIncl.Region.IsEmpty == false)
                        {
                            sect = sectionTotalIncl;
                        }

                        if (sect != null)
                        {
                            var rect = _detector.AdjustSectionRectangleByKeywords(i, sect, sect.IsOCRSection());
                            offsetY = rect.Y - sect.Region.RectangleF.Y;
                        }
                    }

                    // Reading addition fee and converting it into a line item
                    double additionalFee = exSummaryCurrency(i, sectionAdditionalFee, offsetY);
                    var additionalFeeItem = this.CalculateInvoiceDetailFromSectionValue(sectionAdditionalFee, additionalFee);
                    if (additionalFeeItem != null)
                    {
                        invoice.InvoiceDetails.Add(additionalFeeItem);
                    }

                    invoice.TotalLines = exSummaryCurrency(i, sectionTotalExcl, offsetY);
                    invoice.TotalTax = exSummaryCurrency(i, sectionTotalGST, offsetY);

                    // Reading Freight with TaxType enabled and converting it to line item
                    double taxExclusiveFreight = exSummaryCurrency(i, sectionTotalFreight, offsetY);
                    double freightFeeItem = this.CalculateTaxOptionFromSectionValue(sectionTotalFreight, taxExclusiveFreight);
                    invoice.TaxExclusiveFreight = freightFeeItem;
                    
                    //Enable tax type for discount
                    if (sectionTotalDiscount != null)
                    {
                        double totalDiscount = Math.Abs(exSummaryCurrency(i, sectionTotalDiscount, offsetY));
                        if (sectionTotalDiscount.EnableTaxTypeOption == true)
                        {
                            double totalDiscountAfterTaxCal = this.CalculateTaxOptionFromSectionValue(sectionTotalDiscount, totalDiscount);
                            double discountTax = totalDiscount - totalDiscountAfterTaxCal;
                            invoice.TotalDiscount = totalDiscountAfterTaxCal;
                            invoice.TotalLines += discountTax;
                            invoice.TotalTax -= discountTax;
                        }
                        else
                        {
                            invoice.TotalDiscount = totalDiscount;
                        }
                    }

                    invoice.TotalAmount = exSummaryCurrency(i, sectionTotalIncl, offsetY);

                    if (invoice.TotalAmount == 0)
                    {
                        if (MathHelper.IsAbsoluteRoundingEqual(invoice.TotalLines, invoice.TotalTax, this.MathRounder.DecimalPoint))
                        {
                            invoice.TotalAmount = this.MathRounder.Round(invoice.TotalLines + invoice.TaxExclusiveFreight);
                        }
                        else
                        {
                            invoice.TotalAmount = this.MathRounder.Round(invoice.TotalLines + invoice.TotalTax + invoice.TaxExclusiveFreight);
                        }
                    }

                    if (sectionRounding != null)
                        invoice.Rounding = exSummaryCurrency(i, sectionRounding, offsetY);

                    // Passing decimals to Invoice object, so that it can be used at Front-End
                    invoice.DecimalPoint = this._template.DecimalPoint;
                    invoice.DecimalPointQuantity = this.MathRounder.GetDecimalPoint<SectionInvoiceDetailsQuantity>();
                    invoice.DecimalPointUnitPrice = this.MathRounder.GetDecimalPoint<SectionInvoiceDetailsUnitPrice>();
                    invoice.DecimalPointDiscount = this.MathRounder.GetDecimalPoint<SectionInvoiceDetailsDiscount>();
                    invoice.DecimalPointSubtotal = this.MathRounder.GetDecimalPoint<SectionInvoiceDetailsSubTotal>();
                    invoice.DecimalPointTax = this.MathRounder.GetDecimalPoint<SectionInvoiceDetailsTaxAmount>();

                    invoice.ExtractedByOCRTemplate = this._template.IsOCRTemplate();

                    invoice.ImageFilePath = i.ToString();
                    lastInvoice = invoice;
                    result.Add(invoice);

                    this.PageExtractedRegions.Add(this.ExtractedRegions);
                }
                catch (OperationCanceledException ex)
                {
                    throw ex;
                }
                catch (Exception ex)
                {

                    //reset the last page when there is a page damaged
                    lastInvoice = null;
                }
            }

            CustomizeInvoiceNumberInAllPages(result);

            //remove duplicate invoices
            /*for (int i = 0; i < result.Count(); i++)
            {
                var invoice = result[i];
                for (int j = i + 1; j < result.Count(); j++)
                {
                    var secondInvoice = result[j];
                    //compare by equal
                    if (invoice.Equals(secondInvoice))
                    {
                        result.RemoveAt(j);
                        j--;
                    }
                }
            }*/

            bool enableRowDetectionByFontSize = this._template != null ? (bool)this._template.EnableRowDetectionByFontSize : false;
            bool enableRowDetectionByNewLine = !enableRowDetectionByFontSize;

            //combine invoice
            //if the two invoices has the same number but not exactly the same, we combine them into one
            IList<Invoice> combinedResults = new List<Invoice>();
            foreach (var invoice1 in result.ToList())
            {
                //if there are more than same invoice number
                if (result.ToList().Where(x => x.InvoiceNumber == invoice1.InvoiceNumber).Count() > 1
                    && combinedResults.Where(x => x.InvoiceNumber == invoice1.InvoiceNumber).Count() == 0)
                {
                    if (result.Count() == 1) break;
                    //same invoice list
                    var sameInvoiceList = result.ToList().Where(x => x.InvoiceNumber == invoice1.InvoiceNumber).ToList();

                    invoice1.PromisedDate = sameInvoiceList.Max(x => x.PromisedDate);
                    invoice1.InvoiceDate = sameInvoiceList.Min(x => x.InvoiceDate);
                    invoice1.TotalLines = sameInvoiceList.Max(x => x.TotalLines);
                    invoice1.TotalTax = sameInvoiceList.Max(x => x.TotalTax);
                    invoice1.TaxExclusiveFreight = sameInvoiceList.Max(x => x.TaxExclusiveFreight);
                    invoice1.TaxInclusiveFreight = sameInvoiceList.Max(x => x.TaxInclusiveFreight);
                    invoice1.Rounding = sameInvoiceList.Max(x => Math.Abs(x.Rounding));
                    invoice1.TotalDiscount = sameInvoiceList.Max(x => Math.Abs(x.TotalDiscount));

                    double invoiceTotalAmount = sameInvoiceList.Max(x => x.TotalAmount);

                    if (invoiceTotalAmount <= 0) // If the invoice total is 0, then try to get the minimum value becasue the invoice might be credit note
                    {
                        invoiceTotalAmount = sameInvoiceList.Min(x => x.TotalAmount);
                    }
                    else if (invoiceTotalAmount > 0 && invoice1.TotalDiscount > 0) // In case invoice summaries are in different page
                    {
                        double minimumInvoiceTotal = sameInvoiceList.Min(x => x.TotalAmount);

                        if (minimumInvoiceTotal != 0)
                        {
                            invoiceTotalAmount = minimumInvoiceTotal;
                        }
                    }

                    invoice1.TotalAmount = invoiceTotalAmount;
                    double totalAmountBeforeDiscount = this.MathRounder.Round(invoiceTotalAmount + invoice1.TotalDiscount);

                    var sumSubtotal = sameInvoiceList.Sum(s1 => s1.InvoiceDetails.Sum(s2 => s2.SubTotal));

                    //add the details from the latter one to the previous one
                    foreach (var sameInvoice in sameInvoiceList)
                    {
                        //same invoice
                        if (invoice1.Equals(sameInvoice)) continue;
                        if (sameInvoice.InvoiceDetails != null)
                        {
                            foreach (var item in sameInvoice.InvoiceDetails.ToList())
                            {
                                // If invoice1.TotalAmount equals to the sum of subtotals of sameInvoiceList,
                                // then do not check duplicate
                                if ((totalAmountBeforeDiscount > 0 && sumSubtotal > 0) // Invoice
                                    && (Math.Floor(totalAmountBeforeDiscount) >= Math.Floor(sumSubtotal)))
                                {
                                    invoice1.InvoiceDetails.Add(item);
                                }
                                else if ((totalAmountBeforeDiscount < 0 && sumSubtotal < 0) // Credit Note
                                    && (Math.Floor(totalAmountBeforeDiscount) <= Math.Floor(sumSubtotal)))
                                {
                                    invoice1.InvoiceDetails.Add(item);
                                }
                                else
                                {
                                    // TR#2500 - Only check duplicate if detecting row height by new line
                                    if (enableRowDetectionByNewLine)
                                    {
                                        // Checking duplicate item before merge items
                                        bool isDuplicatedItem = false;
                                        foreach (var invoice1Item in invoice1.InvoiceDetails)
                                        {
                                            if (this.IsDuplicateInvoiceItem(invoice1Item, item))
                                            {
                                                isDuplicatedItem = true;
                                                break;
                                            }
                                        }

                                        if (!isDuplicatedItem)
                                            invoice1.InvoiceDetails.Add(item);
                                    }
                                    else
                                    {
                                        // Checking duplicate item before merge items
                                        bool isDuplicatedItem = false;

                                        var currentSum = invoice1.InvoiceDetails.Sum(x => x.SubTotal);
                                        currentSum += invoice1.TaxInclusiveFreight;
                                        currentSum += item.SubTotal;

                                        if (currentSum > invoice1.TotalAmount)
                                        {
                                            foreach (var invoice1Item in invoice1.InvoiceDetails)
                                            {
                                                if (this.IsDuplicateInvoiceItem(invoice1Item, item))
                                                {
                                                    isDuplicatedItem = true;
                                                    break;
                                                }
                                            }
                                        }

                                        if (!isDuplicatedItem)
                                            invoice1.InvoiceDetails.Add(item);
                                    }
                                }
                            }
                        }
                    }
                    //add to combinedREsult
                    combinedResults.Add(invoice1);
                }
                else if (result.ToList().Where(x => x.InvoiceNumber == invoice1.InvoiceNumber).Count() == 1
                    || combinedResults.Where(x => x.InvoiceNumber == invoice1.InvoiceNumber).Count() == 0)
                {
                    combinedResults.Add(invoice1);
                }

            }

            IList<Invoice> finalResults = new List<Invoice>();
            //adjust the total based on the details
            foreach (var invoice in combinedResults)
            {
                //adjust the total values according to details
                var inv = AdjustInvoiceNegativeItems(invoice);
                inv = RemoveRoundingLineItems(inv);
                inv = ApplyNextLineDiscount(inv, (bool)this._template.EnableApplyNextLineDiscount);
                inv = CalculateDiscountedUnitPrice(inv, (bool)this._template.EnableDiscountedUnitPrice);
                inv = AdjustInvoiceSummary(inv);

                inv = ConvertFreightLineItems(inv, sectionTotalFreight, this.TaxRate, this.MathRounder.DecimalPoint, null);
                inv = AllocateTotalDiscountToLineItems(inv, (bool)this._template.EnableTotalDiscountToLineItemsAllocation);
                inv = AllocateAdditionalFeeToLineItems(inv, sectionAdditionalFee, (bool)this._template.EnableAdditionalFeeToLineItemAllocation);
                inv = AdjustInvoiceTotalDiscount(inv, this.GetTaxPercentage(), this.MathRounder.DecimalPoint);
                inv = AllocateWetItems(inv, (bool)this._template.EnableWetItemsAllocation, this.TaxRate, this.MathRounder.DecimalPoint);
                inv = CheckDocumentType(inv);
                finalResults.Add(inv);
            }

            return finalResults;
        }

        protected virtual bool IsDuplicateInvoiceItem(InvoiceDetail item1, InvoiceDetail item2)
        {
            return item1.Equals(item2);
        }

        protected virtual bool IsIdentifierFound(int pageIndex, InvoiceSection sectionIdentifier)
        {
            bool isFound = false;

            if (sectionIdentifier != null && sectionIdentifier.IsMapped())
            {
                string identifier = exSectionString(pageIndex, sectionIdentifier, false, false);
                this.ExtractedRegions.Add(sectionIdentifier.Region.RectangleF);

                if (!string.IsNullOrWhiteSpace(identifier))
                {
                    string[] keywords = Regex.Split(sectionIdentifier.Keywords, @",");

                    if (keywords.Length > 0)
                    {
                        foreach (string keyword in keywords)
                        {
                            if (identifier.ContainsIgnoreCaseAndWhiteSpace(keyword))
                            {
                                isFound = true;
                                break;
                            }
                        }
                    }
                }
            }

            return isFound;
        }

        /// <summary>
        /// Removing a rounding item, will use only equal-comparison
        /// </summary>
        protected virtual Invoice RemoveRoundingLineItems(Invoice invoice)
        {
            List<InvoiceDetail> newDetails = new List<InvoiceDetail>();
            foreach (var item in invoice.InvoiceDetails)
            {
                if (!string.IsNullOrWhiteSpace(item.Description))
                {
                    string desc = item.Description.Replace(" ", string.Empty).ToLower();
                    if (!ApplicationConstant.ROUNDING_ITEM_KEYWORDS.Any(key => key.Equals(desc)))
                        newDetails.Add(item);
                }
                else
                    newDetails.Add(item);
            }

            invoice.InvoiceDetails = newDetails;
            return invoice;
        }

        protected virtual Invoice AdjustInvoiceNegativeItems(Invoice invoice)
        {
            var details = invoice.InvoiceDetails;

            if (details != null)
            {
                foreach (var item in invoice.InvoiceDetails)
                {
                    // If Subtotal is negative, then quantity must be negative
                    if (item.SubTotal < 0)
                    {
                        if (item.Quantity > 0)
                        {
                            item.Quantity *= -1;
                            item.TaxExclusiveUnitPrice *= -1;
                            item.TaxInclusiveUnitPrice *= -1;
                        }
                    }
                }
            }

            return invoice;
        }

        /// <summary>
        /// Some custom codes do not re-calculate TotalDiscount when do rounding.
        /// Also, TotalDisocunt is tax-exclusive and sometimes there is WET in the discount.
        /// So, we double-check TotalDiscount again after "AdjustInvoiceSummary" method.
        /// </summary>
        /// <param name="invoice"></param>
        /// <returns></returns>
        protected virtual Invoice AdjustInvoiceTotalDiscount(Invoice invoice, double taxPercentage, int decimalPoint = 2)
        {
            double actualTotalAmount = invoice.TotalAmount;
            double totalLines = invoice.TotalLines;
            double totalTax = invoice.TotalTax;
            double totalFrieght = invoice.TaxExclusiveFreight;
            double totalDiscount = invoice.TotalDiscount;
            double rounding = invoice.Rounding;
            int comparingDecimalPoint = decimalPoint - 1;
            double totalAmount = 0;

            if (invoice.TotalDiscount != 0)
            {
                double taxInTotalDiscount = MathHelper.Round(totalDiscount * taxPercentage, decimalPoint);
                double totalDiscountTaxInclusive = MathHelper.Round(Math.Abs(totalDiscount) + Math.Abs(taxInTotalDiscount), decimalPoint);
                double WetAndTaxInTotalDiscount = MathHelper.Round(((totalDiscount * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY) * this.GetTaxMultiply()) - totalDiscount);

                if (MathHelper.IsAbsoluteRoundingEqual(rounding, totalDiscount, decimalPoint))
                {
                    totalAmount = totalLines + totalTax + totalFrieght - totalDiscount;

                    if (MathHelper.IsRoundingEqual(totalAmount, actualTotalAmount, decimalPoint))
                    {
                        invoice.Rounding = MathHelper.Round(actualTotalAmount - totalAmount, decimalPoint);
                    }
                }
                else if (MathHelper.IsAbsoluteRoundingEqual(rounding, totalDiscountTaxInclusive, decimalPoint))
                {
                    totalAmount = totalLines + totalTax + totalFrieght - totalDiscountTaxInclusive;

                    if (MathHelper.IsRoundingEqual(totalAmount, actualTotalAmount, decimalPoint))
                    {
                        invoice.Rounding = MathHelper.Round(actualTotalAmount - totalAmount, decimalPoint);
                        invoice.TotalDiscount = totalDiscountTaxInclusive;
                    }
                }
                else if (MathHelper.IsAbsoluteRoundingEqual(rounding, taxInTotalDiscount, decimalPoint))
                {
                    totalAmount = totalLines + totalTax + totalFrieght - (totalDiscount + taxInTotalDiscount);

                    if (MathHelper.IsRoundingEqual(totalAmount, actualTotalAmount, decimalPoint))
                    {
                        invoice.Rounding = MathHelper.Round(actualTotalAmount - totalAmount, decimalPoint);
                        invoice.TotalDiscount = totalDiscount + taxInTotalDiscount;
                    }
                }
                else if (MathHelper.IsAbsoluteRoundingEqual(rounding, WetAndTaxInTotalDiscount, decimalPoint))
                {
                    totalAmount = totalLines + totalTax + totalFrieght - (totalDiscount + WetAndTaxInTotalDiscount);

                    if (MathHelper.IsRoundingEqual(totalAmount, actualTotalAmount, decimalPoint))
                    {
                        invoice.Rounding = MathHelper.Round(actualTotalAmount - totalAmount, decimalPoint);
                        invoice.TotalDiscount = totalDiscount + WetAndTaxInTotalDiscount;
                    }
                }
            }

            return invoice;
        }

        protected virtual Invoice AllocateWetItems(Invoice invoice, bool enableWetItemsAllocation, int taxRate, int decimalPoint)
        {
            if (enableWetItemsAllocation)
            {
                invoice.AllocateWetItems(taxRate, decimalPoint);
            }

            return invoice;
        }

        protected virtual Invoice ConvertFreightLineItems(Invoice invoice, InvoiceSection sectionFreight, int taxRate, int decimalPoint, int? roundingDecimalPointTax)
        {
            if (sectionFreight != null && !string.IsNullOrWhiteSpace(sectionFreight.Keywords))
            {
                invoice.ConvertFreightLineItems(sectionFreight, taxRate, decimalPoint, roundingDecimalPointTax);
            }

            return invoice;
        }

        /// <summary>
        /// Adjust the tax, total amount etc based on general rules or specific conventions.
        /// This function can be overwritten.
        /// </summary>
        /// <param name="invoice"></param>
        /// <returns></returns>
        protected virtual Invoice AdjustInvoiceSummary(Invoice invoice)
        {
            var details = invoice.InvoiceDetails;

            if (details != null)
            {
                var subTotal = Math.Round(details.Sum(x => x.SubTotal), 2);
                var totalLines = Math.Round(details.Sum(x => x.TaxExclusiveTotal), 2);
                var taxAmount = Math.Round(details.Sum(x => x.TaxBasisAmount), 2);

                //adjust the total lines according to suttotal (we trust subtotal more)
                if (Math.Abs(subTotal - (totalLines + taxAmount)) > 1) totalLines = subTotal - taxAmount;
                //if total tax is negative number -> make it positive
                //if (invoice.TotalTax < 0) invoice.TotalTax = invoice.TotalTax * -1;
                //check if SubTotal in details is tax-included
                if (invoice.TotalTax != 0 && taxAmount == 0)
                {
                    // consider GST
                    var taxRatio = invoice.TotalLines * 0.1 / invoice.TotalTax;

                    if (taxRatio > 0.99 && taxRatio < 1.01)
                    {
                        if (Math.Abs(subTotal - invoice.TotalAmount) < 1)
                        {
                            // the sum of subTotal is close to total amount
                            // looks like GST is included in totalLines,
                            // so we substract GST from sub total 
                            foreach (var detail in details)
                            {
                                var tax = Math.Round(detail.SubTotal * (1 - 1 / 1.1), 2, MidpointRounding.AwayFromZero);

                                detail.TaxBasisAmount = tax;
                                detail.TaxExclusiveTotal = detail.SubTotal - tax;

                                //calculate tax-exclusive price
                                if (detail.Quantity != 0)
                                {
                                    detail.TaxExclusiveUnitPrice -= Math.Round(tax / detail.Quantity, 3, MidpointRounding.AwayFromZero);
                                }
                            }
                        }
                        else if (Math.Abs(subTotal + invoice.TaxExclusiveFreight - invoice.TotalLines) < 1)
                        {
                            // the sume of subTotal is close to total lines
                            // it looks like the GST is not included in the sub total
                            // so we add GST to sub total
                            foreach (var detail in details)
                            {
                                var tax = Math.Round(detail.SubTotal * 0.1, 2, MidpointRounding.AwayFromZero);
                                detail.TaxBasisAmount = tax;
                                detail.TaxInclusiveTotal += tax;
                                detail.SubTotal += tax;

                                if (detail.Quantity != 0)
                                {
                                    detail.TaxInclusiveUnitPrice += Math.Round(tax / detail.Quantity, 3, MidpointRounding.AwayFromZero);
                                }
                            }
                        }
                    }

                    // consider WET + GST
                    taxRatio = invoice.TotalLines * 0.419 / invoice.TotalTax;
                    if (taxRatio > 0.99 && taxRatio < 1.01)
                    {
                        if (Math.Abs(subTotal - invoice.TotalAmount) < 1)
                        {
                            // the sum of subTotal is close to total amount
                            // looks like GST is included in totalLines,
                            // so we substract GST from sub total 
                            foreach (var detail in details)
                            {
                                var taxExclusiveTotal = detail.SubTotal / 1.419;
                                double wet = taxExclusiveTotal * 0.29;
                                double gst = Math.Round((taxExclusiveTotal + wet) * 0.1, 2, MidpointRounding.AwayFromZero);

                                detail.TaxBasisAmount = gst;
                                detail.TaxExclusiveTotal = detail.SubTotal - gst;
                                detail.TaxExclusiveUnitPrice = Math.Round(detail.TaxExclusiveTotal / detail.Quantity, 3, MidpointRounding.AwayFromZero);

                            }
                        }
                        else if (Math.Abs(subTotal + invoice.TaxExclusiveFreight - invoice.TotalLines) < 1)
                        {
                            // the sume of subTotal is close to total lines
                            // it looks like the GST is not included in the sub total
                            // so we add GST to sub total
                            foreach (var detail in details)
                            {
                                double wet = Math.Round(detail.SubTotal * 0.29, 2, MidpointRounding.AwayFromZero);
                                double gst = (detail.SubTotal + wet) * 0.1;

                                detail.TaxBasisAmount = gst;

                                var wetOnPrice = Math.Round(wet / detail.Quantity, 3, MidpointRounding.AwayFromZero);
                                detail.TaxExclusiveUnitPrice += wetOnPrice;
                                detail.TaxExclusiveTotal = Math.Round(detail.TaxExclusiveUnitPrice * detail.Quantity, 2, MidpointRounding.AwayFromZero);

                                detail.TaxInclusiveUnitPrice = Math.Round(detail.TaxInclusiveTotal / detail.Quantity, 3, MidpointRounding.AwayFromZero);
                                detail.TaxInclusiveTotal += wet + gst;
                                detail.SubTotal += wet + gst;
                            }
                        }
                    }

                    //re-calculate the amount
                    totalLines = Math.Round(details.Sum(x => x.TaxExclusiveTotal), 2);
                    taxAmount = Math.Round(details.Sum(x => x.TaxBasisAmount), 2);
                }

                // use total lines from the details to adjust total lines in the invoice
                if (totalLines != 0 && invoice.InvoiceDetails != null && invoice.InvoiceDetails.Count > 0)
                {
                    if (invoice.TotalLines == 0)
                    {
                        invoice.TotalLines = totalLines;
                    }
                    else
                    {
                        var diffTotal = invoice.TotalLines - totalLines;
                        var percentTotal = Math.Abs(diffTotal / totalLines);
                        if (percentTotal > 0.1)
                            invoice.TotalLines = totalLines;
                    }


                    if (invoice.TotalAmount == 0)
                    {
                        invoice.TotalAmount = subTotal - invoice.TotalDiscount + invoice.Rounding;
                    }
                    else
                    {
                        var diffAmount = invoice.TotalAmount - subTotal;
                        if (invoice.TotalTax > 0)
                            diffAmount -= invoice.TotalTax;
                        else if (taxAmount > 0)
                            diffAmount -= taxAmount;

                        if (invoice.TaxExclusiveFreight > 0)
                            diffAmount -= invoice.TaxExclusiveFreight;

                        if (invoice.TotalDiscount != 0)
                            diffAmount += invoice.TotalDiscount;

                        if (Math.Abs(diffAmount) > 0.1)
                        {
                            var percentAmount = Math.Abs(diffAmount / invoice.TotalAmount);
                            if (percentAmount > 0.1)
                                invoice.TotalAmount = subTotal - invoice.TotalDiscount + invoice.Rounding;
                        }
                    }

                    //adjust tax
                    if (invoice.TotalAmount > 0 && invoice.TotalLines > 0)
                    {
                        var calcTaxAmount = Math.Round(invoice.TotalAmount - invoice.TotalLines - invoice.TaxExclusiveFreight, 2);

                        //invoice.TotalTax = calcTaxAmount;
                        if (calcTaxAmount > 0)
                        {
                            //we still need to check the calculated amount because sometimes there is rounded value that does not present in the total
                            if (invoice.TotalTax == 0)
                            {
                                invoice.TotalTax = calcTaxAmount;
                            }
                            else
                            {
                                var diffAmount = invoice.TotalTax - calcTaxAmount;
                                var diffPercent = Math.Abs(diffAmount / invoice.TotalTax);
                                if (diffPercent > 0.1)
                                    invoice.TotalTax = calcTaxAmount;
                            }
                        }
                    }
                    else if (invoice.TotalTax == 0)
                    {
                        invoice.TotalTax = taxAmount;
                    }
                    else
                    {
                        var diffTax = invoice.TotalTax - taxAmount;
                        var percentTax = Math.Abs(diffTax / invoice.TotalTax);
                        if (percentTax > 0.1)
                            invoice.TotalTax = taxAmount;
                    }
                }
            }
            return invoice;
        }

        protected virtual Invoice CheckDocumentType(Invoice invoice)
        {
            //set the document type
            invoice.DocumentType = _template.DocType;

            if (string.IsNullOrEmpty(invoice.DocumentType))
            {
                if (invoice.InvoiceDetails != null && invoice.InvoiceDetails.Count > 0)
                    invoice.DocumentType = PdfDocumentType.INVOICE.ToString();
                else
                    invoice.DocumentType = PdfDocumentType.UNKNOWN.ToString();
            }

            if (invoice.DocumentType.Equals(PdfDocumentType.INVOICE.ToString()) && invoice.TotalAmount < 0)
            {
                invoice = ConvertDocumentTypeToCreditNote(invoice);
            }

            return invoice;
        }

        protected virtual Invoice ConvertDocumentTypeToCreditNote(Invoice invoice)
        {
            invoice.DocumentType = PdfDocumentType.CREDIT_NOTE.ToString();
            invoice.Rounding *= -1;
            invoice.TaxExclusiveFreight *= -1;
            invoice.TaxInclusiveFreight *= -1;
            invoice.TotalAmount *= -1;
            invoice.TotalDiscount *= -1;
            invoice.TotalLines *= -1;
            invoice.TotalTax *= -1;

            foreach (var item in invoice.InvoiceDetails)
            {
                item.Quantity *= -1;
                item.SubTotal *= -1;
                item.TaxBasisAmount *= -1;
                item.TaxExclusiveTotal *= -1;
                item.TaxInclusiveTotal *= -1;
            }

            return invoice;
        }

        protected Invoice AdjustSummaryBasedOnDetails(Invoice invoice)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return invoice;


            //get total lines from details
            var details = invoice.InvoiceDetails;

            var totalLines = Math.Round(details.Sum(x => x.TaxExclusiveTotal), 2);
            var taxAmount = Math.Round(details.Sum(x => x.TaxBasisAmount), 2);
            var subTotal = Math.Round(details.Sum(x => x.SubTotal), 2);

            invoice.TotalLines = totalLines;
            invoice.TotalTax = taxAmount;
            invoice.TotalAmount = subTotal;

            return invoice;
        }

        protected virtual string exSectionString(int pageIndex, InvoiceSection section, bool adjustRegion, bool tickoffKeywords, bool useOcr = false)
        {
            this.CancelExtractionIfRequested();

            if (section == null)
                return "";

            //string text = exTextFromSection(pageIndex, section);
            string text = string.Empty;

            if (section != null && section.Region != null && !section.Region.IsEmpty)
            {
                var rect = section.Region.RectangleF;

                //try to detect the accurate position 
                if (adjustRegion == true && _detector != null)
                {
                    rect = _detector.AdjustSectionRectangleByKeywords(pageIndex, section, this._template.IsOCRTemplate());
                }


                if (useOcr == true)
                {
                    IPdfTextReader extractor = GetTextExtractor(true, true);
text = extractor.GetTextFromPage(pageIndex, rect);
                    extractor.Dispose();
                }
                else
                {
                    IPdfTextReader extractor = GetTextExtractor(section.OCRMode, section.OCRResolution, this._template.IsOCRTemplate());
text = extractor.GetTextFromPage(pageIndex, rect);
                }

                section.ExtractedRegion = rect;
            }

            // No text content will be extracted if the region is not defined for the section
            //if (string.IsNullOrWhiteSpace(text))
            //    text = allTextFromCurrentDocument;


            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            if (section.EnableRemoveNewLineCode ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_REMOVE_NEWLINE_CODE)
            {
                text = InvoiceFunction.RemoveNewLineCodes(text);
            }

            if (!tickoffKeywords || string.IsNullOrWhiteSpace(section.Keywords)) return text;

            FindStringResult result = section.FindString(text);
            if (result.Found)
                return result.Text;
            else
                return text;
        }

        protected virtual string exInvoiceNumber(int pageIndex, InvoiceSection section, out bool isByPassCheckingEmptyInvoiceNumber)
        {
            isByPassCheckingEmptyInvoiceNumber = false;
            string invoiceNumber = exInvoiceNumber(pageIndex, section);            

            return invoiceNumber;
        }

        protected virtual string exInvoiceNumber(int pageIndex, InvoiceSection section)
        {
            string result = string.Empty;

            if (section == null 
                || (
                    !(section is SectionInvoiceNumber) && !(section is SectionReferenceNumber)
                )
            )
            {
                return result;
            }

            string text = exSectionString(pageIndex, section, true, false);

            result = CheckInvoiceNumberV2(section, text);

            //revalidate invoice number
            //is null or not contain a number in Invoice No
            if (string.IsNullOrEmpty(result) || !new Regex(@"\d").IsMatch(result))
            {
                //using OCR to extract Invoice No
                text = exSectionString(pageIndex, section, true, false, true);

                //get Invoice No from OCR Text
                result = CheckInvoiceNumberV2(section, text);
            }

            if (string.IsNullOrWhiteSpace(result))
            {
                text = exSectionString(pageIndex, section, false, false);
                result = CheckInvoiceNumberV2(section, text);
            }

            this.ExtractedRegions.Add(section.ExtractedRegion);

            return result;
        }

        protected virtual string CheckInvoiceNumberV2(InvoiceSection section, string text)
        {
            string result = string.Empty;

            if (section != null && section.IsMapped() && !string.IsNullOrWhiteSpace(text))
            {
                if (!string.IsNullOrEmpty(section.Keywords))
                {
                    string[] keywords = Regex.Split(section.Keywords, @",");
                    foreach (var key in keywords)
                    {
                        if (text.ContainsIgnoreCaseAndWhiteSpace(key))
                        {
                            // Replacing keyword without removing whitespace in text
                            string textNoKeyword = text.ReplaceIgnoreCase(key, string.Empty, false);

                            // Replacing keyword by removing whitespace in text
                            if (textNoKeyword.Equals(text))
                                textNoKeyword = text.ReplaceIgnoreCase(key, string.Empty, true);

                            if ((bool)section.EnableShrinkSpaces)
                                textNoKeyword = textNoKeyword.ShrinkSpaces();

                            result = InvoiceFunction.GetInvoiceNumber(textNoKeyword, section);
                            break;
                        }
                    }
                }
                else
                {
                    result = InvoiceFunction.GetInvoiceNumber(text, section);
                }

                result = result.Trim(ApplicationConstant.TRIMMING_INVOICE_NO_CHARS);
                result = result.NormaliseSpecialDashes();
            }

            return result;
        }

        protected string CheckInvoiceNumber(InvoiceSection section, string text)
        {
            string result = string.Empty;
            if (section == null)
                result = "";
            if (string.IsNullOrWhiteSpace(text)) return result;

            //check if the keyword can be found in the text
            var lastKeyword = string.Empty;
            if (!string.IsNullOrEmpty(section.Keywords))
            {
                var textLower = text.ToLower();
                var sectionKeywords = section.Keywords
                                        .Trim(new char[] { ' ', ':', ',', '#', '*', ' ' });
                var keywords = sectionKeywords.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (keywords != null && keywords.Count() > 0)
                {
                    int contained = 0;
                    //bool contained = false;
                    foreach (var key in keywords)
                    {
                        var k = key.Trim(new char[] { ' ', ':', ',', '#', '*', ' ', '\r', '\n', '\t' }).ToLower();
                        if (textLower.Contains(k))
                        {
                            contained += 1;
                            lastKeyword = key;
                        }
                    }
                    if (contained == 0)
                        return result;
                    else
                    {
                        int total = keywords.Count();
                        double percentage = (double)contained / total;
                        if (percentage <= 0.5) return result;
                    }
                }
            }

            string[] strs = text.Split(new string[] { "\n", "\r", " " }, StringSplitOptions.RemoveEmptyEntries);
            if (strs.Count() == 0)
            {
                result = "";
            }
            else if (strs.Count() == 1)
            {
                result = strs[0];
            }
            else
            {
                if (string.IsNullOrEmpty(lastKeyword)) //no keywords
                {
                    int matchedLength = 0;

                    foreach (var s in strs)
                    {
                        var match = Regex.Match(s, @"\d+");
                        if (match.Success)
                        {
                            //the longest number is the most likey candidate
                            if (match.Length > matchedLength)
                            {
                                result += s;
                                matchedLength = match.Length;
                            }
                        }
                    }

                }
                else
                {
                    var matchedKeyword = false;
                    lastKeyword = lastKeyword.ToLower();

                    foreach (var s in strs)
                    {
                        if (!matchedKeyword)
                        {
                            if (s.ToLower().Contains(lastKeyword)) matchedKeyword = true;
                        }

                        if (matchedKeyword)
                        {
                            var match = Regex.Match(s, @"\d+");
                            if (match.Success)
                            {
                                //the number that is following the keyword is the most likely candidate
                                result = s;

                                // Sometimes keywords still exist in the invoice#, so double-check again and remove it
                                if (s.ToLower().Contains(lastKeyword))
                                {
                                    var regex = new Regex(lastKeyword, RegexOptions.IgnoreCase);
                                    string invoiceNo = regex.Replace(s, string.Empty);
                                    result = invoiceNo;
                                }

                                break;
                            }
                        }
                    }
                }

            }
            if (!string.IsNullOrEmpty(result))
            {
                result = result.Trim(new char[] { ' ', '.', '#', ':', '[', ']', '*' });
            }

            return result;
        }

        protected virtual string exPurchaseOrderNumber(int pageIndex, InvoiceSection section)
        {
            string result = string.Empty;

            if (!(section is SectionOrderReferenceNumber)) return result;

            string text = exSectionString(pageIndex, section, true, false);

            result = CheckInvoiceNumberV2(section, text);

            if (String.IsNullOrEmpty(result) || !new Regex(@"\d").IsMatch(result))
            {
                //using OCR to extract PO No
                text = exSectionString(pageIndex, section, true, false, true);
                result = CheckInvoiceNumberV2(section, text);
            }

            if (string.IsNullOrWhiteSpace(result))
            {
                text = exSectionString(pageIndex, section, false, false);
                result = CheckInvoiceNumberV2(section, text);
            }

            this.ExtractedRegions.Add(section.ExtractedRegion);

            return result;
        }

        protected virtual DateTime exDueDate(int pageIndex, InvoiceSection section, DateTime defaultValue)
        {
            DateTime duedate = exSectionDate(pageIndex, section, DateTime.MinValue);

            // If DueDate equals to InvoiceDate, then try to extract day amount from the section
            if (duedate == DateTime.MinValue)
            {
                duedate = defaultValue;
                string text = exSectionString(pageIndex, section, true, false);

                if (string.IsNullOrWhiteSpace(text))
                    text = exSectionString(pageIndex, section, false, false);

                this.ExtractedRegions.Add(section.ExtractedRegion);

                string trimmedText = text.Replace(" ", string.Empty);
                bool isKeywordFound = false;
                string[] keywords = { };

                // Checking keywords and remove any found keyword from the text
                if (!string.IsNullOrWhiteSpace(section.Keywords))
                {
                    keywords = Regex.Split(section.Keywords, ",");
                    foreach (var key in keywords)
                    {
                        string trimmedKey = key.Replace(" ", string.Empty);
                        if (!string.IsNullOrWhiteSpace(trimmedKey))
                        {
                            Regex regex = new Regex(trimmedKey, RegexOptions.IgnoreCase);

                            if (regex.IsMatch(trimmedText))
                            {
                                isKeywordFound = true;
                                trimmedText = trimmedText.Replace(trimmedKey, string.Empty);
                                break;
                            }
                        }
                    }

                    // Returning the default value, if keywords are defined but there is no any mathcing
                    if (!isKeywordFound)
                        return defaultValue;
                }

                Regex regexDuedate = new Regex(ApplicationConstant.REGEX_PATTERN.DUE_DATE, RegexOptions.IgnoreCase);
                if (regexDuedate.IsMatch(trimmedText))
                {
                    string matchedText = regexDuedate.Match(trimmedText).Value;
                    string dayAmountText = Regex.Match(matchedText, ApplicationConstant.REGEX_PATTERN.DUE_DATE_DAY_AMOUNT).Value;
                    int dayAmount = 0;
                    Int32.TryParse(dayAmountText, out dayAmount);

                    // As default, maximum duedate amount is 60 days from the invoice date
                    if (dayAmount <= ApplicationConstant.DUE_DATE_AMOUNT_LIMIT)
                    {
                        if (section.EnableFollowingMonthDueDate ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_FOLLOWING_MONTH_DUE_DATE)
                        {
                            duedate = DateHelper.GetFollowingMonthDueDate(defaultValue, dayAmount);
                        }
                        else
                        {
                            duedate = duedate.AddDays(dayAmount);
                        }
                    }
                }
            }
            else
            {
                this.ExtractedRegions.Add(section.ExtractedRegion);
            }

            return duedate;
        }

        protected virtual DateTime exSectionDate(int pageIndex, InvoiceSection section, DateTime defaultValue)
        {
            DateTime result = DateTime.MinValue;

            string datestring = exSectionString(pageIndex, section, true, true);

            if (String.IsNullOrEmpty(datestring) || !new Regex(@"\d").IsMatch(datestring))
            {
                //using OCR to extract Invoice Date
                string text = exSectionString(pageIndex, section, true, false, true);

                if (!string.IsNullOrWhiteSpace(text))
                {
                    //recheck
                    try
                    {
                        text = InvoiceFunction.GetMatchedText(text, section);
                        result = DateHelper.ParseDateFromString(text, defaultValue, this.RegionCulture);
                        this.ExtractedRegions.Add(section.ExtractedRegion);

                        return result;
                    }
                    finally
                    {

                        if (result == null)
                        {
                            datestring = "";
                        }
                    }
                }
                else
                {
                    datestring = string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(datestring))
            {
                datestring = exSectionString(pageIndex, section, false, true);
            }

            //cann't find a date use today as value
            if (string.IsNullOrEmpty(datestring)) datestring = defaultValue.ToLongDateString();
            
            // Double check whether "datestring" still contains a keyword or not
            if (!string.IsNullOrEmpty(section.Keywords))
            {
                string[] keywords = Regex.Split(section.Keywords, @",");
                if (keywords.Length > 0)
                {
                    foreach (string keyword in keywords)
                    {
                        /*int indexOfKeyword = datestring.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
                        if (indexOfKeyword >= 0)
                        {
                            datestring = datestring.Substring(indexOfKeyword + keyword.Length);
                            break;
                        }*/

                        if (datestring.ContainsIgnoreCaseAndWhiteSpace(keyword))
                        {
                            datestring = datestring.ReplaceIgnoreCase(keyword, string.Empty, true);
                            break;
                        }
                    }
                }
            }

            if ((bool)section.EnableShrinkSpaces)
            {
                datestring = datestring.ShrinkSpaces();
            }

            datestring = InvoiceFunction.GetMatchedText(datestring, section);
            var returnDate = DateHelper.ParseDateFromString(datestring, defaultValue, this.RegionCulture);

            if (returnDate.Year < 2010 || returnDate.Year > DateTime.Now.Year)
            {
                // This line make the system get wrong "Due Date"
                //return new DateTime(DateTime.Now.Year, returnDate.Month, returnDate.Day);
            }

            if (returnDate != DateTime.MinValue)
            {
                this.ExtractedRegions.Add(section.ExtractedRegion);
            }

            return returnDate;
        }

        protected virtual double exSummaryCurrency(int pageIndex, InvoiceSection section, float offsetY, bool isCheckingNegative = true)
        {
            double result = 0.0;
            string text = string.Empty;
            string originalText = string.Empty;
            string textNoKeyword = string.Empty;

            if (section == null)
            {
                return result;
            }

            string[] sectionKeywords = Regex.Split(section.Keywords, @",");
            bool foundKeyword = false;

            if (offsetY != 0 && section.Region != null && section.Region.IsEmpty == false)
            {
                var originRect = section.Region.RectangleF;
                var inUseRect = new RectangleF(originRect.X, originRect.Y + offsetY, originRect.Width, originRect.Height);
                section.Region = new SectionRegion(inUseRect);

                text = exSectionString(pageIndex, section, false, false);

                // using OCR if "text" is empty
                if (string.IsNullOrWhiteSpace(text))
                {
                    text = exSectionString(pageIndex, section, false, false, true);
                }

                originalText = text;
                section.Region = new SectionRegion(originRect);               

                //check if the text extracted with adjustment contains keywords
                if (!string.IsNullOrWhiteSpace(section.Keywords))
                {
                    if (sectionKeywords.Length > 0)
                    {
                        foreach (string keyword in sectionKeywords)
                        {
                            if (text.ContainsIgnoreCaseAndWhiteSpace(keyword))
                            {
                                textNoKeyword = text.ReplaceIgnoreCase(keyword, string.Empty, true);
                                foundKeyword = true;
                                break;
                            }
                        }
                    }
                }
                else
                {
                    foundKeyword = true;
                }
            }

            //not found with adjustment
            if (string.IsNullOrEmpty(text) || (!string.IsNullOrEmpty(text) && foundKeyword == false))
            {
                text = exSectionString(pageIndex, section, true, false);
                originalText = text;

                if (!string.IsNullOrWhiteSpace(text))
                {
                    //check the keywords again
                    if (!string.IsNullOrEmpty(section.Keywords))
                    {
                        if (sectionKeywords.Length > 0)
                        {
                            foreach (string keyword in sectionKeywords)
                            {
                                if (text.ContainsIgnoreCaseAndWhiteSpace(keyword))
                                {
                                    textNoKeyword = text.ReplaceIgnoreCase(keyword, string.Empty, true);
                                    foundKeyword = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            this.ExtractedRegions.Add(section.ExtractedRegion);

            //no text or cannot find keyword
            if (string.IsNullOrEmpty(text) || (!string.IsNullOrWhiteSpace(section.Keywords) && foundKeyword == false))
                return result;

            //remove all space within the text, as the raw string might contain a space between digitals and/or after the point mark.
            //if (!string.IsNullOrEmpty(text) && string.IsNullOrWhiteSpace(section.Keywords))
            //if (!string.IsNullOrEmpty(text))
            //{
            //    text = originalText.Replace(" .", ".")
            //           .Replace(". ", ".");
            //}

            if (!string.IsNullOrWhiteSpace(textNoKeyword))
            {
                if ((bool)section.EnableShrinkSpaces)
                    text = textNoKeyword.ShrinkSpaces();
                else
                    text = textNoKeyword;
            }
            else if (!string.IsNullOrWhiteSpace(text))
            {
                if ((bool)section.EnableShrinkSpaces)
                    text = originalText.ShrinkSpaces();
                else
                    text = originalText.Replace(" .", ".").Replace(". ", ".");
            }

            text = text.FixOcrDistortedNumbers(this._template, section);
            text = text.EnsureOcrDecimalNumber(this._template, section);

            var cur = TextHelper.FindCurrencyInText(text, section.RegexPatterns, this.CultureInfo);
            if (string.IsNullOrEmpty(cur))
                cur = TextHelper.GetNumberStringFromText(text);

            if (MathHelper.TryParseDouble(cur, out result, this.CultureInfo))
            {
                // Can do any further validation here
            }

            return result;
        }

        protected virtual void CustomizeInvoiceNumber(Invoice invoice, string customerEmail)
        {

        }

        protected virtual void CustomizeInvoiceNumberInAllPages(IList<Invoice> invoices)
        {

        }

        protected double AdjustTotalInvoice(double extractedTotal, double calculatedTotal, double maxDiffPercentage = 0.1)
        {
            double returnVal = calculatedTotal;

            //different
            var diff = Math.Abs(extractedTotal - calculatedTotal) / extractedTotal;
            if (diff > 0 && diff <= maxDiffPercentage) // if it's 10 percent
            {
                returnVal = extractedTotal;
            }

            return returnVal;
        }

        protected IList<InvoiceDetail> RemoveUnacceptedItems(IList<InvoiceDetail> invoiceDetails)
        {
            List<InvoiceDetail> newInvoiceDetails = new List<InvoiceDetail>();

            if (invoiceDetails != null)
            {
                foreach (var item in invoiceDetails)
                {
                    if (this.IsInvoiceItemAccepted(item))
                        newInvoiceDetails.Add(item);
                }
            }

            return newInvoiceDetails;
        }

        protected bool IsInvoiceItemAccepted(InvoiceDetail detail)
        {
            bool isAccepted = true;

            if (this.UnacceptedValues.Length > 0)
            {
                string text = string.Empty;

                if (!string.IsNullOrWhiteSpace(detail.ItemNumber))
                {
                    if (this.UnacceptedValues.Any(key => detail.ItemNumber.ContainsIgnoreCase(key)))
                        isAccepted = false;
                }

                if (!string.IsNullOrWhiteSpace(detail.Description))
                {
                    if (this.UnacceptedValues.Any(key => detail.Description.ContainsIgnoreCase(key)))
                        isAccepted = false;
                }
            }

            return isAccepted;
        }

        /// <summary>
        /// The value in {{???}} will replace the value in front of "{{"
        /// E.g. ZZZMISC {{NEW CODE}}; MISC {{}}
        /// </summary>
        protected IList<InvoiceDetail> ReplaceItems(IList<InvoiceDetail> invoiceDetails, InvoiceSection sectionInvoiceReplacingValue)
        {
            if (invoiceDetails != null)
            {
                if (this.ReplacingValues.Length > 0)
                {
                    foreach (var replacingValue in this.ReplacingValues)
                    {
                        string replacingKey = Regex.Replace(replacingValue, ApplicationConstant.REGEX_PATTERN.REPLACING_VALUE_FORMAT, string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(replacingKey))
                        {
                            string replacingText = Regex.Match(replacingValue, ApplicationConstant.REGEX_PATTERN.REPLACING_VALUE)?.Value;

                            // Be able to replacing with empty string if there is no {{???}} or there is nothing in {{??}}
                            if (string.IsNullOrEmpty(replacingText))
                            {
                                replacingText = string.Empty;
                            }

                            foreach (var invoiceItem in invoiceDetails)
                            {
                                if (!string.IsNullOrWhiteSpace(invoiceItem.ItemNumber))
                                {
                                    if (invoiceItem.ItemNumber.ContainsIgnoreCase(replacingKey))
                                    {
                                        invoiceItem.ItemNumber = Regex.Replace(invoiceItem.ItemNumber, Regex.Escape(replacingKey), replacingText, RegexOptions.IgnoreCase);
                                    }
                                }

                                if (!string.IsNullOrWhiteSpace(invoiceItem.Description))
                                {
                                    if (invoiceItem.Description.ContainsIgnoreCase(replacingKey))
                                    {
                                        invoiceItem.Description = Regex.Replace(invoiceItem.Description, Regex.Escape(replacingKey), replacingText, RegexOptions.IgnoreCase);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            // Regex Pattern Replacing 
            if (sectionInvoiceReplacingValue != null)
            {
                if (sectionInvoiceReplacingValue.RegexPatterns != null && sectionInvoiceReplacingValue.RegexPatterns.Count > 0)
                {
                    foreach (var replaceRegex in sectionInvoiceReplacingValue.RegexPatterns)
                    {
                        var regex = replaceRegex.Syntax.Trim();
                        var replaceText = replaceRegex.TextReplace.Trim();
                        foreach (var invoiceItem in invoiceDetails)
                        {
                            if (!string.IsNullOrWhiteSpace(invoiceItem.ItemNumber))
                            {
                                if (Regex.IsMatch(invoiceItem.ItemNumber, regex, RegexOptions.IgnoreCase))
                                {
                                    invoiceItem.ItemNumber = Regex.Replace(invoiceItem.ItemNumber, regex, replaceText, RegexOptions.IgnoreCase);
                                }
                            }

                            if (!string.IsNullOrWhiteSpace(invoiceItem.Description))
                            {
                                if (Regex.IsMatch(invoiceItem.Description, regex, RegexOptions.IgnoreCase))
                                {
                                    invoiceItem.Description = Regex.Replace(invoiceItem.Description, regex, replaceText, RegexOptions.IgnoreCase);
                                }
                            }
                        }
                    }
                }
            }
            return invoiceDetails;
        }



        protected IList<InvoiceDetail> ValidatePageBreakItems(IList<InvoiceDetail> invoiceDetails)
        {
            List<InvoiceDetail> newInvoiceDetails = new List<InvoiceDetail>();

            if (invoiceDetails != null)
            {
                foreach (var item in invoiceDetails)
                {
                    if (this.IsPageBreakItem(item))
                    {
                        break;
                    }
                    else
                    {
                        newInvoiceDetails.Add(item);
                    }
                }
            }

            return newInvoiceDetails;
        }

        protected bool IsPageBreakItem(InvoiceDetail detail)
        {
            bool isPageBreak = false;

            if (this.PageBreakValues.Length > 0)
            {
                string text = string.Empty;

                if (!string.IsNullOrWhiteSpace(detail.ItemNumber))
                {
                    if (this.PageBreakValues.Any(key => detail.ItemNumber.ContainsIgnoreCase(key)))
                        isPageBreak = true;
                }

                if (!string.IsNullOrWhiteSpace(detail.Description))
                {
                    if (this.PageBreakValues.Any(key => detail.Description.ContainsIgnoreCase(key)))
                        isPageBreak = true;
                }
            }

            return isPageBreak;
        }

        protected Invoice CalculateDiscountedUnitPrice(Invoice invoice, bool enableDiscountedUnitPrice)
        {
            if (enableDiscountedUnitPrice)
            {
                foreach (var item in invoice.InvoiceDetails)
                {
                    if (item.DiscountPercentage != 0)
                    {
                        bool hasGst = item.TaxBasisAmount != 0 ? true : false;
                        double discountedUnitPrice = this.MathRounder.Round(item.TaxExclusiveUnitPrice * item.DiscountMultiply);

                        item.TaxExclusiveUnitPrice = discountedUnitPrice;
                        item.TaxExclusiveTotal = this.MathRounder.Round(discountedUnitPrice * item.Quantity);
                        item.TaxInclusiveUnitPrice = hasGst ? this.MathRounder.Round(item.TaxExclusiveUnitPrice * this.GetTaxMultiply()) : item.TaxExclusiveUnitPrice;
                        item.TaxInclusiveTotal = hasGst ? this.MathRounder.Round(item.TaxExclusiveTotal * this.GetTaxMultiply()) : item.TaxExclusiveTotal;
                        item.TaxBasisAmount = this.MathRounder.Round(item.TaxInclusiveTotal - item.TaxExclusiveTotal);
                        item.SubTotal = item.TaxInclusiveTotal;
                        item.DiscountPercentage = 0;
                    }
                }
            }

            return invoice;
        }

        protected virtual Invoice ApplyNextLineDiscount(Invoice invoice, bool enableApplyNextLineDiscount)
        {
            if (enableApplyNextLineDiscount)
            {
                List<Guid> discountItemIds = new List<Guid>();

                for (int i = 0; i < invoice.InvoiceDetails.Count(); i++)
                {
                    invoice.InvoiceDetails[i].UID = Guid.NewGuid();

                    if (this.IsDiscountItem(invoice.InvoiceDetails[i].Description))
                    {
                        int indexProductItem = i - 1;
                        if (i > 0)
                        {
                            discountItemIds.Add(invoice.InvoiceDetails[i].UID);

                            double discountTotal = invoice.InvoiceDetails[i].SubTotal;
                            double productTotal = invoice.InvoiceDetails[indexProductItem].SubTotal;

                            double discountMultiply = Math.Abs(this.MathRounder.Round(discountTotal / productTotal));
                            double discountPercent = this.MathRounder.Round(discountMultiply * 100);

                            double totalAfterDiscount = this.MathRounder.Round(productTotal * (1 - discountMultiply));

                            bool hasGst = invoice.InvoiceDetails[indexProductItem].TaxBasisAmount != 0 ? true : false;
                            double totalBeforeTax = 0;
                            double taxAmount = 0;

                            if (hasGst)
                            {
                                totalBeforeTax = this.MathRounder.Round(totalAfterDiscount / this.GetTaxMultiply());
                                taxAmount = this.MathRounder.Round(totalAfterDiscount - totalBeforeTax);
                            }

                            invoice.InvoiceDetails[indexProductItem].DiscountPercentage = discountPercent;
                            invoice.InvoiceDetails[indexProductItem].SubTotal = totalAfterDiscount;
                            invoice.InvoiceDetails[indexProductItem].TaxBasisAmount = taxAmount;
                        }
                    }
                }

                List<InvoiceDetail> newInvoiceDetails = invoice.InvoiceDetails.Where(product => !discountItemIds.Any(discountId => discountId == product.UID)).ToList();
                invoice.InvoiceDetails = newInvoiceDetails;
            }

            return invoice;
        }

        private bool IsDiscountItem(string desc)
        {
            if (DISCOUNT_KEYWORDS.Any(key => desc.ToLower().Contains(key)))
                return true;
            else
                return false;
        }

        protected InvoiceDetail CalculateInvoiceDetailFromSectionValue(InvoiceSection section, double extractedValue)
        {
            InvoiceDetail detail = null;

            if (
                extractedValue != 0
                && section != null
                && (section.EnableTaxTypeOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_OPTION)
            )
            {
                detail = new InvoiceDetail();
                detail.Description = section.Keywords;
                detail.Quantity = 1;

                double taxExcValue = extractedValue;
                double taxIncValue = extractedValue;

                if (section.EnableTaxTypeTaxExclusive ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_EXCLUSIVE)
                {
                    taxIncValue = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(extractedValue * this.GetTaxMultiply());
                }
                else if (section.EnableTaxTypeTaxInclusive?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_INCLUSIVE)
                {
                    taxExcValue = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(extractedValue / this.GetTaxMultiply());
                }

                detail.TaxExclusiveUnitPrice = taxExcValue;
                detail.TaxExclusiveTotal = taxExcValue;
                detail.TaxInclusiveUnitPrice = taxIncValue;
                detail.TaxInclusiveTotal = taxIncValue;
                detail.TaxBasisAmount = this.MathRounder.Round<SectionInvoiceDetailsTaxAmount>(taxIncValue - taxExcValue);
                detail.SubTotal = taxIncValue;
            }

            return detail;
        }

        protected double CalculateTaxOptionFromSectionValue(InvoiceSection section, double extractedValue)
        {
            double value = extractedValue;

            if (
                extractedValue != 0
                && section != null
                && (section.EnableTaxTypeOption ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_OPTION)
            )
                
            {

                if (section.EnableTaxTypeTaxExclusive ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_EXCLUSIVE)
                {
                    value = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(extractedValue * this.GetTaxMultiply());
                }
                else if (section.EnableTaxTypeTaxInclusive ?? ApplicationConstant.DEFAULT_TEMPLATE.ENABLE_TAX_TYPE_TAX_INCLUSIVE)
                {
                    value = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(extractedValue / this.GetTaxMultiply());
                }
            }

            return value;
        }

        protected IList<InvoiceDetail> RemoveSpecialCharacters(IList<InvoiceDetail> invoiceDetails)
        {
            if (invoiceDetails != null)
            {
                foreach (var invoiceItem in invoiceDetails)
                {
                    if (!string.IsNullOrWhiteSpace(invoiceItem.ItemNumber))
                    {
                        invoiceItem.ItemNumber = TextHelper.NormaliseNewLineCodes(invoiceItem.ItemNumber);
                    }

                    if (!string.IsNullOrWhiteSpace(invoiceItem.Description))
                    {
                        invoiceItem.Description = TextHelper.NormaliseNewLineCodes(invoiceItem.Description);
                    }

                    if (!string.IsNullOrWhiteSpace(invoiceItem.Unit))
                    {
                        invoiceItem.Unit = TextHelper.NormaliseNewLineCodes(invoiceItem.Unit);
                    }
                }
            }

            return invoiceDetails;
        }

        protected virtual Invoice AllocateTotalDiscountToLineItems(Invoice invoice, bool enableTotalDiscountToLineItemsAllocation)
        {
            if (enableTotalDiscountToLineItemsAllocation)
            {
                if (invoice.TotalDiscount > 0)
                {
                    var totalDiscountMoney = this.MathRounder.Round<SectionInvoiceDetailsDiscount>(invoice.TotalDiscount);
                    var invoiceTotalLines = this.MathRounder.Round<SectionInvoiceDetailsDiscount>(invoice.TotalLines);
                    var totalDiscountPercent = this.MathRounder.Round<SectionInvoiceDetailsDiscount>(totalDiscountMoney / invoiceTotalLines) * 100;

                    if (totalDiscountPercent > 100) totalDiscountPercent = 100;

                    foreach (var invoiceDetail in invoice.InvoiceDetails)
                    {
                        invoiceDetail.DiscountPercentage = totalDiscountPercent;
                    }

                    invoice.TotalDiscount = 0;
                    invoice.RecalculateInvoiceDetails(this.TaxRate, this.MathRounder);
                    InvoiceValidator.AdjustInvoiceSummary(invoice, this.MathRounder.DecimalPoint);
                }
            }

            return invoice;
        }

        protected virtual Invoice AllocateAdditionalFeeToLineItems(Invoice invoice, InvoiceSection sectionAdditionalFee, bool enableAdditionalFeeToLineItemAllocation)
        {
            
            if (enableAdditionalFeeToLineItemAllocation && sectionAdditionalFee != null)
            {
                List<string> keywords = Regex.Split(sectionAdditionalFee.Keywords, @",").ToList();
                InvoiceDetail additionalFeeDetail = invoice.InvoiceDetails.FirstOrDefault(item => keywords.Any(keyword => (item.Description ?? string.Empty).ToLower().Contains(keyword.ToLower())));
                if (additionalFeeDetail != null) {
                    invoice.InvoiceDetails.Remove(additionalFeeDetail);
                    double totalExc = invoice.InvoiceDetails.Sum(x => x.TaxExclusiveTotal);
                    double totalInc = invoice.InvoiceDetails.Sum(x => x.TaxInclusiveTotal);
                    invoice.TotalTax -= additionalFeeDetail.TaxBasisAmount;
                    foreach (var invoiceDetail in invoice.InvoiceDetails)
                    {
                        if (additionalFeeDetail.TaxBasisAmount == 0)
                        {
                            invoiceDetail.TaxExclusiveUnitPrice = this.MathRounder.Round<SectionInvoiceDetailsUnitPrice>(invoiceDetail.TaxExclusiveUnitPrice + (additionalFeeDetail.TaxExclusiveTotal / totalExc * invoiceDetail.TaxExclusiveTotal) / invoiceDetail.Quantity);
                        }
                        else
                        {
                            invoiceDetail.TaxInclusiveUnitPrice = this.MathRounder.Round<SectionInvoiceDetailsTaxInclusiveUnitPrice>(invoiceDetail.TaxInclusiveUnitPrice + (invoiceDetail.TaxInclusiveTotal / totalInc * additionalFeeDetail.TaxInclusiveTotal) / invoiceDetail.Quantity);
                            invoiceDetail.TaxExclusiveUnitPrice = invoiceDetail.TaxInclusiveUnitPrice / this.GetTaxMultiply();
                        }
                        
                        invoiceDetail.RecalculateSubtotal(this.TaxRate, this.MathRounder);
                    }

                    InvoiceValidator.AdjustInvoiceSummary(invoice, this.MathRounder.DecimalPoint);
                }
            }

            return invoice;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_detector != null)
                {
                    if (_detector is ExtractorBuilder builder)
                        builder.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
