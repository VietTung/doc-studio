using System.Globalization;
using System.Text.Json;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Anti-corruption layer for a whole invoice: converts an extraction JSON document into a domain
    /// <see cref="Invoice"/> using keyword sets plus the per-supplier <see cref="SupplierFieldMapper"/> overrides.
    /// All keyword lists, JSON walking (MapInvoice / MapInvoiceDetails) and value coercion live here so the domain
    /// <see cref="Invoice"/> carries only typed values and processing flags. Line items are delegated to
    /// <see cref="LineItemMapper"/>. Part of the mapping-layer separation (see docs/mapping-layer-separation.md).
    /// One mapper instance maps one invoice; the keyword lists are per-instance so a per-supplier clear/add does not
    /// leak across invoices.
    /// </summary>
    public class InvoiceMapper
    {
        private readonly Invoice _invoice = new();
        private readonly CultureInfo? _culture;

        /// <param name="culture">The document's region, for the order of its dates.</param>
        public InvoiceMapper(CultureInfo? culture = null) => _culture = culture;

        // Per-instance mutable copies sourced from the single-source-of-truth FieldSpecCatalog, so the per-supplier
        // clear/add below mutates only this instance's lists, never the shared catalogue.
        private readonly List<string> InvoiceDateNames = new(FieldSpecCatalog.Summary.InvoiceDate.Keywords);
        private readonly List<string> DueDateNames = new(FieldSpecCatalog.Summary.DueDate.Keywords);
        private readonly List<string> InvoiceNumberNames = new(FieldSpecCatalog.Summary.InvoiceNumber.Keywords);
        private readonly List<string> SuplierABNNames = new(FieldSpecCatalog.Summary.SupplierAbn.Keywords);
        private readonly List<string> SupplierNames = new(FieldSpecCatalog.Summary.SupplierName.Keywords);
        private readonly List<string> SupplierAddressNames = new(FieldSpecCatalog.Summary.SupplierAddress.Keywords);
        private readonly List<string> TotalNames = new(FieldSpecCatalog.Summary.Total.Keywords);
        private readonly List<string> SubTotalNames = new(FieldSpecCatalog.Summary.SubTotal.Keywords);
        private readonly List<string> DocumentTypeNames = new(FieldSpecCatalog.Summary.DocumentType.Keywords);
        private readonly List<string> FreightNames = new(FieldSpecCatalog.Summary.Freight.Keywords);
        private readonly List<string> AdditionalFeesNames = new(FieldSpecCatalog.Summary.AdditionalFees.Keywords);
        private readonly List<string> TotalDiscountNames = new(FieldSpecCatalog.Summary.TotalDiscount.Keywords);
        private readonly List<string> InvoiceDetailsNames = new(FieldSpecCatalog.Summary.InvoiceDetails.Keywords);
        private readonly List<string> SuplierDetailsNames = new(FieldSpecCatalog.Summary.SupplierDetails.Keywords);
        private readonly List<string> PaymentDetailsNames = new(FieldSpecCatalog.Summary.PaymentDetails.Keywords);
        private readonly List<string> BSBNames = new(FieldSpecCatalog.Summary.Bsb.Keywords);
        private readonly List<string> AccountNumberNames = new(FieldSpecCatalog.Summary.AccountNumber.Keywords);
        private readonly List<string> InvoiceTaxNames = new(FieldSpecCatalog.Summary.Tax.Keywords);
        private readonly List<string> CreditNames = new(FieldSpecCatalog.Summary.Credit.Keywords);
        private readonly List<string> ReferenceNumberNames = new(FieldSpecCatalog.Summary.ReferenceNumber.Keywords);
        private readonly List<string> OrderReferenceNumberNames = new(FieldSpecCatalog.Summary.OrderReferenceNumber.Keywords);
        private readonly List<string> InvoiceSpecialTaxNames = new(FieldSpecCatalog.Summary.SpecialTax.Keywords);
        private readonly List<string> StampDutyNames = new(FieldSpecCatalog.Summary.StampDuty.Keywords);

        /// <summary>Maps an extraction JSON document to a domain <see cref="Invoice"/> (no supplier overrides).</summary>
        public static Invoice From(string jsonString)
            => From(jsonString, Array.Empty<SupplierFieldMapper>());

        /// <summary>Maps an extraction JSON document to a domain <see cref="Invoice"/> using supplier overrides.</summary>
        public static Invoice From(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, CultureInfo? culture = null)
            => new InvoiceMapper(culture).Map(jsonString, supplierFieldMappers);

        public Invoice Map(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers)
        {
            if (supplierFieldMappers.Any())
            {
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.InvoiceNumber)))
                {
                    InvoiceNumberNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.SupplierName)))
                {
                    SupplierNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.SupplierAddress)))
                {
                    SupplierAddressNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.SubTotal)))
                {
                    SubTotalNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.Total)))
                {
                    TotalNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.InvoiceFreight)))
                {
                    FreightNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.InvoiceAdditionalFees)))
                {
                    AdditionalFeesNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.InvoiceDiscount)))
                {
                    TotalDiscountNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.BSB)))
                {
                    BSBNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.AccountNumber)))
                {
                    AccountNumberNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrWhiteSpace(m.InvoiceTax)))
                {
                    InvoiceTaxNames.Clear();
                }
                if (supplierFieldMappers.All(m => !string.IsNullOrEmpty(m.InvoiceSpecialTax)))
                {
                    InvoiceSpecialTaxNames.Clear();
                }

                foreach (var mapper in supplierFieldMappers)
                {
                    if (!string.IsNullOrWhiteSpace(mapper.InvoiceNumber))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceNumber, InvoiceNumberNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.SupplierName))
                    {
                        ValueParser.AddNamesToList(mapper.SupplierName, SupplierNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.SubTotal))
                    {
                        ValueParser.AddNamesToList(mapper.SubTotal, SubTotalNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.Total))
                    {
                        ValueParser.AddNamesToList(mapper.Total, TotalNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.InvoiceFreight))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceFreight, FreightNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.InvoiceAdditionalFees))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceAdditionalFees, AdditionalFeesNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.InvoiceDiscount))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceDiscount, TotalDiscountNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.BSB))
                    {
                        ValueParser.AddNamesToList(mapper.BSB, BSBNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.AccountNumber))
                    {
                        ValueParser.AddNamesToList(mapper.AccountNumber, AccountNumberNames);
                    }
                    if (!string.IsNullOrWhiteSpace(mapper.InvoiceTax))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceTax, InvoiceTaxNames);
                    }
                    if (!string.IsNullOrEmpty(mapper.InvoiceSpecialTax))
                    {
                        ValueParser.AddNamesToList(mapper.InvoiceSpecialTax, InvoiceSpecialTaxNames);
                    }
                }
            }

            MapInvoice(jsonString);
            _invoice.LineItems = GetLineItemsFormJsonString(jsonString, supplierFieldMappers);
            if (string.IsNullOrEmpty(_invoice.SupplierABN))
            {
                _invoice.SupplierABN = _invoice.Abns.FirstOrDefault() ?? string.Empty;
            }
            return _invoice;
        }

        private static List<LineItem> GetLineItemsFormJsonString(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers)
        {
            var lineItemsList = new List<LineItem>();

            using (JsonDocument document = JsonDocument.Parse(jsonString))
            {
                JsonElement root = document.RootElement;

                if ((root.TryGetProperty("items", out JsonElement itemsElement) || root.TryGetProperty("line_items", out itemsElement) || root.TryGetProperty("LineItems", out itemsElement)) && itemsElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement itemElement in itemsElement.EnumerateArray())
                    {
                        string itemJsonString = itemElement.GetRawText();
                        var lineItem = LineItemMapper.From(itemJsonString, supplierFieldMappers);
                        lineItemsList.Add(lineItem);
                    }
                }
            }

            return lineItemsList;
        }

        private static string RemoveSpecialCharacters(string input)
        {
            return new string(input.Where(c => char.IsLetterOrDigit(c)).ToArray());
        }

        private void MapInvoice(string jsonString)
        {
            using (JsonDocument document = JsonDocument.Parse(jsonString))
            {
                JsonElement root = document.RootElement;

                foreach (JsonProperty rootProperty in root.EnumerateObject())
                {
                    var rootPropertyName = JsonElementHelper.NewLineAndSpaceToUnderscore(rootProperty.Name);
                    if (rootProperty.Value.ValueKind == JsonValueKind.Array)
                    {
                        if ((rootPropertyName == "abn" || SuplierABNNames.Contains(rootPropertyName)))
                        {
                            foreach (JsonElement abnElement in rootProperty.Value.EnumerateArray())
                            {
                                if (abnElement.ValueKind == JsonValueKind.String)
                                {
                                    string abn = RemoveSpecialCharacters(abnElement.GetString() ?? string.Empty);
                                    if (!string.IsNullOrEmpty(abn))
                                    {
                                        _invoice.Abns.Add(abn);
                                    }
                                }
                            }
                        }
                        if (AdditionalFeesNames.Contains(rootPropertyName))
                        {
                            foreach (JsonElement additionalFeeItem in rootProperty.Value.EnumerateArray())
                            {
                                if (additionalFeeItem.ValueKind == JsonValueKind.Object)
                                {
                                    foreach (JsonProperty additionalFeeItemRootProperty in additionalFeeItem.EnumerateObject())
                                    {
                                        _invoice.AdditionalFees = _invoice.AdditionalFees + ValueParser.ConvertToDecimal(additionalFeeItemRootProperty.Value.ToString()) ?? 0.0m;
                                    }
                                }
                            }
                        }

                        if (InvoiceTaxNames.Contains(rootPropertyName))
                        {
                            foreach (JsonElement invoiceTaxItem in rootProperty.Value.EnumerateArray())
                            {
                                if (invoiceTaxItem.ValueKind == JsonValueKind.Object)
                                {
                                    foreach (JsonProperty invoiceTaxItemRootProperty in invoiceTaxItem.EnumerateObject())
                                    {
                                        FetchInvoiceTax(invoiceTaxItemRootProperty);
                                        FetchStampDuty(invoiceTaxItemRootProperty);
                                    }
                                }
                            }
                        }

                    }
                    else if (rootProperty.Value.ValueKind != JsonValueKind.Object && rootProperty.Value.ValueKind != JsonValueKind.Array)
                    {
                        MapInvoiceDetails(rootProperty, rootPropertyName);
                    }
                    else if (rootProperty.Value.ValueKind == JsonValueKind.Object)
                    {
                        var details = new List<string>();
                        details.AddRange(InvoiceDetailsNames);
                        details.AddRange(SuplierDetailsNames);
                        details.AddRange(PaymentDetailsNames);
                        if (details.Contains(rootPropertyName))
                        {
                            MapInvoice(rootProperty.Value.ToString());
                        }
                    }
                }
            }
        }

        private void MapInvoiceDetails(JsonProperty rootProperty, string rootPropertyName)
        {
            if (InvoiceDateNames.Contains(rootPropertyName))
            {
                var dateString = rootProperty.Value.GetString();
                if (!string.IsNullOrEmpty(dateString))
                {
                    var convertedDate = TimezoneHelper.ConvertToDate(dateString, _culture);
                    if (convertedDate != default)
                    {
                        _invoice.InvoiceDate = convertedDate;
                    }
                    else
                    {
                        _invoice.InvoiceDate = DateOnly.MinValue;
                    }
                }
            }
            else if (DueDateNames.Contains(rootPropertyName))
            {
                var dueDateString = rootProperty.Value.GetString();
                if (!string.IsNullOrEmpty(dueDateString))
                {
                    var convertedDueDate = TimezoneHelper.ConvertToDate(dueDateString, _culture);
                    // Only set on a successful parse; leaving it unset lets Invoice.DueDate fall back to InvoiceDate.
                    if (convertedDueDate != default)
                    {
                        _invoice.DueDate = convertedDueDate;
                    }
                }
            }
            else if (InvoiceNumberNames.Contains(rootPropertyName))
            {
                _invoice.InvoiceNumber = rootProperty.Value.GetString() ?? string.Empty;
            }
            else if (SuplierABNNames.Contains(rootPropertyName))
            {
                string abnVal = rootProperty.Value.GetString() ?? string.Empty;
                if (!string.IsNullOrEmpty(abnVal))
                {
                    var cleanedABN = RemoveSpecialCharacters(abnVal);
                    _invoice.Abns.Add(cleanedABN);
                    _invoice.SupplierABN = cleanedABN;
                }
            }
            else if (SupplierNames.Contains(rootPropertyName))
            {
                _invoice.SupplierName = rootProperty.Value.GetString();
            }
            else if (SupplierAddressNames.Contains(rootPropertyName))
            {
                _invoice.DeliverTo = rootProperty.Value.GetString();
            }
            else if (TotalNames.Contains(rootPropertyName))
            {
                var totalString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(totalString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(totalString);
                    if (convertedTotal != null)
                    {
                        _invoice.TotalAmount = convertedTotal.Value;
                    }
                }
            }
            else if (SubTotalNames.Contains(rootPropertyName))
            {
                var totalString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(totalString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(totalString);
                    if (convertedTotal != null)
                    {
                        _invoice.SubTotal = convertedTotal.Value;
                    }
                }
            }
            else if (FreightNames.Contains(rootPropertyName))
            {
                var freightString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(freightString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(freightString);
                    if (convertedTotal != null)
                    {
                        _invoice.Freight = convertedTotal.Value;
                    }
                }
            }
            else if (AdditionalFeesNames.Contains(rootPropertyName))
            {
                var additionalFeeString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(additionalFeeString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(additionalFeeString);
                    if (convertedTotal != null)
                    {
                        //Expected to have 1+ additional fees in invoice summary; stack found value and save it as SectionDetail for further processing
                        _invoice.AdditionalFees += convertedTotal.Value;
                        _invoice.AdditionalDetails.Add(new SectionDetail<double>(additionalFeeString, rootPropertyName, (double)convertedTotal.Value));
                    }
                }
            }
            else if (DocumentTypeNames.Contains(rootPropertyName))
            {
                var documentTypeString = rootProperty.Value.GetString();
                if (!string.IsNullOrEmpty(documentTypeString))
                {
                    _invoice.DocType = documentTypeString.ToLower() switch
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
            else if (ReferenceNumberNames.Contains(rootPropertyName))
            {
                _invoice.ReferenceNumber = rootProperty.Value.ToString();
            }
            else if (OrderReferenceNumberNames.Contains(rootPropertyName))
            {
                _invoice.OrderReferenceNumber = rootProperty.Value.ToString();
            }
            else if (BSBNames.Contains(rootPropertyName))
            {
                _invoice.BSB = rootProperty.Value.ToString();
            }
            else if (AccountNumberNames.Contains(rootPropertyName))
            {
                _invoice.BankAccount = rootProperty.Value.ToString();
            }
            else if (TotalDiscountNames.Contains(rootPropertyName))
            {
                var discountString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(discountString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(discountString);
                    if (convertedTotal != null)
                    {
                        _invoice.TotalDiscount = convertedTotal.Value;
                    }
                }
            }
            else if (InvoiceTaxNames.Contains(rootPropertyName))
            {
                FetchInvoiceTax(rootProperty);
            }
            else if (StampDutyNames.Contains(rootPropertyName))
            {
                FetchStampDuty(rootProperty);
            }
            else if (CreditNames.Contains(rootPropertyName))
            {
                var creditString = rootProperty.Value.ToString();
                if (!string.IsNullOrEmpty(creditString))
                {
                    var convertedTotal = ValueParser.ConvertToDecimal(creditString);
                    if (convertedTotal != null)
                    {
                        _invoice.Credit = convertedTotal.Value;
                    }
                }
            }

            //Commented out special tax for now since no migration script for special tax column is written yet
            //else if (InvoiceSpecialTaxNames.Contains(rootPropertyName))
            //{
            //    var specialString = rootProperty.Value.ToString();
            //    if (!string.IsNullOrEmpty(specialString))
            //    {
            //        var convertedTotal = ValueParser.ConvertToDecimal(specialString);
            //        if (convertedTotal != null)
            //        {
            //            TotalSpecialTax = convertedTotal.Value; //Assuming special tax is to be added to total tax
            //        }
            //    }
            //}
            else if (rootPropertyName == "memo")
            {
                _invoice.Memo = rootProperty.Value.ToString();
            }

            else
            {
                var valueString = rootProperty.Value.ToString();
                List<RegexPattern> regexPatterns = ApplicationConstant.NUM_REGEX.ToList();
                if (!string.IsNullOrEmpty(valueString))
                {
                    var convertedTotal = ValueParser.ConvertToDouble(valueString, regexPatterns);
                    if (convertedTotal != null)
                    {
                        _invoice.AdditionalDetails.Add(new SectionDetail<double>(valueString, rootPropertyName, convertedTotal.Value));
                    }
                }
            }
        }

        private void FetchInvoiceTax(JsonProperty rootProperty)
        {
            var taxString = rootProperty.Value.ToString();
            if (!string.IsNullOrEmpty(taxString))
            {
                var convertedTotal = ValueParser.ConvertToDecimal(taxString);
                if (convertedTotal != null)
                {
                    _invoice.TotalTax = convertedTotal.Value;
                }
            }
        }

        private void FetchStampDuty(JsonProperty rootProperty)
        {
            var taxString = rootProperty.Value.ToString();
            if (!string.IsNullOrEmpty(taxString))
            {
                var convertedTotal = ValueParser.ConvertToDecimal(taxString);
                if (convertedTotal != null)
                {
                    _invoice.StampDuty = convertedTotal.Value;
                }
            }
        }
    }
}
