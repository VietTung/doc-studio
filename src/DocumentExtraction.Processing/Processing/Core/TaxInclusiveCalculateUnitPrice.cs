using DocumentExtraction.Domain.Shared.Helpers;
﻿using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using NLog;
using System.Data;
using System.Text;

namespace DocumentExtraction.Processing.Core
{
    /// <summary>
    /// Invoice Tax Inclusive
    /// Using LineTotal (TaxInclusive), Quantity , Discount as Sources of Truth; Recalculated Unit Price (Tax Inc) and the rest
    /// </summary>
    public class TaxInclusiveCalculateUnitPrice : BaseLogicClass
    {
        private readonly Logger _logger;
        public TaxInclusiveCalculateUnitPrice()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }

        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;
        /// <summary>
        /// Recalculates a tax-INCLUSIVE invoice where the extracted unit price is unreliable, so UnitPrice is the
        /// DERIVED value. Sources of truth are the (tax-inclusive) LineTotal, the Quantity and the Discount; any
        /// per-line weight/volume is first folded into the quantity via <see cref="BaseLogicClass.ApplyWeightOrVolumeQuantity"/>.
        /// Per line item:
        ///  1. Resolve discount as both a percentage and an amount.
        ///  2. Compute the pre-discount inclusive subtotal (LineTotalTaxInclusive) from the extracted line total.
        ///  3. Derive UnitPriceTaxInclusive = inclusive subtotal / Quantity (falling back to the subtotal when quantity is 0).
        ///  4. Apply special tax (e.g. WET), then back out the exclusive unit price (inclusive / (1 + TaxRate)),
        ///     rebuild the exclusive line total as UnitPriceExc x Qty and set Tax = (inclusive - exclusive) x (1 - discount%).
        /// GST here is taken from the line's own <c>HasTax</c> flag (or <c>ApplyTaxToAllLineItems</c>) rather than the
        /// residual-based cross-check, since the unit price is not trusted as an independent input.
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            SetTaxRates(data);
            ApplyWeightOrVolumeQuantity(data, additionalParam);
            bool applyTaxToAllLineItems = ApplyTaxToAllLineItems(data);
            _logger.Info("Executing Invoice Tax Inclusive Calculate Unit Price");
            data.IsSubtotalTaxInclusive = true;
            //Initiate default param
            InitializeDefaults(data, logBuilder, additionalParam, _logger);

            var lineItems = data.LineItems;
            //data.TotalDiscount = 0;
            decimal lineItemsDiscount = 0;
            foreach (var item in lineItems)
            {
                string lineItemIndicator = string.Format("{0} {1}", item.ProductCode, item.Description).Trim();
                if (string.IsNullOrWhiteSpace(lineItemIndicator))
                {
                    item.ExcludeFromCalculations = true;
                    continue;
                }
                if (item.Quantity == 0 && item.LineTotal == 0)
                {
                    item.ExcludeFromCalculations = item.Quantity == 0 && !data.IsAllowZeroQuantity;
                    logBuilder.AppendWarning($"Line item {lineItemIndicator} has no quantity and line total");
                    continue;
                }
                try
                {
                    //Get discount as both percentage and amount
                    //Amount will be to be added in total discount, while discount percentage is for line item recalculation
                    decimal discount = GetDiscountAmount(data, item);
                    decimal discountPercentage = GetDiscountPercentage(data, item);
                    //Tax indicator; this logic trusts the extracted flag (does not infer from a residual),
                    //so an unknown (null) HasTax falls back only to a non-zero extracted Tax amount.
                    bool hasTax = ResolveHasTax(item) || applyTaxToAllLineItems;
                    //Assigned recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;
                    ////Assign default values from extraction
                    //Subtotal before discount
                    item.LineTotalTaxInclusive = GetCalclulatedLineTotal(data, item);
                    //Quantity
                    item.Quantity = item.Quantity;
                    //Unit Price
                    item.UnitPriceTaxInclusive = item.Quantity == 0 ? item.LineTotalTaxInclusive : item.LineTotalTaxInclusive / item.Quantity;
                    //item.UnitPrice = item.UnitPriceTaxInclusive;
                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);

                    //TaxExclusive calculation
                    item.UnitPriceTaxExclusive = hasTax ? item.UnitPriceTaxInclusive / GetTaxMultiply() : item.UnitPriceTaxInclusive;
                    item.LineTotalTaxExclusive = item.UnitPriceTaxExclusive * item.Quantity;


                    item.Tax = hasTax ? (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * (1 - discountPercentage / 100) : 0;
                    if (!IsLineItemAccurate(item, out decimal variance))
                    {
                        //Attempt to recalculate line item
                        //AdjustLineItem(item, hasTax, true, data.IsDiscountIncludeAdditionalFee, data.IsTaxAfterDiscount);
                        //Log warning
                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate - variance {variance:0.####}");
                    }
                    //Added recalulcated discount + tax to invoice data
                    //data.TotalDiscount += discount;
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Error handling line item {lineItemIndicator}");
                    logBuilder.AppendError($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            //if (lineItemsDiscount != 0 && )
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
