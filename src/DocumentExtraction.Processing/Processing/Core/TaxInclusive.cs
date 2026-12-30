using DocumentExtraction.Domain.Shared.Helpers;
﻿using System.Text;
using NLog;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
namespace DocumentExtraction.Processing.Core
{
    public class TaxInclusive : BaseLogicClass
    {
        /// <summary>
        /// Invoice Tax Exclusive
        /// Using LineTotal (= LineTotalTaxInclusive), UnitPrice (=UnitPriceTaxInclusive, Quantity as Sources of Truth; Recalculated the rest
        /// Standard equation:  
        ///                     UnitPrice (Exc) = UnitPrice (Exc) / (1 + TaxRate)
        ///                     Tax = Quantity * (UnitPrice (Inc) - UnitPrice(ex))
        ///                     Subtotal (Exc) = Quantity * UnitPrice (Exc) - Discount (base)
        ///                     Subtotal (Inc) = Quantity * UnitPrice (Inc) - Discount (base)
        /// </summary>
        /// 
        private readonly Logger _logger;
        public TaxInclusive()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }
        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;
        /// <summary>
        /// Recalculates a tax-INCLUSIVE invoice, treating the extracted Quantity and (tax-inclusive) UnitPrice as the
        /// sources of truth and re-deriving everything else. It is intended for invoices whose unit price AND line
        /// total already carry GST. Per line item:
        ///  1. Resolve discount as both a percentage (for the line recalculation) and an amount (for the invoice total).
        ///  2. Establish the inclusive unit price: honour the unit-price tax basis - use UnitPrice directly when it is
        ///     inclusive, or add GST (UnitPrice x (1 + TaxRate)) when the extraction marks it exclusive.
        ///  3. Detect GST via <see cref="BaseLogicClass.lineItemHasTax"/> (or <c>ApplyTaxToAllLineItems</c>), apply
        ///     special tax (e.g. WET), then back out the exclusive unit price as inclusive / (1 + TaxRate).
        /// The stored figures are finally restated on a single Quantity x UnitPrice basis
        /// (LineTotalInclusive = UnitPriceInc x Qty, LineTotalExclusive = UnitPriceExc x Qty,
        /// Tax = (inclusive - exclusive) x (1 - discount%)) so the line's subtotal, tax and line total stay mutually
        /// consistent and reconcile with the invoice aggregation in <see cref="Finalize"/>. The extracted LineTotal is
        /// used only as a cross-check, never as a stored output.
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            // This should only be used when unit price is tax inclusive and line total is tax inclusive
            _logger.Info("Executing InvoiceTaxInclusive");
            data.IsSubtotalTaxInclusive = true;
            SetCountryDefaults(data.CountryCode);
            InitializeDefaults(data, logBuilder, additionalParam, _logger);

            var lineItems = data.LineItems;
            bool applyTaxToAllLineItems = ApplyTaxToAllLineItems(data);

            //data.TotalDiscount = 0;
            //data.TotalTax = 0;
            double lineItemsDiscount = 0;
            foreach (var item in lineItems)
            {
                string lineItemIndicator = string.Format("{0} {1}", item.ProductCode, item.Description).Trim();
                if (string.IsNullOrWhiteSpace(lineItemIndicator))
                {
                    int currIdx = lineItems.IndexOf(item);
                    logBuilder.AppendWarning($"Line item #{currIdx+1} has no productCode or description");
                    item.ExcludeFromCalculations = true;
                    continue;
                }

                item.ExcludeFromCalculations = (item.Quantity == 0 && !data.IsAllowZeroQuantity) || (item.UnitPrice == 0 && !data.IsAllowZeroUnitPrice) || (item.LineTotal == 0 && !data.IsAllowZeroLineTotal);
                if (item.ExcludeFromCalculations)
                {
                    logBuilder.AppendWarning($"Line item {lineItemIndicator} has missing quantity, line total or unit price");
                    continue;
                }
                try
                {
                    //Get discount as both percentage and amount
                    //Amount will be to be added in total discount, while discount percentage is for line item recalculation
                    double discount = GetDiscountAmount(data, item);
                    double discountPercentage = GetDiscountPercentage(data, item);
                    //May need further consideration to cross-check line-item tax indicator
                    bool hasTax = lineItemHasTax(item, out Exception? ex, out bool mismatch) || applyTaxToAllLineItems;

                    if (ex != null)
                    {
                        _logger.Warn($"Line item {lineItemIndicator} has issue detecting tax");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} has issue detecting tax");
                        hasTax = false;
                    }
                    // If all lineItems.Tax is 0, set hasTax to true

                    //Assigned extracted to recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;

                    //unit price - honor the unit-price tax basis (inclusive by default; exclusive => add tax)
                    item.UnitPriceTaxInclusive = data.EffectiveLineItemUnitPriceTaxInclusive
                        ? item.UnitPrice
                        : (hasTax ? item.UnitPrice * GetTaxMultiply() : item.UnitPrice);


                    //line total inc
                    item.LineTotalTaxInclusive = GetCalclulatedLineTotal(data, item);

                    //quantity
                    item.Quantity = item.Quantity;

                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);

                    if (mismatch && (item.Quantity == 0 || item.UnitPrice == 0))
                    {
                        logBuilder.AppendLine($"Line item {lineItemIndicator} is not accurate please refer to unit price - {item.UnitPrice} or quantity - {item.Quantity}");
                        item.ExcludeFromCalculations = true;
                        continue;
                    }

                    //price exclude tax
                    item.UnitPriceTaxExclusive = hasTax ? item.UnitPriceTaxInclusive / GetTaxMultiply() : item.UnitPriceTaxInclusive;
                    if (item.UnitPriceTaxInclusive == 0)
                    {
                        if (item.Quantity != 0)
                        {
                            item.UnitPriceTaxInclusive = item.LineTotalTaxInclusive / item.Quantity;
                        }
                        else
                        {
                            item.UnitPriceTaxInclusive = item.LineTotalTaxInclusive;
                        }

                    }
                    //Compare with subtotal -> taxExclusive total
                    double calculatedLineTotalInc = item.UnitPriceTaxInclusive * item.Quantity * (1 - discountPercentage / 100);
                    if (!hasTax && Math.Abs(calculatedLineTotalInc - item.LineTotal) <= Math.Pow(0.1, data.DecimalPoint - 1) * 5)
                    {
                        item.LineTotalTaxExclusive = item.LineTotalTaxInclusive;
                        item.UnitPriceTaxExclusive = item.UnitPriceTaxInclusive;
                    }
                    else
                    {
                        item.LineTotalTaxExclusive = item.LineTotalTaxInclusive / GetTaxMultiply();
                        item.UnitPriceTaxExclusive = item.UnitPriceTaxInclusive / GetTaxMultiply();
                        hasTax = true;
                    }

                    //(Q1) Put the stored subtotals, tax and line total on a single basis (Quantity x UnitPrice) -
                    //the same basis Finalize aggregates from - so TotalTax reconciles with (TotalAmount - SubTotal)
                    //by construction. The extracted LineTotal is used only as a cross-check (hasTax detection above).
                    item.LineTotalTaxInclusive = item.UnitPriceTaxInclusive * item.Quantity;
                    item.LineTotalTaxExclusive = item.UnitPriceTaxExclusive * item.Quantity;
                    item.Tax = hasTax ? (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * (1 - discountPercentage / 100) : 0.0;
                    item.LineTotal = GetRounding(calculatedLineTotalInc, data.DecimalPoint, MidpointRounding.AwayFromZero);

                    if (!IsLineItemAccurate(item, out double variance))
                    {
                        //Attempt to recalculate line item
                        //AdjustLineItem(item, hasTax, true, data.IsDiscountIncludeAdditionalFee, data.IsTaxAfterDiscount);
                        //Log warning
                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate - variance  {variance}");
                    }
                    //Added recalulcated discount + tax to invoice data
                    //data.TotalDiscount += discount;
                    //data.TotalTax += item.Tax;
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    //log error
                    _logger.Error(ex, $"Error handling line item: {lineItemIndicator}");
                    logBuilder.AppendError($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            //if(lineItemsDiscount != 0)
            //{
            //    data.TotalDiscount = lineItemsDiscount;
            //}
            //HandleInvoiceDiscount(data, lineItemsDiscount);
            return data;
        }
        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            return base.Finalize(data, logBuilder, additionalParam);
        }
    }
}
