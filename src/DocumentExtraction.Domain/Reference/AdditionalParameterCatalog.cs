// ─────────────────────────────────────────────────────────────────────────────────────────────
// Developer guide — how processor logics + additional parameters work end-to-end (adding a param,
// adding a logic class, the OpenAPI → TypeScript codegen round-trip, and the gotchas):
//     docs/processor-logic-and-additional-params.md
// ─────────────────────────────────────────────────────────────────────────────────────────────
using System.Text.Json;
using static DocumentExtraction.Domain.Shared.Utilities.Library.ApplicationConstant;

namespace DocumentExtraction.Domain.Reference
{
    /// <summary>
    /// One additional-parameter definition for UI rendering: name, data type, default value, description,
    /// and (for container types — <see cref="DATATYPE.DICT"/> / <see cref="DATATYPE.DICT_LIST"/>) the nested
    /// child parameters that make up its value.
    /// </summary>
    public sealed class AdditionalParameterDescriptor
    {
        public required string ParameterName { get; init; }

        /// <summary>
        /// Explicit data-type override (see <see cref="DATATYPE"/>). When null, resolved from the code's
        /// <c>ApplicationConstant.ADDITIONAL_PARAM_TYPE</c> so the catalog never disagrees with
        /// <c>ConvertStringToType</c>. Set explicitly only for nested children (UI hints that are not in that map).
        /// </summary>
        public string? DataType { get; init; }

        public string? DefaultValue { get; init; }

        public string? Description { get; init; }

        public IReadOnlyList<AdditionalParameterDescriptor> Nested { get; init; } = [];

        /// <summary>The effective data-type name: the explicit override, else the code's declared type, else string.</summary>
        public string ResolvedDataType => DataType ?? GetAdditionalParameterType(ParameterName) ?? DATATYPE.STRING;
    }

    /// <summary>
    /// Built-in catalog of additional-parameter metadata (default value + description + nested structure) for
    /// UI rendering. Replaces the two SQL tables (<c>AdditionalParameter</c> + the core-processor link table) that
    /// the old <c>ProcessorAndParameterService.GetProcessorParameters</c> read from; the catalog is keyed to the
    /// code constants so it can enrich a processor's <c>AcceptedParameter()</c> result directly.
    ///
    /// Source: the seed rows of the deprecated <c>AdditionalParameter</c> table. Where that seed disagreed with the
    /// code, the code wins for <b>top-level</b> types (via <see cref="AdditionalParameterDescriptor.ResolvedDataType"/>).
    /// Known seed anomalies folded in: CSV "Regex" ⇒ <c>RegexReplace</c>; CSV "ApplyTaxToAddtionalFees" (typo) ⇒
    /// <c>ApplyTaxToAdditionalFees</c>; CSV BenchmarkValue "int" ⇒ code "double". Children keep the seed's own name/type.
    /// </summary>
    public static class AdditionalParameterCatalog
    {
        public static IReadOnlyList<AdditionalParameterDescriptor> All { get; } = BuildCatalog();

        public static IReadOnlyDictionary<string, AdditionalParameterDescriptor> ByName { get; } =
            All.ToDictionary(p => p.ParameterName, StringComparer.Ordinal);

        /// <summary>Metadata for a single parameter name, or null when the catalog has no entry for it.</summary>
        public static AdditionalParameterDescriptor? Get(string parameterName) => ByName.GetValueOrDefault(parameterName);

        /// <summary>
        /// Enrich a processor's accepted-parameter names (from <c>BaseLogicClass.AcceptedParameter()</c>) into
        /// ordered descriptors. Names with no catalog entry fall back to a bare descriptor (name + resolved type)
        /// so the endpoint still renders them, just without a default/description.
        /// </summary>
        public static IReadOnlyList<AdditionalParameterDescriptor> Describe(IEnumerable<string> parameterNames) =>
            parameterNames
                .Select(name => Get(name) ?? new AdditionalParameterDescriptor { ParameterName = name })
                .ToList();

        /// <summary>
        /// The default value a container parameter should present in the UI: for a nested parameter it is the JSON
        /// object of its children's composed defaults (wrapped in an array for <see cref="DATATYPE.DICT_LIST"/>),
        /// mirroring the old <c>OverwriteNestedDefaultValue</c>. For a leaf it is simply <see cref="AdditionalParameterDescriptor.DefaultValue"/>.
        /// </summary>
        public static string? ComposeDefaultValue(AdditionalParameterDescriptor descriptor)
        {
            if (descriptor.Nested.Count == 0)
            {
                return descriptor.DefaultValue;
            }

            var nested = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var child in descriptor.Nested)
            {
                nested[child.ParameterName] = ComposeDefaultValue(child);
            }

            string json = JsonSerializer.Serialize(nested);
            return descriptor.ResolvedDataType == DATATYPE.DICT_LIST ? $"[{json}]" : json;
        }

        private static List<AdditionalParameterDescriptor> BuildCatalog() =>
        [
            // ---- Rounding / decimals ---------------------------------------------------------------------------
            new() { ParameterName = ADDITIONAL_PARAMETER.INVOICE_DECIMAL_POINT, DefaultValue = "3", Description = "Number of decimal places for invoice total" },
            new() { ParameterName = ADDITIONAL_PARAMETER.QUANTITY_DECIMAL_POINT, DefaultValue = "3", Description = "Number of decimal places for quantity" },
            new() { ParameterName = ADDITIONAL_PARAMETER.UNIT_PRICE_DECIMAL, DefaultValue = "3", Description = "Number of decimal places for unit price" },
            new() { ParameterName = ADDITIONAL_PARAMETER.SUBTOTAL_ROUNDING, DefaultValue = "3", Description = "Number of decimal places for sub total" },
            new() { ParameterName = ADDITIONAL_PARAMETER.TAX_ROUNDING, DefaultValue = "3", Description = "Number of decimal places for tax total" },

            // ---- Freight / additional-fee tax types ------------------------------------------------------------
            new() { ParameterName = ADDITIONAL_PARAMETER.FREIGHT_TAX_TYPE, DefaultValue = "NoTax", Description = "Specify the tax type for freight if found" },
            new() { ParameterName = ADDITIONAL_PARAMETER.ADDITIONAL_FEE_TAX_TYPE, DefaultValue = "NoTax", Description = "Specify the tax type for additional fee if found" },

            // ---- Condition (nested) ----------------------------------------------------------------------------
            new()
            {
                ParameterName = ADDITIONAL_PARAMETER.CONDITION,
                DefaultValue = "ProductCode_EQUAL_ItemCode1",
                Description = "Condition to perform processor operation under format <Section>_<ConditionOperation>_<ConditionValue>",
                Nested =
                [
                    new() { ParameterName = ADDITIONAL_PARAMETER.SECTION, DataType = DATATYPE.STRING, DefaultValue = "ProductCode", Description = "Field name section to apply condition operation" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.CONDITION_VALUE, DataType = DATATYPE.STRING, DefaultValue = "EQUAL", Description = "Condition value to compare in operation" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.CONDITION_OPERATOR, DataType = DATATYPE.STRING, DefaultValue = "EQUAL", Description = "Operation condition when analysing extracted and condition value (i.e EQUAL, GREATER_THAN, LESS_THAN, etc.)" },
                ],
            },

            // ---- RegexReplace (nested list) — CSV top-level name was "Regex" ------------------------------------
            new()
            {
                ParameterName = ADDITIONAL_PARAMETER.REGEX,
                DefaultValue = "{\"RegexPattern\":\"<regex_pattern>\",\"IgnoreCase\":\"true\",\"IsRightToLeft\":\"true\",\"IsReplacingText\":\"true\",\"RegexReplace\":\"<new_value>\"}",
                Description = "Regex configuration",
                Nested =
                [
                    new() { ParameterName = ADDITIONAL_PARAMETER.REGEXPATTERN, DataType = DATATYPE.STRING, DefaultValue = "<regex_pattern>", Description = "Regex pattern to find matching string in extracted value" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.IGNORE_CASE, DataType = DATATYPE.BOOL, DefaultValue = "FALSE", Description = "Toggle true to find case-insensitive matching" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.RIGHT_TO_LEFT, DataType = DATATYPE.BOOL, DefaultValue = "TRUE", Description = "Flagged true if regex is right to left" },
                    // Seed name "IsReplacingText" diverges from const IS_REPLACING_VALUE ("IsReplacingValue"); kept as seeded.
                    new() { ParameterName = "IsReplacingText", DataType = DATATYPE.BOOL, DefaultValue = "FALSE", Description = "Flagged true if regex is replacing text in extracted value" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.REGEXREPLACE, DataType = DATATYPE.STRING, DefaultValue = "<replace_value>", Description = "Value to be replaced when matching found (only when replace value option is toggled; if leave as empty string, then matching will be removed)" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.SECTION, DataType = "lineItemSection", DefaultValue = "ProductCode, Description", Description = "Specified one field in line item where the regex should apply" },
                ],
            },

            new() { ParameterName = ADDITIONAL_PARAMETER.DEFAULT_QUANTITY, DefaultValue = "0", Description = "Quantity for line items printed without one (0 = leave them as they are)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_DISCOUNT_PERCENTAGE, DefaultValue = "TRUE", Description = "Flagged true if line item discounts are percentages even though no % is printed; a printed % always counts" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_DISCOUNT_IN_UNIT_PRICE, DefaultValue = "FALSE", Description = "Flagged true if extracted discount is included in unit price instead of subtotal" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_DISCOUNT_INCLUDE_ADDITIONAL_FEE, DefaultValue = "FALSE", Description = "Flagged true if extracted discount is included in additional fee" },
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_TAX_TO_ALL_ITEMS, DefaultValue = "FALSE", Description = "Flagged true if there is no tax indicator in line items, and it is certain that all line items are taxable" },
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_SPECIAL_TAX_TO_ALL_ITEMS, DefaultValue = "FALSE", Description = "Flagged true if there is no special tax indicator in line items, and it is certain that all line items have special tax (i.e WET)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_DISCOUNT_TO_ALL_ITEMS, DefaultValue = "0", Description = "Discount percentage for all line items (0 = none); used when the discount applies to every item but is not printed on the lines" },
            new() { ParameterName = ADDITIONAL_PARAMETER.TAX_INDICATOR, DefaultValue = "*", Description = "Character in Indicators field that specify taxable item(s) (i.e GST for AUS invoices)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.SPECIAL_TAX_INDICATOR, DefaultValue = "*", Description = "Character in Indicators field that specify item(s) with additional taxable cost (i.e WET for AUS invoices)" },

            // ---- DiscountIndicator (nested) --------------------------------------------------------------------
            new()
            {
                ParameterName = ADDITIONAL_PARAMETER.DISCOUNT_INDICATOR,
                DefaultValue = "{}",
                Description = "Indicators field key that specify item(s) with discount",
                Nested =
                [
                    new() { ParameterName = ADDITIONAL_PARAMETER.DISCOUNT_SYMBOL, DataType = DATATYPE.STRING, DefaultValue = "#", Description = "Character in Indicators field that specify discounted item(s)" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.DEFAULT_DISCOUNT_PER_ITEM, DataType = DATATYPE.DECIMAL, DefaultValue = "0", Description = "Discount percentage for the item(s) with the discount symbol (0 = leave them as printed)" },
                ],
            },

            new() { ParameterName = ADDITIONAL_PARAMETER.IS_CASE_BOTTLE, DefaultValue = "TRUE", Description = "Flagged true if the first value in quantity column is case and second value is bottle, and flagged false if vice versa)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.CASE_BOTTLE_SEPARATOR, DefaultValue = "/", Description = "Specify the symbol that separate case and bottle value (i.e if the text information in quantity column is \"12 / 0\", input \"/\")" },
            new() { ParameterName = ADDITIONAL_PARAMETER.BLACKLIST_ITEM, DefaultValue = "<item_A>,<item_B>", Description = "list of items that should not be part of operation" },
            new() { ParameterName = ADDITIONAL_PARAMETER.UNIT_AS_QTY, DefaultValue = "Doz=12", Description = "Specify what is the quantity size of certain unit in format <unit_value>=<quantity>" },
            new() { ParameterName = ADDITIONAL_PARAMETER.BENCHMARK_VALUE, DefaultValue = "12", Description = "Specify benchmark value for operation. (i.e if benchmark = 12, then only execute operation if extracted value found >= 12, and if benchmark = -12, then only execute operation if extracted value found <= 12" },
            new() { ParameterName = ADDITIONAL_PARAMETER.OPERATION, DefaultValue = "*", Description = "Specify the quantity conversion operation is splitting cases to bottles (*) or merging bottles to cases (/)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.SUPPLIER_NAME, DefaultValue = "<new_supplier_name>", Description = "Modified supplier name if condition match" },
            new() { ParameterName = ADDITIONAL_PARAMETER.SUPPLIER_ABN, DefaultValue = "<new_supplier_abn>", Description = "Modified supplier ABN if condition match" },

            // ---- AdditionalFeeAsLineItem (nested) --------------------------------------------------------------
            new()
            {
                ParameterName = ADDITIONAL_PARAMETER.ADDITIONAL_FEE_AS_LINE_ITEM,
                DefaultValue = "{}",
                Description = "Condition to perform processor operation under format <Section>_<ConditionOperation>_<ConditionValue>",
                Nested =
                [
                    new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_KEYWORDS, DataType = DATATYPE.STRING, DefaultValue = "service charges", Description = "Unique words or phrase indicating the line item is additional fee" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_TAX_TYPE, DataType = DATATYPE.TAX_TYPE, DefaultValue = "NoTax", Description = "Default discount value (in percentage) for item(s) with discount indicator" },
                ],
            },

            // ---- FreightAsLineItem (nested) --------------------------------------------------------------------
            new()
            {
                ParameterName = ADDITIONAL_PARAMETER.FREIGHT_AS_LINE_ITEM,
                DefaultValue = "{}",
                Description = "Condition to perform processor operation under format <Section>_<ConditionOperation>_<ConditionValue>",
                Nested =
                [
                    new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_KEYWORDS, DataType = DATATYPE.STRING, DefaultValue = "freight", Description = "Unique words or phrase indicating the line item is freight" },
                    new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_TAX_TYPE, DataType = DATATYPE.TAX_TYPE, DefaultValue = "NoTax", Description = "Default discount value (in percentage) for item(s) with discount indicator" },
                ],
            },

            // ---- Tax / discount / calculation flags ------------------------------------------------------------
            // Seed name "ApplyTaxToAddtionalFees" (typo) ⇒ const ApplyTaxToAdditionalFees.
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_TAX_TO_ADDITIONAL_FEES, DefaultValue = "FALSE", Description = "Flagged true if Additional fees has tax" },
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_TAX_TO_FREIGHT, DefaultValue = "FALSE", Description = "Flagged true if freight fees has tax" },
            new() { ParameterName = ADDITIONAL_PARAMETER.ADD_DISCOUNT_TO_UNITPRICE, DefaultValue = "FALSE", Description = "Flagged true if discount needs to be added to unit price or if there are two unit prices listed in line items" },
            new() { ParameterName = ADDITIONAL_PARAMETER.ADD_LINE_ITEM_ADDITIONAL_FEE_TO_UNIT_PRICE, DefaultValue = "FALSE", Description = "Flagged true if we need to add lineItem additional fees to unit price by dividing with quantity" },
            new() { ParameterName = ADDITIONAL_PARAMETER.FREIGHT_IN_LAST_LINE_ITEM, DefaultValue = "FALSE", Description = "Flagged as true when the last line item has freight" },
            new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_DISCOUNT_AS_FINAL_UNIT_PRICE, DefaultValue = "FALSE", Description = "Flagged as true when there is line item unit price with discounted amount" },
            new() { ParameterName = ADDITIONAL_PARAMETER.EXCLUDE_FROM_CALCULATION_IF_LINE_TOTAL_IS_ZERO, DefaultValue = "FALSE", Description = "Flagged true if line total is zero and that needs to be excluded from calculations" },
            new() { ParameterName = ADDITIONAL_PARAMETER.FETCH_DISCOUNT_PER_LINE_ITEM_USING_INVOICE_TOTAL_AND_DISCOUNT, DefaultValue = "FALSE", Description = "Flagged true when line total discounted amount and there is no discount in line items and has invoice discount" },
            new() { ParameterName = ADDITIONAL_PARAMETER.EXCLUDE_SPECIAL_TAX_IN_LINE_ITEMS, DefaultValue = "FALSE", Description = "Flagged true when special tax is already included in the unit price" },
            new() { ParameterName = ADDITIONAL_PARAMETER.CALCULATE_UNIT_PRICE_FROM_LINE_TOTAL_AND_QUANTITY, DefaultValue = "FALSE", Description = "Flagged true unit price is missing and can be calculated using line total and quantity" },
            new() { ParameterName = ADDITIONAL_PARAMETER.CALCULATE_QUANTITY_FROM_LINE_TOTAL_AND_UNIT_PRICE, DefaultValue = "FALSE", Description = "Flagged true quantity is missing or incorrect and can be calculated using line total and unit price" },
            new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL, DefaultValue = "FALSE", Description = "Flagged true when line items do not have quantity and unit price" },
            new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_WITH_JUST_LINE_TOTAL_AND_TAX_INCLUDED, DefaultValue = "FALSE", Description = "Flagged true when line items do not have quantity and unit price and tax is included in line total" },

            // ---- Line-item tax basis + price decimals (base logic — not in the legacy seed) ---------------------
            // Handled by BaseLogicClass.HandleAdditionalParam; accepted by every core processor via BaseAcceptedParameterKeys.
            new() { ParameterName = ADDITIONAL_PARAMETER.PRICE_DECIMAL_POINT, DefaultValue = "3", Description = "Number of decimal places applied together to unit price, tax and sub total" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_LINE_TOTAL_TAX_EXCLUSIVE, DefaultValue = "FALSE", Description = "Flagged true when the extracted line total is tax exclusive" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_TAX_INCLUSIVE, DefaultValue = "FALSE", Description = "Flagged true when the line item unit price is tax inclusive; overrides the sub total tax basis for the unit price" },
            new() { ParameterName = ADDITIONAL_PARAMETER.IS_LINE_ITEM_UNIT_PRICE_SPECIAL_TAX_INCLUSIVE, DefaultValue = "FALSE", Description = "Flagged true when the line item unit price already includes the special tax (i.e WET)" },

            // ---- Custom-processor params (not in the legacy seed) ----------------------------------------------
            // QuantityConversionByUnit (case<->bottle conversion): paired with BlacklistItems / UnitAsQty / BenchmarkValue / Operation.
            new() { ParameterName = ADDITIONAL_PARAMETER.WHITELIST_ITEM, DefaultValue = "<item_A>,<item_B>", Description = "List of items to explicitly include in the operation, with an optional custom conversion size (format <item>=<size>); counterpart to BlacklistItems" },
            new() { ParameterName = ADDITIONAL_PARAMETER.UNIT_SIZE_DEFAULT, DefaultValue = "12", Description = "Default conversion size used when the unit column is not matched via UnitAsQty (i.e assumed units per case)" },
            // LineItemsRegexReplace: the line-item field the regex applies to.
            new() { ParameterName = ADDITIONAL_PARAMETER.SECTION, DefaultValue = "Description", Description = "Line item field the regex should apply to (e.g. ProductCode, Description, Unit)" },
            // LineItemAsDiscount: treat matched line item(s) as a discount.
            new() { ParameterName = ADDITIONAL_PARAMETER.LINE_ITEM_INDICATOR, DefaultValue = "discount", Description = "Unique word(s) or phrase identifying which line item(s) to treat as discount (matched against product code / description)" },
            new() { ParameterName = ADDITIONAL_PARAMETER.APPLY_TO_PREV_ITEM, DefaultValue = "FALSE", Description = "Flagged true to apply the matched line item's amount as a discount to the previous line item, then remove the matched line" },
            new() { ParameterName = ADDITIONAL_PARAMETER.REMOVE_FROM_LINE_ITEM, DefaultValue = "FALSE", Description = "Flagged true to remove the matched line item and apply its amount as an invoice-level discount" },
        ];
    }
}
