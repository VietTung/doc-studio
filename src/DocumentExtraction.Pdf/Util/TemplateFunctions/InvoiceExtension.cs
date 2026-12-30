using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util.TemplateFunctions
{
    public static class InvoiceExtension
    {
        /// <summary>
        /// Check and remove total line item in the invoice detail if have
        /// </summary>
        /// <param name="invoice"></param>
        public static void RemoveTotalLine(this Invoice invoice)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return;

            var getPossibleTotalItemLines = invoice.InvoiceDetails.Where(x => (x.Description ?? string.Empty).ToLower().Contains("item totals")).ToList();

            if (getPossibleTotalItemLines != null && getPossibleTotalItemLines.Count > 0)
            {
                var getOtherItemsTotal = invoice.InvoiceDetails.Except(getPossibleTotalItemLines).Sum(x => x.SubTotal);

                foreach (var item in getPossibleTotalItemLines)
                {
                    var diffPercent = InvoiceFunction.CalculateDiffPercentage(item.SubTotal, getOtherItemsTotal);
                    if (diffPercent < 10)
                    {
                        invoice.InvoiceDetails.Remove(item);
                    }
                }
            }
        
        }

        /// <summary>
        /// recalculate the invoice detail's subtotal and discount
        /// </summary>
        /// <param name="invoice"></param>
        public static void RecalculateInvoiceByPercentDiscount(this Invoice invoice)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return;

            //total discount in percentage
            var discountPercentage = invoice.TotalDiscount;
            foreach (var item in invoice.InvoiceDetails)
            {
                item.DiscountPercentage = discountPercentage;
                item.SubTotal = Math.Round(item.SubTotal - (item.SubTotal * item.DiscountPercentage / 100), 2, MidpointRounding.AwayFromZero);
                item.TaxBasisAmount = Math.Round(item.TaxBasisAmount - (item.TaxBasisAmount * item.DiscountPercentage / 100), 2, MidpointRounding.AwayFromZero);
            }
            invoice.TotalDiscount = 0;
        }


        /// <summary>
        /// rounding all invoice details
        /// </summary>
        /// <param name="invoice"></param>
        public static void RoundingInvoiceDetails(this Invoice invoice, int decimals = 2, MidpointRounding midPointRounding = MidpointRounding.ToEven)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return;

            //total discount in percentage
            var discountPercentage = invoice.TotalDiscount;
            foreach (var item in invoice.InvoiceDetails)
            {
                item.TaxExclusiveUnitPrice = Math.Round(item.TaxExclusiveUnitPrice, decimals, midPointRounding);
                item.TaxInclusiveUnitPrice = Math.Round(item.TaxInclusiveUnitPrice, decimals, midPointRounding);
                item.SubTotal = Math.Round(item.SubTotal, decimals, midPointRounding);
                item.TaxInclusiveTotal = Math.Round(item.TaxInclusiveTotal, decimals, midPointRounding);
                item.TaxExclusiveTotal = Math.Round(item.TaxExclusiveTotal, decimals, midPointRounding);
                item.TaxBasisAmount = Math.Round(item.TaxBasisAmount, decimals, midPointRounding);
            }
        }

        public static void CalculateFreight(this Invoice invoice, double actualTotalAmount
            , double taxPercentage = ApplicationConstant.DEFAULT_TAX_RATE.AUS_PERCENTAGE
            , int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT
            , double diffThreshold = 1.0)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return;

            double negativeDiffThreshold = diffThreshold * -1;

            if (Math.Abs(actualTotalAmount) > Math.Abs(invoice.TotalAmount))
            {
                //exlusive tax
                var taxOfFreight = MathHelper.Round(invoice.TaxExclusiveFreight * taxPercentage, decimalPoint);
                if (invoice.TotalAmount < 0)
                {
                    actualTotalAmount *= -1;
                }
                var diffValExc = MathHelper.Round(actualTotalAmount - (Math.Abs(taxOfFreight) + Math.Abs(invoice.TaxExclusiveFreight) + Math.Abs(invoice.TotalAmount)), decimalPoint);
                var diffValInc = MathHelper.Round(actualTotalAmount - (Math.Abs(invoice.TaxExclusiveFreight) + Math.Abs(invoice.TotalAmount)), decimalPoint);

                var comparingDecPoint = decimalPoint - 1 >= 0 ? decimalPoint - 1 : 0;
                if (MathHelper.Round(diffValExc, comparingDecPoint) == 0)
                {
                    invoice.TotalTax += taxOfFreight;
                    invoice.TaxInclusiveFreight = MathHelper.Round(taxOfFreight + invoice.TaxExclusiveFreight, decimalPoint);
                    invoice.TotalAmount = MathHelper.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                }
                else if (MathHelper.Round(diffValInc, comparingDecPoint) == 0)
                {
                    taxOfFreight = MathHelper.Round(((invoice.TaxExclusiveFreight * taxPercentage) / (1 + taxPercentage)), decimalPoint);

                    invoice.TotalTax += taxOfFreight;
                    invoice.TaxInclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight, decimalPoint);
                    invoice.TaxExclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight - taxOfFreight, decimalPoint);
                    invoice.TotalAmount = MathHelper.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                }
                else
                {
                    if (diffValExc >= negativeDiffThreshold && diffValExc < diffThreshold)
                    {
                        invoice.TotalTax += taxOfFreight;
                        invoice.TaxInclusiveFreight = MathHelper.Round(taxOfFreight + invoice.TaxExclusiveFreight, decimalPoint);
                        invoice.TotalAmount = MathHelper.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                    }
                    //inclusive tax
                    else if (diffValInc >= negativeDiffThreshold && diffValInc < diffThreshold)
                    {
                        taxOfFreight = MathHelper.Round(((invoice.TaxExclusiveFreight * taxPercentage) / (1 + taxPercentage)), decimalPoint);

                        invoice.TotalTax += taxOfFreight;
                        invoice.TaxInclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight, decimalPoint);
                        invoice.TaxExclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight - taxOfFreight, decimalPoint);
                        invoice.TotalAmount = MathHelper.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);

                    }
                }
            }
        }

        public static void CalculateTaxInclusiveFreight(this Invoice invoice, double actualTotalAmount
            , double taxPercentage = ApplicationConstant.DEFAULT_TAX_RATE.AUS_PERCENTAGE
            , int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            var freightGst = MathHelper.Round(((invoice.TaxExclusiveFreight * taxPercentage) / (1 + taxPercentage)), decimalPoint);

            invoice.TotalTax += freightGst;
            invoice.TaxInclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight, decimalPoint);
            invoice.TaxExclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight - freightGst, decimalPoint);
            invoice.TotalAmount = MathHelper.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
        }

        public static void CreditNoteCalculateFreight(this Invoice invoice, double actualTotalAmount, double taxPercentage = ApplicationConstant.DEFAULT_TAX_RATE.AUS_PERCENTAGE)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0) return;

            if (Math.Abs(actualTotalAmount) > Math.Abs(invoice.TotalAmount))
            {
                //exlusive tax
                if (invoice.TaxExclusiveFreight < 0) invoice.TaxExclusiveFreight *= -1;
                var taxOfFreight = MathHelper.Round(invoice.TaxExclusiveFreight * taxPercentage, 2);
                
                if (invoice.TotalAmount < 0) actualTotalAmount *= -1;

                var diffValExc = actualTotalAmount - (taxOfFreight + invoice.TaxExclusiveFreight + invoice.TotalAmount);
                var diffValInc = actualTotalAmount - (invoice.TaxExclusiveFreight + invoice.TotalAmount);

                if (diffValExc >= -1 && diffValExc < 1)
                {
                    invoice.TotalTax += taxOfFreight;
                    invoice.TaxInclusiveFreight = taxOfFreight + invoice.TaxExclusiveFreight;
                    invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;
                }
                //inclusive tax
                else if (diffValInc >= -1 && diffValInc < 1)
                {
                    taxOfFreight = MathHelper.Round(((invoice.TaxExclusiveFreight * taxPercentage) / (1 + taxPercentage)), 2);
                    invoice.TotalTax += taxOfFreight;
                    invoice.TaxInclusiveFreight = invoice.TaxExclusiveFreight;
                    invoice.TaxExclusiveFreight = invoice.TaxExclusiveFreight - taxOfFreight;
                    invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;

                }
            }
            else if((invoice.SupplierName ?? string.Empty).ToLower().Contains("pfd"))
            {
                invoice.TaxInclusiveFreight = MathHelper.Round((invoice.TaxExclusiveFreight * (1 + taxPercentage)), 2) ;
                invoice.TotalTax = MathHelper.Round((invoice.TaxInclusiveFreight - invoice.TaxExclusiveFreight), 2) ;
                invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;
            }
        }

        public static void CalculatePossibleGST(this Invoice invoice, double taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            if (invoice == null || invoice.InvoiceDetails == null || invoice.InvoiceDetails.Count == 0 || invoice.TotalTax == 0) return;

            List<InvoiceDetail> invoiceDetailClone = invoice.InvoiceDetails.Select(x => x.Clone()).ToList();
            //temporarily calculate tax
            var tax = MathHelper.Round((taxRate + 100) / 100, decimalPoint);
            foreach (var itemDetail in invoiceDetailClone)
            {
                itemDetail.TaxBasisAmount = MathHelper.Round(MathHelper.Round(itemDetail.SubTotal * tax, decimalPoint) - itemDetail.SubTotal, decimalPoint);
            }

            // Adjusting total tax according to Frieght of the invoice
            double totalTaxAfterFreight = invoice.TotalTax;
            if (invoice.TaxExclusiveFreight != 0)
            {
                if (invoice.TaxExclusiveFreight == invoice.TaxInclusiveFreight)
                {
                    totalTaxAfterFreight = MathHelper.Round(totalTaxAfterFreight - MathHelper.Round(invoice.TaxExclusiveFreight * (taxRate / 100), decimalPoint), decimalPoint);
                }
                else
                {
                    totalTaxAfterFreight = MathHelper.Round(totalTaxAfterFreight - invoice.TaxInclusiveFreight - invoice.TaxExclusiveFreight, decimalPoint);
                }
            }

            //combination all of tax and return the first result if found
            var foundTaxItem = SumRecursive(invoiceDetailClone, totalTaxAfterFreight, new List<InvoiceDetail>());
            if (foundTaxItem != null)
            {
                foreach (var item in invoice.InvoiceDetails)
                {
                    var taxItem = foundTaxItem.Where(x => (x.ItemNumber == item.ItemNumber || x.Description == item.Description) && 
                                                            x.Quantity == item.Quantity && x.SubTotal == item.SubTotal).FirstOrDefault();

                    if (taxItem != null)
                    {
                        item.TaxInclusiveUnitPrice = MathHelper.Round(item.TaxExclusiveUnitPrice * tax, decimalPoint);
                        item.TaxInclusiveTotal = MathHelper.Round(item.TaxExclusiveTotal * tax, decimalPoint);
                        item.SubTotal = item.TaxInclusiveTotal;
                        item.TaxBasisAmount = MathHelper.Round(item.TaxInclusiveTotal - item.TaxExclusiveTotal, decimalPoint);

                        if(item.DiscountPercentage > 0)
                        {
                            item.SubTotal = MathHelper.Round(item.SubTotal - (item.SubTotal * item.DiscountPercentage / 100), decimalPoint);
                            item.TaxBasisAmount = MathHelper.Round(item.TaxBasisAmount - (item.TaxBasisAmount * item.DiscountPercentage / 100), decimalPoint);
                        }
                      
                    }
                }
            }
        }

        public static void ExcludeFreightItems(this Invoice invoice, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            List<InvoiceDetail> originalItems = InvoiceValidator.CloneInvoiceItems(invoice);
            List<InvoiceDetail> newItems = new List<InvoiceDetail>();
            List<InvoiceDetail> freightItems = new List<InvoiceDetail>();

            foreach (var item in invoice.InvoiceDetails)
            {
                string itemNumber = item.ItemNumber ?? string.Empty;
                string itemDesc = item.Description ?? string.Empty;

                if (ApplicationConstant.INVOICE.FREIGHT_ITEM_KEYWORDS.Any(key => itemDesc.ContainsIgnoreCaseAndWhiteSpace(key))
                        || ApplicationConstant.INVOICE.FREIGHT_ITEM_KEYWORDS.Any(key => itemNumber.ContainsIgnoreCaseAndWhiteSpace(key))
                    )
                {
                    freightItems.Add(item);
                }
                else
                {
                    newItems.Add(item);
                }
            }

            if (freightItems.Count() > 0)
            {
                if (freightItems.Count() != invoice.InvoiceDetails.Count())
                {
                    invoice.InvoiceDetails = newItems;

                    double totalFreightTaxInc = freightItems.Sum(sum => sum.SubTotal);
                    if (totalFreightTaxInc != 0)
                    {
                        double totalFreight = MathHelper.Round(totalFreightTaxInc / TaxHelper.GetMultiply(taxRate), decimalPoint);

                        invoice.TaxExclusiveFreight = totalFreight;
                        invoice.TaxInclusiveFreight = totalFreightTaxInc;
                    }

                    InvoiceValidator.AdjustInvoiceSummary(invoice, decimalPoint);
                }
            }
        }

        public static void AllocateWetItems(this Invoice invoice, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            List<InvoiceDetail> originalItems = InvoiceValidator.CloneInvoiceItems(invoice);
            List<InvoiceDetail> newItems = new List<InvoiceDetail>();
            List<InvoiceDetail> wetItems = new List<InvoiceDetail>();

            foreach (var item in invoice.InvoiceDetails)
            {
                string itemNumber = item.ItemNumber ?? string.Empty;
                string itemDesc = item.Description ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(itemDesc))
                {
                    if (ApplicationConstant.INVOICE.WET_ITEM_KEYWORDS.Any(key => itemDesc.ContainsIgnoreCaseAndWhiteSpace(key))
                        || ApplicationConstant.INVOICE.WET_ITEM_KEYWORDS.Any(key => itemNumber.ContainsIgnoreCaseAndWhiteSpace(key))
                        )
                    {
                        wetItems.Add(item);
                    }
                    else
                    {
                        newItems.Add(item);
                    }
                }
            }

            if (wetItems.Count() > 0)
            {
                invoice.InvoiceDetails = newItems;

                double subtotal = wetItems.Sum(sum => sum.SubTotal);
                invoice.Rounding = MathHelper.Round(invoice.Rounding + subtotal, decimalPoint);
                bool isSuccess = InvoiceExtension.IsWetExclusiveRounding(invoice, taxRate, decimalPoint);

                if (isSuccess == false)
                {
                    invoice.InvoiceDetails = originalItems;
                    InvoiceValidator.AdjustInvoiceSummary(invoice, decimalPoint);
                }
            }
        }

        private static bool IsWetExclusiveRounding(Invoice invoice, int taxRate, int decimalPoint)
        {
            bool isSuccess = false;

            using (CancellationTokenSource tokenSource = new CancellationTokenSource())
            {
                isSuccess = TaskHelper.RunTask(
                    () => InvoiceValidator.IsWetExclusiveRounding(invoice, taxRate, decimalPoint, tokenSource.Token)
                    , tokenSource
                    , ApplicationConstant.AUTO_ROUNDING_TIMEOUT);
            }

            return isSuccess;
        }

        public static void RecalculateInvoiceDetails(this Invoice invoice, int taxRate, MathRounder mathRounder)
        {
            bool hasGst = false;
            if (mathRounder.DecimalPoint == 0)
                mathRounder.DecimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT;

            foreach (var item in invoice.InvoiceDetails)
            {
                item.Quantity = mathRounder.Round<SectionInvoiceDetailsQuantity>(item.Quantity);
                item.TaxExclusiveUnitPrice = mathRounder.Round<SectionInvoiceDetailsUnitPrice>(item.TaxExclusiveUnitPrice);
                item.TaxExclusiveTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(item.TaxExclusiveUnitPrice * item.Quantity);
                
                hasGst = item.TaxBasisAmount != 0 ? true : false;
                item.TaxInclusiveUnitPrice = hasGst ? mathRounder.Round<SectionInvoiceDetailsUnitPrice>(item.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate)) : item.TaxExclusiveUnitPrice;
                item.TaxInclusiveTotal = hasGst ? mathRounder.Round<SectionInvoiceDetailsSubTotal>(item.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate)) : item.TaxExclusiveTotal;

                item.TaxBasisAmount = mathRounder.Round<SectionInvoiceDetailsTaxAmount>((item.TaxInclusiveTotal - item.TaxExclusiveTotal) * item.DiscountMultiply);
                item.SubTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(item.TaxInclusiveTotal * item.DiscountMultiply);
            }
        }

        /// <summary>
        /// ref: http://stackoverflow.com/questions/4632322/finding-all-possible-combinations-of-numbers-to-reach-a-given-sum
        /// calculate recursive for combination of numbers and compare with given value
        /// </summary>
        /// <param name="invoiceDetails"></param>
        /// <param name="target"></param>
        /// <param name="partial"></param>
        /// <returns></returns>
        private static List<InvoiceDetail> SumRecursive(List<InvoiceDetail> invoiceDetails, double target, List<InvoiceDetail> partial)
        {
            double s = 0;
            foreach (var x in partial)
            {
                s += x.TaxBasisAmount;
            }
            var diffPercent = Math.Abs(Math.Round(s, 2, MidpointRounding.AwayFromZero) - target)/((s+target)/2)*100;

            if (Math.Round(s, 2, MidpointRounding.AwayFromZero) == target)
            {
                return partial;
            }
            
            if (diffPercent <= 1)
            {
                return partial;
            }

            if (s >= target)
            {
                return null;
            }

            for (int i = 0; i < invoiceDetails.Count; i++)
            {
                List<InvoiceDetail> remaining = new List<InvoiceDetail>();
                InvoiceDetail n = invoiceDetails[i];
                for (int j = i + 1; j < invoiceDetails.Count; j++) remaining.Add(invoiceDetails[j]);

                List<InvoiceDetail> partial_rec = new List<InvoiceDetail>(partial);
                partial_rec.Add(n);
                var SumUpVal = SumRecursive(remaining, target, partial_rec);
                if (SumUpVal != null)
                {
                    return SumUpVal;
                }
            }

            return null;
        }

        public static void ConvertFreightLineItems(this Invoice invoice, InvoiceSection sectionFreight, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT, int? roundingDecimalPointTax = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            List<InvoiceDetail> originalItems = InvoiceValidator.CloneInvoiceItems(invoice);

            try
            {
                if (sectionFreight != null && !string.IsNullOrWhiteSpace(sectionFreight.Keywords))
                {
                    var keywords = TextHelper.SplitStringKeywords(sectionFreight.Keywords);
                    if (keywords != null && keywords.Length > 0)
                    {
                        List<InvoiceDetail> newItems = new List<InvoiceDetail>();
                        List<InvoiceDetail> freightItems = new List<InvoiceDetail>();

                        foreach (var item in invoice.InvoiceDetails)
                        {
                            bool isFreightItemFound = false;

                            foreach (var keyword in keywords)
                            {
                                string itemNumber = item.ItemNumber ?? string.Empty;
                                string itemDesc = item.Description ?? itemNumber;

                                if (itemDesc.ContainsIgnoreCaseAndWhiteSpace(keyword) || itemNumber.ContainsIgnoreCaseAndWhiteSpace(keyword))
                                {
                                    isFreightItemFound = true;
                                    break;
                                }
                            }

                            if (isFreightItemFound)
                            {
                                freightItems.Add(item);
                            }
                            else
                            {
                                newItems.Add(item);
                            }
                        }

                        if (freightItems.Count() > 0)
                        {
                            invoice.InvoiceDetails = newItems;

                            double freightTaxIncTotal = freightItems.Sum(sum => sum.SubTotal);
                            if (freightTaxIncTotal != 0)
                            {
                                double freightTax = MathHelper.Round(freightTaxIncTotal - (freightTaxIncTotal / TaxHelper.GetMultiply(taxRate)), decimalPoint);
                                double freightTaxExcTotal = MathHelper.Round(freightTaxIncTotal - freightTax, decimalPoint);

                                invoice.TaxExclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight + freightTaxExcTotal, decimalPoint);
                                invoice.TaxInclusiveFreight = MathHelper.Round(invoice.TaxExclusiveFreight * TaxHelper.GetMultiply(taxRate), decimalPoint);

                                InvoiceValidator.AdjustInvoiceSummary(invoice, decimalPoint, roundingDecimalPointTax);
                            }
                        }
                    }
                }
            }
            catch
            {
                invoice.InvoiceDetails = originalItems;
            }
        }

        public static void AdjustInvoiceNegativeItems(this Invoice invoice)
        {
            try
            {
                if (invoice.InvoiceDetails == null) return;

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
            catch { }
        }

        public static void ConvertDocumentTypeToCreditNote(this Invoice invoice)
        {
            try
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
            }
            catch { }
        }
    }
}
