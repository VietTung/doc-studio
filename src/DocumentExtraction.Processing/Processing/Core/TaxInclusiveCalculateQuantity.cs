using DocumentExtraction.Domain.Shared.Helpers;
﻿using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using NLog;
using System.Text;

namespace DocumentExtraction.Processing.Core
{
    /// <summary>
    /// Invoice Tax Inclusive Calculate Qty
    /// Using LineTotal (TaxIncl), UnitPrice (TaxIncl), Discount as Sources of Truth; Recalculated Quantity and the rest
    /// Standard equation:  
    /// </summary>
    public class TaxInclusiveCalculateQuantity : BaseLogicClass
    {
        private readonly Logger _logger;
        public TaxInclusiveCalculateQuantity()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }

        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing Invoice Tax Inclusive Calculate Quantity");
            data.IsSubtotalTaxInclusive = true;
            InitializeDefaults(data, logBuilder, additionalParam, _logger);

            var lineItems = data.LineItems;
            decimal lineItemsDiscount = 0;
            foreach (var item in lineItems)
            {
                string lineItemIndicator = string.Format("{0} {1}", item.ProductCode, item.Description).Trim();
                if (string.IsNullOrWhiteSpace(lineItemIndicator))
                {
                    int currIdx = lineItems.IndexOf(item);
                    logBuilder.AppendWarning($"Line item #{currIdx + 1} has no productCode or description");
                    item.ExcludeFromCalculations = true;
                    continue;
                }
                // Quantity is the derived value here, so the line total and unit price are what must be present.
                if ((item.LineTotal == 0 && !data.IsAllowZeroLineTotal) || (item.UnitPrice == 0 && !data.IsAllowZeroUnitPrice))
                {
                    item.ExcludeFromCalculations = true;
                    logBuilder.AppendWarning($"Line item {lineItemIndicator} missing line total or unit price; cannot derive quantity");
                    continue;
                }

                try
                {
                    //Get discount as both percentage and amount
                    //Amount is added to the invoice discount, percentage drives the line-item recalculation
                    decimal discount = GetDiscountAmount(data, item);
                    decimal discountPercentage = GetDiscountPercentage(data, item);
                    //Tax indicator
                    bool hasTax = lineItemHasTax(item, out Exception? ex, out bool mismatch);
                    if (ex != null)
                    {
                        _logger.Warn($"Line item {lineItemIndicator} has issue detecting tax");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} has issue detecting tax");
                        hasTax = false;
                    }

                    //Assigned extracted to recalculated value
                    item.Discount = discountPercentage;
                    item.DiscountAmount = discount;

                    //Unit price is a source of truth; honor its tax basis (inclusive by default; exclusive => add tax)
                    item.UnitPriceTaxInclusive = data.EffectiveLineItemUnitPriceTaxInclusive
                        ? item.UnitPrice
                        : (hasTax ? item.UnitPrice * GetTaxMultiply() : item.UnitPrice);
                    //Pre-discount inclusive subtotal (source of truth #1)
                    item.LineTotalTaxInclusive = GetCalclulatedLineTotal(data, item);

                    //Derive quantity = inclusive subtotal / inclusive unit price
                    item.Quantity = item.UnitPriceTaxInclusive == 0
                        ? 0
                        : GetRounding(item.LineTotalTaxInclusive / item.UnitPriceTaxInclusive, data.DecimalPointQuantity);

                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);

                    //Exclusive figures derived symmetrically from the inclusive subtotal
                    item.UnitPriceTaxExclusive = hasTax ? item.UnitPriceTaxInclusive / GetTaxMultiply() : item.UnitPriceTaxInclusive;
                    item.LineTotalTaxExclusive = hasTax ? item.LineTotalTaxInclusive / GetTaxMultiply() : item.LineTotalTaxInclusive;

                    item.Tax = hasTax ? (item.LineTotalTaxInclusive - item.LineTotalTaxExclusive) * (1 - discountPercentage / 100) : 0;

                    if (!IsLineItemAccurate(item, out decimal variance))
                    {
                        _logger.Warn($"Line item {lineItemIndicator} might not be accurate");
                        logBuilder.AppendWarning($"Line item {lineItemIndicator} might not be accurate - variance {variance:0.####}");
                    }
                    lineItemsDiscount += item.DiscountAmount;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Error handling line item: {lineItemIndicator}");
                    logBuilder.AppendError($"Error handling line item: {lineItemIndicator} - {ex.Message}");
                }
            }
            //Discount reconciliation is handled centrally in Finalize (from item.DiscountAmount),
            //so it is intentionally not applied again here.
            return data;
        }
        public override Invoice Finalize(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            return base.Finalize(data, logBuilder, additionalParam);
        }
    }
}

