using System.Globalization;
using System.Text.Json;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Assignment-based counterpart to <see cref="InvoiceMapper"/>
    /// It flattens the invoice JSON to a column dictionary
    /// (<see cref="JsonColumnFlattener"/>), resolves a deterministic one-to-one column→field assignment
    /// (<see cref="ColumnAssigner"/> over the supplier-aware <see cref="FieldSpecSetBuilder"/> set), then dispatches
    /// each winning pairing to the same domain coercions the greedy mapper used. Line items are delegated to
    /// <see cref="AssignmentLineItemMapper"/>.
    ///
    /// Traversal parity with the greedy walk:
    ///  - detail container objects (invoice/supplier/payment details) are recursed by the flattener, so nested summary
    ///    scalars are assigned too; the container fields themselves are excluded from assignment (they are structural);
    ///  - array-shaped summary fields (ABN lists, per-fee and per-tax object arrays) are applied by a pre-pass, since a
    ///    one-to-one assignment cannot model accumulation;
    ///  - a "memo" column and any unassigned numeric column reproduce the greedy else-branch (memo → Memo, numeric →
    ///    AdditionalDetails).
    ///
    /// Known, intended parity divergences (measured by the replay harness):
    ///  - match looseness: the greedy walk matched a column only when its normalised name EXACTLY equalled a keyword
    ///    (List.Contains); the assigner uses ColumnMatcher (exact &gt; contains &gt; opt-in fuzzy), so it maps headers
    ///    the greedy walk left unmapped (e.g. "total_amount_aud" → TotalAmount). This is the intended improvement;
    ///  - value-validation gating leaves a pattern-failing column unmapped where the greedy walk mapped it;
    ///  - one-to-one assignment sends a losing collided column to the numeric AdditionalDetails fallback instead of
    ///    overwriting the field;
    ///  - AdditionalDetails ordering follows assignment order, not raw JSON order.
    /// </summary>
    public sealed class AssignmentInvoiceMapper
    {
        private static readonly HashSet<string> ContainerFieldNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "InvoiceDetails", "SupplierDetails", "PaymentDetails"
        };

        private readonly Invoice _invoice = new();
        private readonly CultureInfo? _culture;

        /// <param name="culture">The document's region, for the order of its dates.</param>
        public AssignmentInvoiceMapper(CultureInfo? culture = null) => _culture = culture;

        public static Invoice From(string jsonString, bool enableFuzzy = false, LogHelper? log = null)
            => From(jsonString, Array.Empty<SupplierFieldMapper>(), enableFuzzy, log);

        public static Invoice From(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, bool enableFuzzy = false, LogHelper? log = null, CultureInfo? culture = null)
            => new AssignmentInvoiceMapper(culture).Map(jsonString, supplierFieldMappers, enableFuzzy, log);

        /// <param name="log">
        /// Optional match-report sink. When supplied, the summary and per-line column→field grades (match strength,
        /// score, value confidence, matched keyword) are logged at info level (contested collisions as warnings) and
        /// the rendered report is appended to <see cref="Invoice.Memo"/>. Intended for standalone/test visibility of
        /// the 0→3 mapping — pass a fresh <see cref="LogHelper"/> so Memo carries exactly this report. Null = no
        /// logging and Memo is untouched (zero overhead). When wired into the live pipeline (Phase 4), the caller
        /// owns Memo and can pass its shared processing log for the report content.
        /// </param>
        public Invoice Map(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, bool enableFuzzy = false, LogHelper? log = null)
        {
            var supplierMappers = supplierFieldMappers as IReadOnlyList<SupplierFieldMapper> ?? supplierFieldMappers.ToList();

            FlattenedJson flat = JsonColumnFlattener.Flatten(jsonString);
            IReadOnlyList<FieldSpec> summaryFields = FieldSpecSetBuilder.BuildSummaryFields(supplierMappers);

            // The one-to-one assignment runs over value-bearing fields only; the detail containers are structural
            // (already consumed by the flattener's recursion) and the array-shaped fields are handled by the pre-pass.
            var assignFields = summaryFields.Where(f => !ContainerFieldNames.Contains(f.Name)).ToList();
            AssignmentResult assignment = ColumnAssigner.Assign(flat.Columns, assignFields, enableFuzzy);

            foreach (ColumnFieldAssignment a in assignment.Assignments)
            {
                ApplyField(a.Field.Name, a.Column, flat.Columns[a.Column]);
            }

            ApplyArrayPrePass(flat.ArrayColumns, summaryFields);
            ApplyUnassigned(assignment.UnassignedColumns, flat.Columns);

            if (log != null)
            {
                using (log.BeginScope("Invoice summary column->field mapping"))
                {
                    MappingMatchLog.Write(log, assignment);
                }
            }

            _invoice.LineItems = MapLineItems(jsonString, supplierMappers, enableFuzzy, log);
            if (string.IsNullOrEmpty(_invoice.SupplierABN))
            {
                _invoice.SupplierABN = _invoice.Abns.FirstOrDefault() ?? string.Empty;
            }

            if (log != null)
            {
                string report = log.ToString();
                _invoice.Memo = string.IsNullOrEmpty(_invoice.Memo) ? report : _invoice.Memo + Environment.NewLine + report;
            }
            return _invoice;
        }

        private void ApplyField(string fieldName, string column, string? rawValue)
        {
            switch (fieldName)
            {
                case "InvoiceDate": ApplyInvoiceDate(rawValue); break;
                case "DueDate": ApplyDueDate(rawValue); break;
                case "InvoiceNumber": _invoice.InvoiceNumber = rawValue ?? string.Empty; break;
                case "SupplierAbn": ApplyScalarAbn(rawValue); break;
                case "SupplierName": _invoice.SupplierName = rawValue; break;
                case "SupplierAddress": _invoice.DeliverTo = rawValue; break;
                case "TotalAmount": SetDecimal(rawValue, v => _invoice.TotalAmount = v); break;
                case "SubTotal": SetDecimal(rawValue, v => _invoice.SubTotal = v); break;
                case "Freight": SetDecimal(rawValue, v => _invoice.Freight = v); break;
                case "AdditionalFees": ApplyScalarAdditionalFee(column, rawValue); break;
                case "DocumentType": ApplyDocType(rawValue); break;
                case "ReferenceNumber": _invoice.ReferenceNumber = rawValue; break;
                case "OrderReferenceNumber": _invoice.OrderReferenceNumber = rawValue; break;
                case "Bsb": _invoice.BSB = rawValue; break;
                case "AccountNumber": _invoice.BankAccount = rawValue; break;
                case "TotalDiscount": SetDecimal(rawValue, v => _invoice.TotalDiscount = v); break;
                case "TotalTax": SetDecimal(rawValue, v => _invoice.TotalTax = v); break;
                case "StampDuty": SetDecimal(rawValue, v => _invoice.StampDuty = v); break;
                case "Credit": SetDecimal(rawValue, v => _invoice.Credit = v); break;
                // InvoiceSpecialTax: mapping is commented out in the greedy mapper (no special-tax column yet) — no-op.
                case "InvoiceSpecialTax": break;
            }
        }

        // --- array-shaped summary fields: applied by a pre-pass because one-to-one assignment can't model accumulation
        private void ApplyArrayPrePass(IReadOnlyList<KeyValuePair<string, JsonElement>> arrayColumns, IReadOnlyList<FieldSpec> summaryFields)
        {
            var abnKeywords = ByName(summaryFields, "SupplierAbn").Keywords;
            var additionalFeeKeywords = ByName(summaryFields, "AdditionalFees").Keywords;
            var taxKeywords = ByName(summaryFields, "TotalTax").Keywords;

            foreach (var entry in arrayColumns)
            {
                string name = entry.Key;
                JsonElement array = entry.Value;
                if (array.ValueKind != JsonValueKind.Array) continue;

                if (name == "abn" || abnKeywords.Contains(name))
                {
                    foreach (JsonElement abnElement in array.EnumerateArray())
                    {
                        if (abnElement.ValueKind == JsonValueKind.String)
                        {
                            string abn = RemoveSpecialCharacters(abnElement.GetString() ?? string.Empty);
                            if (!string.IsNullOrEmpty(abn)) _invoice.Abns.Add(abn);
                        }
                    }
                }

                if (additionalFeeKeywords.Contains(name))
                {
                    foreach (JsonElement feeItem in array.EnumerateArray())
                    {
                        if (feeItem.ValueKind != JsonValueKind.Object) continue;
                        foreach (JsonProperty property in feeItem.EnumerateObject())
                        {
                            // Reproduced verbatim from InvoiceMapper, INCLUDING its latent precedence quirk: `a + b`
                            // is a nullable decimal, so a null conversion makes the whole expression null and `?? 0.0`
                            // RESETS AdditionalFees to 0 rather than leaving it unchanged. Kept for parity; flagged for
                            // separate remediation.
                            _invoice.AdditionalFees = _invoice.AdditionalFees + ValueParser.ConvertToDecimal(property.Value.ToString()) ?? 0.0m;
                        }
                    }
                }

                if (taxKeywords.Contains(name))
                {
                    foreach (JsonElement taxItem in array.EnumerateArray())
                    {
                        if (taxItem.ValueKind != JsonValueKind.Object) continue;
                        foreach (JsonProperty property in taxItem.EnumerateObject())
                        {
                            FetchInvoiceTax(property.Value.ToString());
                            FetchStampDuty(property.Value.ToString());
                        }
                    }
                }
            }
        }

        // --- unassigned columns: reproduce the greedy else-branch (memo → Memo, numeric → AdditionalDetails)
        private void ApplyUnassigned(IReadOnlyList<string> unassignedColumns, IReadOnlyDictionary<string, string?> columns)
        {
            foreach (string column in unassignedColumns)
            {
                string? value = columns[column];
                if (column == "memo")
                {
                    _invoice.Memo = value;
                    continue;
                }
                if (!string.IsNullOrEmpty(value))
                {
                    double? converted = ValueParser.ConvertToDouble(value, ApplicationConstant.NUM_REGEX.ToList());
                    if (converted != null)
                    {
                        _invoice.AdditionalDetails.Add(new SectionDetail<double>(value, column, converted.Value));
                    }
                }
            }
        }

        private static List<LineItem> MapLineItems(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, bool enableFuzzy, LogHelper? log = null)
        {
            var lineItems = new List<LineItem>();
            using JsonDocument document = JsonDocument.Parse(jsonString);
            JsonElement root = document.RootElement;

            if ((root.TryGetProperty("items", out JsonElement itemsElement)
                    || root.TryGetProperty("line_items", out itemsElement)
                    || root.TryGetProperty("LineItems", out itemsElement))
                && itemsElement.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement itemElement in itemsElement.EnumerateArray())
                {
                    using (log?.BeginScope($"Line[{index}] column->field mapping"))
                    {
                        lineItems.Add(AssignmentLineItemMapper.From(itemElement.GetRawText(), supplierFieldMappers, enableFuzzy, log));
                    }
                    index++;
                }
            }
            return lineItems;
        }

        private void ApplyInvoiceDate(string? rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return;
            DateOnly convertedDate = TimezoneHelper.ConvertToDate(rawValue, _culture);
            _invoice.InvoiceDate = convertedDate != default ? convertedDate : DateOnly.MinValue;
        }

        private void ApplyDueDate(string? rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return;
            DateOnly convertedDate = TimezoneHelper.ConvertToDate(rawValue, _culture);
            // Only set on a successful parse; leaving it unset lets Invoice.DueDate fall back to InvoiceDate.
            if (convertedDate != default)
            {
                _invoice.DueDate = convertedDate;
            }
        }

        private void ApplyScalarAbn(string? rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return;
            string cleaned = RemoveSpecialCharacters(rawValue);
            _invoice.Abns.Add(cleaned);
            _invoice.SupplierABN = cleaned;
        }

        private void ApplyScalarAdditionalFee(string column, string? rawValue)
        {
            if (string.IsNullOrEmpty(rawValue)) return;
            decimal? converted = ValueParser.ConvertToDecimal(rawValue);
            if (converted != null)
            {
                _invoice.AdditionalFees += converted.Value;
                _invoice.AdditionalDetails.Add(new SectionDetail<double>(rawValue, column, (double)converted.Value));
            }
        }

        private void ApplyDocType(string? rawValue)
        {
            if (!string.IsNullOrEmpty(rawValue))
            {
                _invoice.DocType = rawValue.ToLower() switch
                {
                    "invoice" => DocumentType.Type.Invoice,
                    "creditnote" => DocumentType.Type.CreditNote,
                    "statement" => DocumentType.Type.Statement,
                    _ => DocumentType.Type.Invoice
                };
            }
            else
            {
                _invoice.DocType = DocumentType.Type.Invoice;
            }
        }

        private void FetchInvoiceTax(string? taxString)
        {
            if (string.IsNullOrEmpty(taxString)) return;
            decimal? converted = ValueParser.ConvertToDecimal(taxString);
            if (converted != null) _invoice.TotalTax = converted.Value;
        }

        private void FetchStampDuty(string? taxString)
        {
            if (string.IsNullOrEmpty(taxString)) return;
            decimal? converted = ValueParser.ConvertToDecimal(taxString);
            if (converted != null) _invoice.StampDuty = converted.Value;
        }

        private static void SetDecimal(string? rawValue, Action<decimal> set)
        {
            if (string.IsNullOrEmpty(rawValue)) return;
            decimal? converted = ValueParser.ConvertToDecimal(rawValue);
            if (converted != null) set(converted.Value);
        }

        private static FieldSpec ByName(IReadOnlyList<FieldSpec> fields, string name)
            => fields.First(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

        private static string RemoveSpecialCharacters(string input)
            => new string(input.Where(char.IsLetterOrDigit).ToArray());
    }
}
