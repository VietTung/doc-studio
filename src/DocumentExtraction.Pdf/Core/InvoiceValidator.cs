using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Util;
using DocumentExtraction.Pdf.Util.TemplateFunctions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Template
{
    public static class InvoiceValidator
    {
        public static ExtractResult ValidateRounding(Invoice invoice, int taxRate, CancellationToken token, int roundingDecimal = 2)
        {
            ExtractResult result = new ExtractResult(false, "");
            
            Invoice originalInvoice = invoice.Clone();
            List<InvoiceDetail> originalInvoiceItems = CloneInvoiceItems(invoice);
            originalInvoice.InvoiceDetails = originalInvoiceItems;

            try
            {
                if (IsTaxExclusiveRounding(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by Tax-Exclusive Rounding";
                }
                else if (IsNoTaxRounding(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by No-Tax Rounding";
                }
                else if (IsTaxInclusiveRounding(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by Tax-Inclusive Rounding";
                }
                else if (IsExtraItemsRounging(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by Extra-Items Rounding";
                }
                else if (IsWetExclusiveRounding(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by Wet-Exclusive Rounding";
                }
                else if (IsWetInclusiveRounding(invoice, taxRate, roundingDecimal, token))
                {
                    result.IsSuccess = true;
                    result.Info = "Auto-rounded by Wet-Inclusive Rounding";
                }

                // If there is any changes on invoice items and double-check the rounding again
                if (result.IsSuccess)
                {
                    if (Math.Abs(invoice.Rounding) > 1)
                    {
                        result.IsSuccess = false;
                        //invoice = originalInvoice; This will confuse object referencing
                        invoice.InvoiceDetails = originalInvoice.InvoiceDetails;
                        InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // If the process reaches the timeout-limit, then reversing invoice details
                result.IsSuccess = false;
                invoice.InvoiceDetails = originalInvoice.InvoiceDetails;
                InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
            }

            return result;
        }

        public static bool IsTaxExclusiveRounding(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token)
        {
            // Rounding == (Incoice.TotalAmount * GST_Rate)
            bool isSuccess = false;

            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal);
            if (rounding > 0)
            {
                // 1st Checking the TotalTax of all invoice items
                double invoiceTax = MathHelper.Round((invoice.TotalLines + invoice.TotalTax) * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                double diffRounding = Math.Abs(rounding - invoiceTax);
                if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
                {
                    InvoiceValidator.CalculateInvoiceItemsGst(invoice, taxRate, roundingDecimal);
                    isSuccess = true;
                }
                else
                {
                    List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);
                    clonedInvocieDetails = InvoiceValidator.CalculateInvoiceItemsGstWithClone(clonedInvocieDetails, taxRate, roundingDecimal);

                    double target = Math.Abs(rounding);
                    List<InvoiceDetail> foundInvoiceItems = SumTaxAmountRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, token);

                    if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                    {
                        foreach (var foundItem in foundInvoiceItems)
                        {
                            var invoiceItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                            if (invoiceItem != null)
                                InvoiceValidator.CalculateInvoiceItemGst(invoiceItem, taxRate, roundingDecimal);
                        }

                        InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                        isSuccess = true;
                    }
                }
            }

            return isSuccess;
        }

        public static bool IsTaxInclusiveRounding(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token)
        {
            // -Rounding == (Invoice.TotalGST)
            bool isSuccess = false;

            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal);
            if (rounding < 0)
            {
                rounding = Math.Abs(rounding);

                // 1st Checking the TotalTax of all invoice items
                double invoiceTax = MathHelper.Round(invoice.TotalLines * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                //double invoiceTax = MathHelper.Round(invoice.TotalTax, roundingDecimal); // No-Tax rounding
                double diffRounding = Math.Abs(rounding - invoiceTax);
                if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
                {
                    InvoiceValidator.CalculateInvoiceItemsInclusiveGst(invoice, taxRate, roundingDecimal);
                    isSuccess = true;
                }
                else
                {
                    List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);
                    clonedInvocieDetails = InvoiceValidator.CalculateInvoiceItemsInclusiveGstWithClone(clonedInvocieDetails, taxRate, roundingDecimal);

                    double target = Math.Abs(rounding);
                    List<InvoiceDetail> foundInvoiceItems = SumTaxAmountRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, token);

                    if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                    {
                        foreach (var foundItem in foundInvoiceItems)
                        {
                            var invoiceItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                            if (invoiceItem != null)
                                InvoiceValidator.CalculateInvoiceItemInclusiveGst(invoiceItem, taxRate, roundingDecimal);
                        }

                        InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                        isSuccess = true;
                    }
                }
            }

            return isSuccess;
        }

        public static bool IsExtraItemsRounging(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token)
        {
            // Calculate from Invoice.TotalAmount
            bool isSuccess = false;

            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal);
            if (rounding < 0
                && invoice.TotalAmount != 0)
            {
                List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);

                double target = Math.Abs(rounding);
                List<InvoiceDetail> foundInvoiceItems = SumSubTotalRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, token);

                if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                {
                    foreach (var foundItem in foundInvoiceItems)
                    {
                        var extraItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                        if (extraItem != null)
                            invoice.InvoiceDetails.Remove(extraItem);
                    }

                    InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                    isSuccess = true;
                }
            }

            return isSuccess;
        }

        public static bool IsWetExclusiveRounding(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token, bool roundToZero = false)
        {
            // 1st, matching the rounding amount with invoice-items * WET_RATE
            bool isSuccess = false;
            
            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal, roundToZero);
            if (rounding > 0)
            {
                // 1st
                List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);
                clonedInvocieDetails = InvoiceValidator.CalculateInvoiceItemsWetWithClone(clonedInvocieDetails, taxRate, roundingDecimal);

                double target = Math.Abs(rounding);
                List<InvoiceDetail> foundInvoiceItems = SumWetAmountRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, taxRate, token, roundToZero);

                if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                {
                    foreach (var foundItem in foundInvoiceItems)
                    {
                        var invoiceItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                        if (invoiceItem != null)
                            InvoiceValidator.CalculateInvoiceItemWet(invoiceItem, taxRate, roundingDecimal);
                    }

                    InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                    isSuccess = true;
                }
            }

            return isSuccess;
        }

        public static bool IsWetInclusiveRounding(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token, bool roundToZero = false)
        {
            // 1st, matching the rounding amount with invoice-items * WET_RATE
            bool isSuccess = false;

            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal, roundToZero);
            if (rounding < 0)
            {
                // 1st
                List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);

                double target = Math.Abs(rounding);
                List<InvoiceDetail> foundInvoiceItems = SumWetAmountRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, taxRate, token, roundToZero);

                if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                {
                    foreach (var foundItem in foundInvoiceItems)
                    {
                        var invoiceItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                        if (invoiceItem != null)
                            InvoiceValidator.RemoveInvoiceItemWet(invoiceItem, taxRate, roundingDecimal);
                    }

                    InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                    isSuccess = true;
                }
            }

            return isSuccess;
        }

        public static bool IsNoTaxRounding(Invoice invoice, int taxRate, int roundingDecimal, CancellationToken token)
        {
            // -Rounding == Invoice.TotalTax
            bool isSuccess = false;

            double rounding = MathHelper.Round(invoice.Rounding, roundingDecimal);
            if (rounding < 0)
            {
                rounding = Math.Abs(rounding);

                // 1st Checking the TotalTax of all invoice items
                double invoiceTax = MathHelper.Round(invoice.TotalTax, roundingDecimal);
                double diffRounding = Math.Abs(rounding - invoiceTax);
                if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
                {
                    InvoiceValidator.CalculateInvoiceItemsNoGst(invoice, taxRate, roundingDecimal);
                    isSuccess = true;
                }
                else
                {
                    List<InvoiceDetail> clonedInvocieDetails = InvoiceValidator.CloneInvoiceItems(invoice);
                    //clonedInvocieDetails = InvoiceValidator.CalculateInvoiceItemsInclusiveGstWithClone(clonedInvocieDetails, taxRate, roundingDecimal);

                    double target = Math.Abs(rounding);
                    List<InvoiceDetail> foundInvoiceItems = SumTaxAmountRecursive(clonedInvocieDetails, target, new List<InvoiceDetail>(), roundingDecimal, token);

                    if (foundInvoiceItems != null && foundInvoiceItems.Count() > 0)
                    {
                        foreach (var foundItem in foundInvoiceItems)
                        {
                            var invoiceItem = invoice.InvoiceDetails.FirstOrDefault(w => w.UID == foundItem.UID);
                            if (invoiceItem != null)
                                InvoiceValidator.CalculateInvoiceItemNoGst(invoiceItem, taxRate, roundingDecimal);
                        }

                        InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
                        isSuccess = true;
                    }
                }
            }

            return isSuccess;
        }

        public static List<InvoiceDetail> CloneInvoiceItems(Invoice invoice)
        {
            return invoice.InvoiceDetails.Select(x => x.Clone(x.UID)).ToList();
        }

        public static void AdjustInvoiceSummary(Invoice invoice, int roundingDecimal, int? roundingDecimalPointTax = null)
        {
            int decimalPointTax = roundingDecimalPointTax != null ? (int)roundingDecimalPointTax : roundingDecimal;
            var details = invoice.InvoiceDetails;

            var totalLines = MathHelper.Round(details.Sum(x => (x.SubTotal - x.TaxBasisAmount)), roundingDecimal);
            var taxAmount = MathHelper.Round(details.Sum(x => x.TaxBasisAmount), decimalPointTax);

            var subTotal = MathHelper.Round(details.Sum(x => x.SubTotal), roundingDecimal);

            var totalDiscount = invoice.TotalDiscount;
            if (totalDiscount != 0)
            {
                if (totalLines < 0 && totalDiscount > 0) totalDiscount *= -1;
                if (totalLines > 0 && totalDiscount < 0) totalDiscount *= -1;
                subTotal = MathHelper.Round(totalLines - totalDiscount + taxAmount, roundingDecimal);
            }

            invoice.TotalLines = totalLines;
            invoice.TotalTax = taxAmount;
            var actualTotalAmount = invoice.TotalAmount;
            invoice.TotalAmount = subTotal;

            //freight
            if (invoice.TaxExclusiveFreight != 0)
            {
                invoice.TotalTax = MathHelper.Round(invoice.TotalTax + invoice.TaxInclusiveFreight - invoice.TaxExclusiveFreight, decimalPointTax);
                invoice.TotalAmount = MathHelper.Round(invoice.TotalAmount + invoice.TaxInclusiveFreight, roundingDecimal);
            }

            invoice.Rounding = MathHelper.Round(actualTotalAmount - invoice.TotalAmount, roundingDecimal);
            invoice.TotalAmount = actualTotalAmount;
        }

        /// <summary>
        /// ref: http://stackoverflow.com/questions/4632322/finding-all-possible-combinations-of-numbers-to-reach-a-given-sum
        /// calculate recursive for combination of numbers and compare with given value
        /// </summary>
        private static List<InvoiceDetail> SumSubTotalRecursive(List<InvoiceDetail> invoiceDetails, double target, List<InvoiceDetail> partial, int roundingDecimal, CancellationToken token)
        {
            double s = 0;
            foreach (var x in partial)
            {
                s += x.SubTotal;
            }

            // As default, maximum accepted rounding is 10 cents for the equality
            double diffRounding = Math.Abs(MathHelper.Round(target, roundingDecimal) - MathHelper.Round(s, roundingDecimal));
            if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
            {
                return partial;
            }

            if (s >= target)
            {
                return null;
            }

            for (int i = invoiceDetails.Count - 1; i >= 0; i--)
            {
                List<InvoiceDetail> remaining = new List<InvoiceDetail>();
                for (int j = i - 1; j >= 0; j--)
                {
                    token.ThrowIfCancellationRequested();
                    remaining.Add(invoiceDetails[j]);
                }

                InvoiceDetail n = invoiceDetails[i];
                List<InvoiceDetail> partial_rec = new List<InvoiceDetail>(partial);
                partial_rec.Add(n);

                var sumUpValue = SumSubTotalRecursive(remaining, target, partial_rec, roundingDecimal, token);
                if (sumUpValue != null)
                {
                    return sumUpValue;
                }
            }

            return null;
        }

        /// <summary>
        /// ref: http://stackoverflow.com/questions/4632322/finding-all-possible-combinations-of-numbers-to-reach-a-given-sum
        /// calculate recursive for combination of numbers and compare with given value
        /// </summary>
        private static List<InvoiceDetail> SumTaxAmountRecursive(List<InvoiceDetail> invoiceDetails, double target, List<InvoiceDetail> partial, int roundingDecimal, CancellationToken token)
        {
            double s = 0;
            foreach (var x in partial)
            {
                s += x.TaxBasisAmount;
            }
            
            double diffRounding = Math.Abs(MathHelper.Round(target, roundingDecimal) - MathHelper.Round(s, roundingDecimal));
            if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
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
                for (int j = i + 1; j < invoiceDetails.Count; j++)
                {
                    token.ThrowIfCancellationRequested();
                    remaining.Add(invoiceDetails[j]);
                }

                InvoiceDetail n = invoiceDetails[i];
                List<InvoiceDetail> partial_rec = new List<InvoiceDetail>(partial);
                partial_rec.Add(n);

                var sumUpValue = SumTaxAmountRecursive(remaining, target, partial_rec, roundingDecimal, token);
                if (sumUpValue != null)
                {
                    return sumUpValue;
                }
            }

            return null;
        }

        /// <summary>
        /// ref: http://stackoverflow.com/questions/4632322/finding-all-possible-combinations-of-numbers-to-reach-a-given-sum
        /// calculate recursive for combination of numbers and compare with given value
        /// </summary>
        private static List<InvoiceDetail> SumWetAmountRecursive(List<InvoiceDetail> invoiceDetails, double target, List<InvoiceDetail> partial, int roundingDecimal, int taxRate, CancellationToken token, bool roundToZero = false)
        {
            double s = 0;
            foreach (var x in partial)
            {
                double totalBeforeTax = x.SubTotal - x.TaxBasisAmount;
                double totalBeforeWet = MathHelper.Round(totalBeforeTax / ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, roundingDecimal, roundToZero);
                double wetAmount = MathHelper.Round(x.SubTotal, roundingDecimal) - MathHelper.Round(totalBeforeWet * TaxHelper.GetMultiply(taxRate), roundingDecimal, roundToZero);
                s += MathHelper.Round(wetAmount, roundingDecimal, roundToZero);
            }
                        
            double diffRounding = Math.Abs(MathHelper.Round(target, roundingDecimal, roundToZero) - MathHelper.Round(s, roundingDecimal, roundToZero));
            if (diffRounding <= InvoiceValidator.GetAcceptedRounding(roundingDecimal))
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
                for (int j = i + 1; j < invoiceDetails.Count; j++)
                {
                    token.ThrowIfCancellationRequested();
                    remaining.Add(invoiceDetails[j]);
                }

                InvoiceDetail n = invoiceDetails[i];
                List<InvoiceDetail> partial_rec = new List<InvoiceDetail>(partial);
                partial_rec.Add(n);

                var sumUpValue = SumWetAmountRecursive(remaining, target, partial_rec, roundingDecimal, taxRate, token);
                if (sumUpValue != null)
                {
                    return sumUpValue;
                }
            }

            return null;
        }

        private static double GetAcceptedRounding(int roundingDecimal)
        {
            if (roundingDecimal >= 0)
            {
                int acceptedRoundingDecimal = roundingDecimal - 1;
                if (acceptedRoundingDecimal < 1) acceptedRoundingDecimal = 0;

                return Math.Pow(10, acceptedRoundingDecimal * -1);

                /*
                 * This 2 lines yield the same result as the above code
                double divider = Math.Pow(10, acceptedRoundingDecimal);
                return 1 / divider;
                */
            }
            else
            {
                throw new Exception("Rounding Decimal must be more than zero.");
            }
        }

        private static void CalculateInvoiceItemsGst(Invoice invoice, int taxRate, int roundingDecimal)
        {
            foreach (var item in invoice.InvoiceDetails)
            {
                InvoiceValidator.CalculateInvoiceItemGst(item, taxRate, roundingDecimal);
            }

            InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
        }
        private static List<InvoiceDetail> CalculateInvoiceItemsGstWithClone(List<InvoiceDetail> invoiceItems, int taxRate, int roundingDecimal)
        {
            List<InvoiceDetail> newInvoiceItems = new List<InvoiceDetail>();

            foreach (var item in invoiceItems)
            {
                InvoiceValidator.CalculateInvoiceItemGst(item, taxRate, roundingDecimal);
                newInvoiceItems.Add(item);
            }

            return newInvoiceItems;
        }
        private static void CalculateInvoiceItemGst(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            invoiceItem.TaxInclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            invoiceItem.TaxInclusiveTotal = MathHelper.Round(invoiceItem.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);

            if (invoiceItem.DiscountPercentage > 0)
            {
                double subtotal = invoiceItem.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (invoiceItem.DiscountPercentage / 100)), roundingDecimal);
                invoiceItem.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                invoiceItem.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            }
            else
            {
                invoiceItem.TaxBasisAmount = MathHelper.Round(invoiceItem.TaxInclusiveTotal - invoiceItem.TaxExclusiveTotal, roundingDecimal);
                invoiceItem.SubTotal = invoiceItem.TaxInclusiveTotal;
            }
        }

        private static void CalculateInvoiceItemsInclusiveGst(Invoice invoice, int taxRate, int roundingDecimal)
        {
            foreach (var item in invoice.InvoiceDetails)
            {
                InvoiceValidator.CalculateInvoiceItemInclusiveGst(item, taxRate, roundingDecimal);
            }

            InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
        }
        private static List<InvoiceDetail> CalculateInvoiceItemsInclusiveGstWithClone(List<InvoiceDetail> invoiceItems, int taxRate, int roundingDecimal)
        {
            List<InvoiceDetail> newInvoiceItems = new List<InvoiceDetail>();

            foreach (var item in invoiceItems)
            {
                InvoiceValidator.CalculateInvoiceItemInclusiveGst(item, taxRate, roundingDecimal);
                newInvoiceItems.Add(item);
            }

            return newInvoiceItems;
        }
        private static void CalculateInvoiceItemInclusiveGst(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            bool hasGst = invoiceItem.TaxBasisAmount != 0 ? true : false;
            invoiceItem.TaxExclusiveUnitPrice = hasGst ? MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice / TaxHelper.GetMultiply(taxRate), roundingDecimal) : invoiceItem.TaxExclusiveUnitPrice;
            invoiceItem.TaxExclusiveTotal = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * invoiceItem.Quantity, roundingDecimal);
            invoiceItem.TaxInclusiveUnitPrice = hasGst ? MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), roundingDecimal) : invoiceItem.TaxExclusiveUnitPrice;
            invoiceItem.TaxInclusiveTotal = hasGst ? MathHelper.Round(invoiceItem.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), roundingDecimal) : invoiceItem.TaxExclusiveTotal;

            if (invoiceItem.DiscountPercentage > 0)
            {
                double subtotal = invoiceItem.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (invoiceItem.DiscountPercentage / 100)), roundingDecimal);
                invoiceItem.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                invoiceItem.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            }
            else
            {
                invoiceItem.TaxBasisAmount = MathHelper.Round(invoiceItem.TaxInclusiveTotal - invoiceItem.TaxExclusiveTotal, roundingDecimal);
                invoiceItem.SubTotal = invoiceItem.TaxInclusiveTotal;
            }
        }

        private static void RemoveInvoiceItemsGst(Invoice invoice, int taxRate, int roundingDecimal)
        {
            foreach (var item in invoice.InvoiceDetails)
            {
                InvoiceValidator.RemoveInvoiceItemGst(item, taxRate, roundingDecimal);
            }

            InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
        }
        private static List<InvoiceDetail> RemoveInvoiceItemsGstWithClone(List<InvoiceDetail> invoiceItems, int taxRate, int roundingDecimal)
        {
            List<InvoiceDetail> newInvoiceItems = new List<InvoiceDetail>();

            foreach (var item in invoiceItems)
            {
                InvoiceValidator.RemoveInvoiceItemGst(item, taxRate, roundingDecimal);
                newInvoiceItems.Add(item);
            }

            return newInvoiceItems;
        }
        private static void RemoveInvoiceItemGst(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            invoiceItem.TaxInclusiveUnitPrice = invoiceItem.TaxExclusiveUnitPrice;
            invoiceItem.TaxInclusiveTotal = invoiceItem.TaxExclusiveTotal;
            invoiceItem.TaxBasisAmount = 0;

            double subtotal = invoiceItem.TaxExclusiveTotal;
            if (invoiceItem.DiscountPercentage > 0)
            {
                subtotal = MathHelper.Round(subtotal * (1 - (invoiceItem.DiscountPercentage / 100)), roundingDecimal);
            }

            invoiceItem.SubTotal = subtotal;
        }

        private static void CalculateInvoiceItemsWet(Invoice invoice, int taxRate, int roundingDecimal)
        {
            foreach (var item in invoice.InvoiceDetails)
            {
                InvoiceValidator.CalculateInvoiceItemWet(item, taxRate, roundingDecimal);
            }

            InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
        }
        private static List<InvoiceDetail> CalculateInvoiceItemsWetWithClone(List<InvoiceDetail> invoiceItems, int taxRate, int roundingDecimal)
        {
            List<InvoiceDetail> newInvoiceItems = new List<InvoiceDetail>();

            foreach (var item in invoiceItems)
            {
                InvoiceValidator.CalculateInvoiceItemWet(item, taxRate, roundingDecimal);
                newInvoiceItems.Add(item);
            }

            return newInvoiceItems;
        }
        private static void CalculateInvoiceItemWet(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            invoiceItem.TaxExclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, roundingDecimal);
            invoiceItem.TaxExclusiveTotal = MathHelper.Round(invoiceItem.Quantity * invoiceItem.TaxExclusiveUnitPrice, roundingDecimal);

            invoiceItem.TaxInclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            invoiceItem.TaxInclusiveTotal = MathHelper.Round(invoiceItem.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);

            if (invoiceItem.DiscountPercentage > 0)
            {
                double subtotal = invoiceItem.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (invoiceItem.DiscountPercentage / 100)), roundingDecimal);
                invoiceItem.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                invoiceItem.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            }
            else
            {
                invoiceItem.TaxBasisAmount = MathHelper.Round(invoiceItem.TaxInclusiveTotal - invoiceItem.TaxExclusiveTotal, roundingDecimal);
                invoiceItem.SubTotal = invoiceItem.TaxInclusiveTotal;
            }
        }

        private static void RemoveInvoiceItemWet(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            invoiceItem.TaxExclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice / ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, roundingDecimal);
            invoiceItem.TaxExclusiveTotal = MathHelper.Round(invoiceItem.Quantity * invoiceItem.TaxExclusiveUnitPrice, roundingDecimal);

            invoiceItem.TaxInclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            invoiceItem.TaxInclusiveTotal = MathHelper.Round(invoiceItem.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);

            if (invoiceItem.DiscountPercentage > 0)
            {
                double subtotal = invoiceItem.TaxExclusiveTotal;
                subtotal = MathHelper.Round(subtotal * (1 - (invoiceItem.DiscountPercentage / 100)), roundingDecimal);
                invoiceItem.TaxBasisAmount = MathHelper.Round(subtotal * TaxHelper.GetPercentage(taxRate), roundingDecimal);
                invoiceItem.SubTotal = MathHelper.Round(subtotal * TaxHelper.GetMultiply(taxRate), roundingDecimal);
            }
            else
            {
                invoiceItem.TaxBasisAmount = MathHelper.Round(invoiceItem.TaxInclusiveTotal - invoiceItem.TaxExclusiveTotal, roundingDecimal);
                invoiceItem.SubTotal = invoiceItem.TaxInclusiveTotal;
            }
        }

        private static void CalculateInvoiceItemsNoGst(Invoice invoice, int taxRate, int roundingDecimal)
        {
            foreach (var item in invoice.InvoiceDetails)
            {
                InvoiceValidator.CalculateInvoiceItemNoGst(item, taxRate, roundingDecimal);
            }

            InvoiceValidator.AdjustInvoiceSummary(invoice, roundingDecimal);
        }
        private static List<InvoiceDetail> CalculateInvoiceItemsNoGstWithClone(List<InvoiceDetail> invoiceItems, int taxRate, int roundingDecimal)
        {
            List<InvoiceDetail> newInvoiceItems = new List<InvoiceDetail>();

            foreach (var item in invoiceItems)
            {
                InvoiceValidator.CalculateInvoiceItemNoGst(item, taxRate, roundingDecimal);
                newInvoiceItems.Add(item);
            }

            return newInvoiceItems;
        }
        private static void CalculateInvoiceItemNoGst(InvoiceDetail invoiceItem, int taxRate, int roundingDecimal)
        {
            invoiceItem.TaxBasisAmount = 0;
            invoiceItem.TaxExclusiveUnitPrice = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice, roundingDecimal);
            invoiceItem.TaxExclusiveTotal = MathHelper.Round(invoiceItem.TaxExclusiveUnitPrice * invoiceItem.Quantity, roundingDecimal);
            invoiceItem.TaxInclusiveUnitPrice = invoiceItem.TaxExclusiveUnitPrice;
            invoiceItem.TaxInclusiveTotal = invoiceItem.TaxExclusiveTotal;

            if (invoiceItem.DiscountPercentage > 0)
            {
                invoiceItem.SubTotal = MathHelper.Round(invoiceItem.TaxInclusiveTotal * invoiceItem.DiscountMultiply, roundingDecimal);
            }
            else
            {
                invoiceItem.SubTotal = invoiceItem.TaxInclusiveTotal;
            }
        }
    }
}
