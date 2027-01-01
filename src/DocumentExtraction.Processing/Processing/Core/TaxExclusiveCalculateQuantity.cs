using DocumentExtraction.Domain.Shared.Helpers;
﻿using System.Text;
using NLog;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;
namespace DocumentExtraction.Processing.Core
{
    /// <summary>
    /// Invoice Tax Exclusive
    /// Using LineTotal (TaxExclusive), UnitPrice (TaxExclusive), Discount as Sources of Truth; Recalculated Quantity and the rest
    /// </summary>
    public class TaxExclusiveCalculateQuantity : BaseLogicClass
    {
        private readonly Logger _logger;
        public TaxExclusiveCalculateQuantity()
        {
            _logger = LogManager.GetCurrentClassLogger();
        }
        //protected override  Dictionary<string, Type>? AdditionalParams { get; } = null;

        /// <summary>
        /// Recalculates a tax-EXCLUSIVE invoice where the extracted quantity is unreliable, so Quantity is the DERIVED
        /// value. Sources of truth are the (tax-exclusive) LineTotal, the (tax-exclusive) UnitPrice and the Discount;
        /// a line is skipped when either the line total or unit price is missing, since quantity cannot then be found.
        /// Per line item:
        ///  1. Resolve discount as both a percentage and an amount.
        ///  2. Compute the pre-discount exclusive subtotal (LineTotalTaxExclusive), reinterpreting an inclusive line
        ///     total as exclusive when unit price is exclusive but the total carries GST (hasTax + mismatch).
        ///  3. Establish the exclusive unit price, honouring its tax basis (back out GST when it is inclusive).
        ///  4. Derive Quantity = exclusive subtotal / exclusive unit price (rounded to the quantity precision).
        ///  5. Apply special tax (e.g. WET) and derive the inclusive unit price / line total plus
        ///     Tax = (inclusive - exclusive) x (1 - discount%).
        /// </summary>
        public override Invoice Execute(Invoice data, LogHelper logBuilder, Dictionary<string, string>? additionalParam = null)
        {
            _logger.Info("Executing Invoice Tax Exclusive Calculate Quantity");
            data.IsSubtotalTaxInclusive = false;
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

                    //Pre-discount exclusive subtotal (source of truth #1)
                    item.LineTotalTaxExclusive = GetCalclulatedLineTotal(data, item);
                    //If unit price is tax exclusive but the line total is tax inclusive, reinterpret accordingly.
                    //With no quantity printed the mismatch is only that, and tells nothing about the total's basis.
                    if (hasTax && mismatch && item.Quantity != 0)
                    {
                        item.LineTotalTaxInclusive = item.LineTotalTaxExclusive;
                        item.LineTotalTaxExclusive = item.LineTotalTaxExclusive / GetTaxMultiply();
                    }

                    //Unit price is a source of truth; honor its tax basis (exclusive by default; inclusive => back out tax)
                    item.UnitPriceTaxExclusive = data.EffectiveLineItemUnitPriceTaxInclusive
                        ? (hasTax ? item.UnitPrice / GetTaxMultiply() : item.UnitPrice)
                        : item.UnitPrice;

                    //Derive quantity = exclusive subtotal / exclusive unit price
                    item.Quantity = item.UnitPriceTaxExclusive == 0
                        ? 0
                        : GetRounding(item.LineTotalTaxExclusive / item.UnitPriceTaxExclusive, data.DecimalPointQuantity);

                    //SpecialTax (i.e WET) consideration
                    HandleSpecialTax(item, data.EffectiveLineItemUnitPriceTaxInclusive, data.IsDiscountAppliedBeforeTax, data.EffectiveLineItemUnitPriceSpecialTaxInclusive);

                    item.UnitPriceTaxInclusive = hasTax ? item.UnitPriceTaxExclusive * GetTaxMultiply() : item.UnitPriceTaxExclusive;
                    item.LineTotalTaxInclusive = hasTax ? item.LineTotalTaxExclusive * GetTaxMultiply() : item.LineTotalTaxExclusive;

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
                    logBuilder.AppendWarning($"Error handling line item: {lineItemIndicator} - {ex.Message}");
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
