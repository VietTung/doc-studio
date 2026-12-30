using DocumentExtraction.Domain.Shared.Helpers;
﻿using System.Text;
using NLog;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
namespace DocumentExtraction.Processing.Core
{
    /// <summary>
    /// Invoice Tax Exclusive
    /// Using LineTotal (= LineTotalTaxExclusive), UnitPrice (=UnitPriceTaxExclusive), Quantity as Sources of Truth; Recalculated the rest
    /// Standard equation:  
    ///                     UnitPrice (Inc) = UnitPrice (Exc) * (1 + TaxRate)
    ///                     Tax = Quantity * (UnitPrice (Inc) - UnitPrice(ex))
    ///                     LineTotal (Exc/Inc) = Quantity * UnitPrice (Exc/Inc)
    ///                     Subtotal = LineTotal (Exc) - Discount
    /// </summary>
    public class TaxExclusive : BaseLogicClass
    {
        private readonly Logger _logger;
        public TaxExclusive()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }

        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;

        /// <summary>
        /// Recalculates a tax-EXCLUSIVE invoice, treating the extracted Quantity and (tax-exclusive) UnitPrice
        /// as the sources of truth and re-deriving everything else. Per line item:
        ///  1. Resolve discount as both a percentage (for the line recalculation) and an amount (for the invoice total).
        ///  2. Establish the exclusive unit price: honour the unit-price tax basis - use UnitPrice directly when it is
        ///     exclusive, or back out GST (UnitPrice / (1 + TaxRate)) when the extraction marks it inclusive.
        ///  3. Detect GST via <see cref="BaseLogicClass.lineItemHasTax"/>, then cross-check by comparing
        ///     UnitPrice x Quantity x (1 - discount%) x taxMultiply against the extracted LineTotal within a
        ///     decimal-scaled margin; a tax-sized residual is interpreted as GST and flips hasTax on.
        ///  4. Apply special tax (e.g. WET) to the exclusive base where present, and derive the inclusive unit price
        ///     as exclusive x (1 + TaxRate).
        /// The stored figures are finally restated on a single Quantity x UnitPrice basis
        /// (LineTotalExclusive = UnitPriceExc x Qty, LineTotalInclusive = UnitPriceInc x Qty,
        /// Tax = (inclusive - exclusive) x (1 - discount%)) so the line's subtotal, tax and line total stay mutually
        /// consistent and reconcile with the invoice aggregation in <see cref="Finalize"/>. The extracted LineTotal is
        /// used only as a cross-check, never as a stored output.
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing Invoice Tax Exclusive");
            data.IsSubtotalTaxInclusive = false;
            SetCountryDefaults(data.CountryCode);
            InitializeDefaults(data, logBuilder, additionalParam, _logger);

            var extractedLineItems = data.LineItems;
            //data.TotalDiscount 
            double lineItemsDiscount = 0;
            foreach (var item in extractedLineItems)
            {
                string lineItemIndicator = string.Format("{0} {1}", item.ProductCode, item.Description).Trim();
                if (string.IsNullOrWhiteSpace(lineItemIndicator))
                {
                    int currIdx = extractedLineItems.IndexOf(item);
                    logBuilder.AppendWarning($"Line item #{currIdx+1} has no productCode or description");
                    item.ExcludeFromCalculations = true;
                    continue;
                }

                item.ExcludeFromCalculations = (item.Quantity == 0 && !data.IsAllowZeroQuantity) || (item.UnitPrice == 0 && !data.IsAllowZeroUnitPrice) || (item.LineTotal == 0 && !data.IsAllowZeroLineTotal);
                if (item.ExcludeFromCalculations)
                {
                    logBuilder.AppendWarning($"Line item {lineItemIndicator} missing quantity, line total or unit price");
                    continue;
                }

                try
                {
                    //Get discount as both percentage and amount
                    //Amount will be to be added in total discount, while discount percentage is for line item recalculation
                    double discount = GetDiscountAmount(data, item);
                    double discountPercentage = GetDiscountPercentage(data, item);

                    //May need further consideration to cross-check line-item tax indicator
                    bool hasTax = lineItemHasTax(item, out Exception? ex, out bool mismatch);
                    if (ex != null)
                    {
                        _logger.Warn($"Line item {lineItemIndicator} has issue detecting tax");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} has issue detecting tax");
                        hasTax = false;
                    }
                    item.ProductCode ??= string.Empty;
                    item.Description ??= string.Empty;
                    //Assigned extracted to recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;
                    //unit price - honor the unit-price tax basis (exclusive by default; inclusive => back out tax)
                    item.UnitPriceTaxExclusive = data.EffectiveLineItemUnitPriceTaxInclusive
                        ? (hasTax ? item.UnitPrice / GetTaxMultiply() : item.UnitPrice)
                        : item.UnitPrice;

                    //line total exc before discount and additional fees
                    item.LineTotalTaxExclusive = GetCalclulatedLineTotal(data, item);

                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);


                    item.UnitPriceTaxInclusive = hasTax ? item.UnitPriceTaxExclusive * GetTaxMultiply() : item.UnitPriceTaxExclusive;

                    //If lineItem has tax and mismatch indicator is true, is when unitPrice is tax exclusive but linetotal is tax inclusive
                    if (hasTax && mismatch && item.HasSpecialTax != true)
                    {
                        item.LineTotalTaxInclusive = item.LineTotalTaxExclusive;
                        item.LineTotalTaxExclusive = item.LineTotalTaxExclusive / GetTaxMultiply();
                    }
                    //quantity
                    item.Quantity = item.Quantity;

                    if (mismatch && (item.Quantity == 0 || item.UnitPrice == 0))
                    {
                        logBuilder.AppendLine($"Line item {lineItemIndicator} is not accurate please refer to unit price - {item.UnitPrice} or quantity - {item.Quantity}");
                        item.ExcludeFromCalculations = true;
                        continue;
                    }

                    //price exclude tax
                    if (item.UnitPriceTaxExclusive == 0)
                    {
                        if (item.Quantity != 0)
                        {
                            item.UnitPriceTaxExclusive = item.LineTotalTaxExclusive / item.Quantity;
                        }
                        else
                        {
                            item.UnitPriceTaxExclusive = item.LineTotalTaxExclusive;
                        }

                    }
                    //Compare with subtotal -> taxInclusive total
                    double calculatedLineTotal = item.UnitPriceTaxExclusive * item.Quantity * (1 - discountPercentage / 100) * GetTaxMultiply(item);
                    //If the difference > margin of error, assume due to tax
                    if (!hasTax && Math.Abs(calculatedLineTotal - item.LineTotal) <= Math.Pow(0.1, data.DecimalPoint - 1) * 5)
                    {
                        item.LineTotalTaxInclusive = item.LineTotalTaxExclusive;
                        item.UnitPriceTaxInclusive = item.UnitPriceTaxExclusive;
                    }
                    else
                    {
                        item.LineTotalTaxInclusive = item.LineTotalTaxExclusive * GetTaxMultiply();
                        item.UnitPriceTaxInclusive = item.UnitPriceTaxExclusive * GetTaxMultiply();
                        hasTax = true;
                    }
                    //(Q1) Put the stored subtotals, tax and line total on a single basis (Quantity x UnitPrice) -
                    //the same basis Finalize aggregates from - so TotalTax reconciles with (TotalAmount - SubTotal)
                    //by construction. The extracted LineTotal is used only as a cross-check (hasTax detection above).
                    item.LineTotalTaxExclusive = item.UnitPriceTaxExclusive * item.Quantity;
                    item.LineTotalTaxInclusive = item.UnitPriceTaxInclusive * item.Quantity;
                    item.Tax = hasTax ? (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * (1 - discountPercentage / 100) : 0;
                    item.LineTotal = GetRounding(calculatedLineTotal, data.DecimalPoint, MidpointRounding.AwayFromZero);
                    if (!IsLineItemAccurate(item, out double variance))
                    {
                        //Attempt to recalculate line item
                        //AdjustLineItem(item, hasTax, false, data.IsDiscountIncludeAdditionalFee, data.IsTaxAfterDiscount);
                        //Log warning

                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate - variance {variance}");
                    }

                    //Added recalulcated discount + tax to invoice data
                    //data.TotalDiscount += discount;
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Error handling line item: {lineItemIndicator}");
                    logBuilder.AppendError($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            //if (lineItemsDiscount != 0.0)
            //{
            //    data.TotalDiscount = lineItemsDiscount;
            //}
            //Handling discount
            //HandleInvoiceDiscount(data, lineItemsDiscount);
            return data;
        }

        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            return base.Finalize(data, logBuilder, additionalParam);
        }
    }
}
