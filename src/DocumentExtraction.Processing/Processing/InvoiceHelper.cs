using DocumentExtraction.Regions;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Processing
{
    public static class InvoiceHelper
    {
        public static Invoice RoundWithExtractedTotal(Invoice invoice, decimal actualTotalAmount, decimal taxBeforeDiscount, int decimalPoint = ApplicationConstant.DEFAULT_ROUNDING)
        {
            if (invoice.CalculatedLinesTotal < 0 && invoice.TotalDiscount > 0)
                invoice.TotalDiscount *= -1;
            else if (invoice.CalculatedLinesTotal > 0 && invoice.TotalDiscount < 0)
                invoice.TotalDiscount *= -1;

            invoice.RoundingAmount = 0;
            invoice.TotalAmount = Math.Round(invoice.CalculatedLinesTotal - invoice.TotalDiscount - invoice.Credit + invoice.TaxInclusiveFreight + invoice.TaxInclusiveAdditionalFee + taxBeforeDiscount + invoice.StampDuty, decimalPoint);

            if (actualTotalAmount != invoice.TotalAmount)
            {
                invoice.RoundingAmount = Math.Round(actualTotalAmount - invoice.TotalAmount, decimalPoint);
                // Special case to handle negative rounding when discount is applied with quantity in decimals and discount amount is small
                if (invoice.RoundingAmount < 0.01m && invoice.RoundingAmount > -0.25m)
                {
                    invoice.RoundingAmount = Math.Abs(invoice.RoundingAmount);
                }
                invoice.TotalAmount = actualTotalAmount;
            }

            return invoice;
        }


        public static Invoice RoundWithExtractedTotalWithMinusTotalAmount(Invoice invoice, decimal actualTotalAmount)
        {
            if (actualTotalAmount == 0)
                actualTotalAmount = invoice.TotalAmount;

            if (actualTotalAmount == invoice.TotalAmount * -1)
                actualTotalAmount = invoice.TotalAmount;

            if (actualTotalAmount != invoice.TotalAmount)
            {
                invoice.RoundingAmount = Math.Round(actualTotalAmount - invoice.TotalAmount, 2);
            }

            if (invoice.RoundingAmount != 0)
            {
                invoice.TotalAmount = actualTotalAmount;
            }
            return invoice;
        }

        public static void CreditNoteCalculateFreight(this Invoice invoice, decimal actualTotalAmount, decimal taxPercentage = ApplicationConstant.DEFAULT_TAX_RATE.AUS_PERCENTAGE)
        {
            if (invoice == null || invoice.LineItems == null || invoice.LineItems.Count == 0) return;

            if (Math.Abs(actualTotalAmount) > Math.Abs(invoice.TotalAmount))
            {
                //exlusive tax
                if (invoice.TaxExclusiveFreight < 0) invoice.TaxExclusiveFreight *= -1;
                var TaxofFreight = Math.Round(invoice.TaxExclusiveFreight * taxPercentage, 2);

                if (invoice.TotalAmount < 0) actualTotalAmount *= -1;

                var diffValExc = actualTotalAmount - (TaxofFreight + invoice.TaxExclusiveFreight + invoice.TotalAmount);
                var diffValInc = actualTotalAmount - (invoice.TaxExclusiveFreight + invoice.TotalAmount);

                if (diffValExc >= -1 && diffValExc < 1)
                {
                    invoice.TotalTax += TaxofFreight;
                    invoice.TaxInclusiveFreight = TaxofFreight + invoice.TaxExclusiveFreight;
                    invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;
                }
                //inclusive tax
                else if (diffValInc >= -1 && diffValInc < 1)
                {
                    TaxofFreight = Math.Round(invoice.TaxExclusiveFreight * taxPercentage / (1 + taxPercentage), 2);
                    invoice.TotalTax += TaxofFreight;
                    invoice.TaxInclusiveFreight = invoice.TaxExclusiveFreight;
                    invoice.TaxExclusiveFreight = invoice.TaxExclusiveFreight - TaxofFreight;
                    invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;

                }
            }
            else if (!string.IsNullOrEmpty(invoice.SupplierName) && invoice.SupplierName.ToLower().Contains("pfd"))
            {
                invoice.TaxInclusiveFreight = Math.Round(invoice.TaxExclusiveFreight * (1 + taxPercentage), 2);
                invoice.TotalTax = Math.Round(invoice.TaxInclusiveFreight - invoice.TaxExclusiveFreight, 2);
                invoice.TotalAmount = invoice.TaxInclusiveFreight + invoice.TotalAmount;
            }
        }

        public static void CalculatePossibleGST(this Invoice invoice, decimal taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, int decimalPoint = ApplicationConstant.DEFAULT_ROUNDING)
        {
            if (invoice == null || invoice.LineItems == null || invoice.LineItems.Count == 0 || invoice.TotalTax == 0) return;

            List<LineItem> LineItemClone = invoice.LineItems.Select(x => x.Clone()).ToList();
            //temporarily calculate tax
            var tax = Math.Round((taxRate + 100) / 100, decimalPoint);
            foreach (var itemDetail in LineItemClone)
            {
                itemDetail.Tax = Math.Round(Math.Round(itemDetail.LineTotal * tax, decimalPoint) - itemDetail.LineTotal, decimalPoint);
            }

            // Adjusting total tax according to Frieght of the invoice
            decimal totalTaxAfterFreight = invoice.TotalTax;
            if (invoice.TaxExclusiveFreight != 0)
            {
                if (invoice.TaxExclusiveFreight == invoice.TaxInclusiveFreight)
                {
                    totalTaxAfterFreight = Math.Round(totalTaxAfterFreight - Math.Round(invoice.TaxExclusiveFreight * (taxRate / 100), decimalPoint), decimalPoint);
                }
                else
                {
                    totalTaxAfterFreight = Math.Round(totalTaxAfterFreight - invoice.TaxInclusiveFreight - invoice.TaxExclusiveFreight, decimalPoint);
                }
            }

            //combination all of tax and return the first result if found
            var foundTaxItem = SumRecursive(LineItemClone, totalTaxAfterFreight, new List<LineItem>());
            if (foundTaxItem != null)
            {
                foreach (var item in invoice.LineItems)
                {
                    var taxItem = foundTaxItem.Where(x => (x.ProductCode == item.ProductCode || x.Description == item.Description) &&
                                                            x.Quantity == item.Quantity && x.LineTotal == item.LineTotal).FirstOrDefault();

                    if (taxItem != null)
                    {
                        item.UnitPriceTaxExclusive = Math.Round(item.UnitPriceTaxExclusive * tax, decimalPoint);
                        item.LineTotalTaxInclusive = Math.Round(item.LineTotalTaxExclusive * tax, decimalPoint);
                        item.LineTotal = item.LineTotalTaxExclusive;
                        item.Tax = Math.Round(item.LineTotalTaxInclusive - item.LineTotalTaxExclusive, decimalPoint);

                        ///
                        /// require review; not consider whether Discount here is percentage or amount yet
                        ///
                        if (item.Discount > 0)
                        {
                            item.LineTotal = Math.Round(item.LineTotal - item.LineTotal * item.Discount / 100, decimalPoint);
                            item.Tax = Math.Round(item.Tax - item.Tax * item.Discount / 100, decimalPoint);
                        }

                    }
                }
            }
        }
        // GetDiscountAmount / GetDiscountPercentage moved to BaseLogicClass (country-aware tax multiply).

        public static void CalculateFreight(Invoice invoice, decimal actualTotalAmount
            , decimal taxPercentage = ApplicationConstant.DEFAULT_TAX_RATE.AUS_PERCENTAGE
            , int decimalPoint = ApplicationConstant.DEFAULT_ROUNDING
            , decimal diffThreshold = 1.0m)
        {
            if (invoice == null || invoice.LineItems == null || invoice.LineItems.Count == 0 || invoice.Freight == 0) return;

            decimal negativeDiffThreshold = diffThreshold * -1;

            if (Math.Abs(actualTotalAmount) > Math.Abs(invoice.TotalAmount))
            {
                //exlusive tax
                //var TaxofFreight = invoice.TaxExclusiveFreight * 0.1;
                invoice.TaxExclusiveFreight = invoice.Freight;
                var TaxofFreight = Math.Round(invoice.TaxExclusiveFreight * taxPercentage, decimalPoint);

                if (invoice.TotalAmount < 0) actualTotalAmount *= -1;

                // if totalAmount(after tax) + freight (undetermined) + TaxOfFreight ==  actualTotalAmount (after tax) => freight is tax exclusive
                // but if totalAmount(after tax) + freight (undetermined) ==  actualTotalAmount (after tax) => freight is tax inclusive 


                var diiferenceWithFreightTax = Math.Round(actualTotalAmount - (TaxofFreight + invoice.TaxExclusiveFreight + invoice.TotalAmount), decimalPoint);
                var diiferenceWithOutFreightTax = Math.Round(actualTotalAmount - (invoice.TaxExclusiveFreight + invoice.TotalAmount), decimalPoint);

                // look into this comapareDecPoint should this be global thing 
                var comparingDecPoint = decimalPoint - 1 >= 0 ? decimalPoint - 1 : 0;
                if (Math.Round(diiferenceWithFreightTax, comparingDecPoint) == 0)
                {
                    invoice.TotalTax += TaxofFreight;
                    invoice.TaxInclusiveFreight = Math.Round(TaxofFreight + invoice.TaxExclusiveFreight, decimalPoint);
                    invoice.TotalAmount = Math.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                }
                else if (Math.Round(diiferenceWithOutFreightTax, comparingDecPoint) == 0)
                {
                    //TaxofFreight = Math.Round(invoice.TaxExclusiveFreight * taxPercentage / (1 + taxPercentage), decimalPoint);

                    invoice.TaxInclusiveFreight = Math.Round(invoice.TaxExclusiveFreight, decimalPoint);
                    invoice.TaxExclusiveFreight = Math.Round(invoice.TaxInclusiveFreight - TaxofFreight, decimalPoint);
                    invoice.TotalAmount = Math.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                }
                else
                {
                    if (diiferenceWithFreightTax >= negativeDiffThreshold && diiferenceWithFreightTax < diffThreshold)
                    {
                        invoice.TotalTax += TaxofFreight;
                        invoice.TaxInclusiveFreight = Math.Round(TaxofFreight + invoice.TaxExclusiveFreight, decimalPoint);
                        invoice.TotalAmount = Math.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);
                    }
                    //inclusive tax
                    else if (diiferenceWithOutFreightTax >= negativeDiffThreshold && diiferenceWithOutFreightTax < diffThreshold)
                    {
                        //TaxofFreight = ((invoice.TaxExclusiveFreight * 0.1) / 1.1);
                        TaxofFreight = Math.Round(invoice.TaxExclusiveFreight * taxPercentage / (1 + taxPercentage), decimalPoint);

                        invoice.TotalTax += TaxofFreight;
                        invoice.TaxInclusiveFreight = Math.Round(invoice.TaxExclusiveFreight, decimalPoint);
                        invoice.TaxExclusiveFreight = Math.Round(invoice.TaxExclusiveFreight - TaxofFreight, decimalPoint);
                        invoice.TotalAmount = Math.Round(invoice.TaxInclusiveFreight + invoice.TotalAmount, decimalPoint);

                    }
                }
            }
        }

        /// <summary>True when there is a pack for the country: its own culture and tax rates.</summary>
        public static bool IsKnownCountry(string? countryCode) => RegionPackRegistry.TryGet(countryCode, out var pack) && pack != RegionPackRegistry.Universal;

        /// <summary>The country's standard rate on a day, and the rate of its excise (WET in Australia), 0 where there is none.</summary>
        /// <exception cref="InvalidCastException">There is no pack for the country.</exception>
        public static decimal GetCountryTaxRate(string countryCode, DateOnly date, out decimal exciseRate)
        {
            if (!IsKnownCountry(countryCode) || !RegionPackRegistry.TryGet(countryCode, out var pack))
                throw new InvalidCastException($"Cannot find correct Culture info for found country code {countryCode}");
            // A document without a date gets the rates of today.
            if (date == default) date = DateOnly.FromDateTime(DateTime.UtcNow);
            exciseRate = pack.ExciseRateOn(date);
            return pack.StandardRateOn(date);
        }
        private static List<LineItem>? SumRecursive(List<LineItem> LineItems, decimal target, List<LineItem> partial)
        {
            decimal s = 0;
            foreach (var x in partial)
            {
                s += x.Tax;
            }
            if (Math.Round(s, 2, MidpointRounding.AwayFromZero) == target)
            {
                return partial;
            }

            decimal average = (s + target) / 2;
            if (average != 0 && Math.Abs(Math.Round(s, 2, MidpointRounding.AwayFromZero) - target) / average * 100 <= 1)
            {
                return partial;
            }

            if (s >= target)
            {
                return null;
            }

            for (int i = 0; i < LineItems.Count; i++)
            {
                List<LineItem> remaining = new List<LineItem>();
                LineItem n = LineItems[i];
                for (int j = i + 1; j < LineItems.Count; j++) remaining.Add(LineItems[j]);

                List<LineItem> partial_rec = new List<LineItem>(partial);
                partial_rec.Add(n);
                var SumUpVal = SumRecursive(remaining, target, partial_rec);
                if (SumUpVal != null)
                {
                    return SumUpVal;
                }
            }

            return null;
        }

        // IsDiscountAppliedBeforeTax, GetTaxMultiply(bool) and GetDiscountMultiplyForPercentage moved to
        // BaseLogicClass. The old GetTaxMultiply(bool) hard-coded the AUS rate; the BaseLogicClass
        // equivalent is country-aware via the instance TaxRate.
    }
}
