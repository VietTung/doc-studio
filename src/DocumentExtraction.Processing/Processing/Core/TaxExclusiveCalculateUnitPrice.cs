using DocumentExtraction.Domain.Shared.Helpers;
﻿using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using NLog;
using System.Text;

namespace DocumentExtraction.Processing.Core
{
    public class TaxExclusiveCalculateUnitPrice : BaseLogicClass
    {
        private readonly Logger _logger;
        public TaxExclusiveCalculateUnitPrice()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }

        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;
        /// <summary>
        /// Recalculates a tax-EXCLUSIVE invoice where the extracted unit price is unreliable, so UnitPrice is the
        /// DERIVED value. Sources of truth are the (tax-exclusive) LineTotal, the Quantity and the Discount; any
        /// per-line weight/volume is first folded into the quantity via <see cref="BaseLogicClass.ApplyWeightOrVolumeQuantity"/>.
        /// Per line item:
        ///  1. Resolve discount as both a percentage and an amount.
        ///  2. Compute the pre-discount exclusive subtotal (LineTotalTaxExclusive) from the extracted line total.
        ///  3. Derive UnitPriceTaxExclusive = exclusive subtotal / Quantity (falling back to the subtotal when quantity is 0).
        ///  4. Apply special tax (e.g. WET), then derive the inclusive unit price / line total using the line's tax
        ///     flag and Tax = (inclusive - exclusive) x (1 - discount%).
        /// GST here is taken from the line's own <c>HasTax</c> flag rather than the residual-based cross-check, since
        /// the unit price is not trusted as an independent input.
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing Invoice Tax Exclusive");
            SetTaxRates(data);
            ApplyWeightOrVolumeQuantity(data, additionalParam);
            data.IsSubtotalTaxInclusive = false;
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
                    bool hasTax = ResolveHasTax(item);
                    //Assigned recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;
                    ////Assign default values from extraction
                    //Subtotal before discount
                    item.LineTotalTaxExclusive = GetCalclulatedLineTotal(data, item);
                    ////If hasTax and also got mismatched, probably due to unit price is tax exclusive but total is tax inclusive
                    //if (hasTax && mismatch)
                    //{
                    //    item.LineTotalTaxInclusive = item.LineTotalTaxExclusive;
                    //    item.LineTotalTaxExclusive = Math.Round(item.LineTotalTaxExclusive / GetTaxMultiply();
                    //}

                    //Quantity
                    item.Quantity = item.Quantity;
                    //Unit Price
                    item.UnitPriceTaxExclusive = item.Quantity == 0 ? item.LineTotalTaxExclusive : item.LineTotalTaxExclusive / item.Quantity;
                    //item.UnitPrice = item.UnitPriceTaxExclusive;
                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);

                    //TaxInclusive calculation
                    item.UnitPriceTaxInclusive = hasTax ? item.UnitPriceTaxExclusive * GetTaxMultiply() : item.UnitPriceTaxExclusive;
                    item.LineTotalTaxInclusive = hasTax ? item.LineTotalTaxExclusive * GetTaxMultiply() : item.LineTotalTaxExclusive;

                    item.Tax = hasTax ? (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * (1 - discountPercentage / 100) : 0;
                    //Finding wet in additionalFee


                    if (!IsLineItemAccurate(item, out decimal variance))
                    {
                        //Attempt to recalculate line item
                        //AdjustLineItem(item, hasTax, false, data.IsDiscountIncludeAdditionalFee, data.IsTaxAfterDiscount);
                        //Log warning
                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate - variance  {variance:0.####}");
                    }
                    //Added discount and tax to total
                    data.TotalTax += hasTax ? item.Tax : 0;
                    //data.TotalDiscount += discount;
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Error handling line item {lineItemIndicator}");
                    logBuilder.AppendWarning($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            //if (lineItemsDiscount != 0)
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
