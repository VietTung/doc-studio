namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// The single source of truth for the extraction keyword sets (and their data formats / value patterns).
    /// <see cref="LineItemMapper"/> and <see cref="InvoiceMapper"/> build their per-instance keyword lists from here,
    /// so a keyword is defined exactly once. The keyword lists are carried over verbatim (content and order) from the
    /// mappers' former inline lists - order matters, since the fetchers use first / last match.
    ///
    /// Each field also carries the lowercased extraction-property name it maps from (e.g. "invoicenumber",
    /// "invoicetotalamount", "lineitemdescription"). The AI extraction's <c>structured_invoice</c> emits the domain
    /// object's property names as JSON keys, so these exact keywords let the column→field assigner match them at full
    /// strength - and, being exact, they win over incidental broad <c>contains</c> hits (e.g. "invoiceid" no longer
    /// captures InvoiceNumber).
    ///
    /// Formats and expected regex are the transferred legacy Section / InvoiceSection knowledge.
    /// </summary>
    public static class FieldSpecCatalog
    {
        /// <summary>Line-item-scope field specs (full keyword lists, verbatim + ordered).</summary>
        public static class Line
        {
            public static readonly FieldSpec Quantity = new("Quantity", FieldFormat.Number,
                new[] { "base_price", "baseprice", "base_cost", "basecost", "cost", "base_amount", "baseamount", "base_value", "basevalue", "qty", "qnt", "quantity", "shipped", "qty_supplied", "quantity_supplied", "case_bottle", "total_units", "units_supplied", "delivery_quantity", "units", "qty.", "supplied_qty", "supply", "lineitemquantity" });
            public static readonly FieldSpec ProductCode = new("ProductCode", FieldFormat.Text,
                new[] { "product_code", "code", "item_code", "itemcode", "productcode", "stock_code", "stockcode", "item", "No.", "product", "lineitemproductcode" });
            public static readonly FieldSpec Description = new("Description", FieldFormat.Text,
                new[] { "product_name", "productname", "description", "item_description", "itemdescription", "product_description", "productdescription", "lineitemdescription" });
            public static readonly FieldSpec UnitPrice = new("UnitPrice", FieldFormat.Currency,
                new[] { "unit_price", "unitprice", "itemprice", "item_price", "rate", "unit", "regular_price", "each", "price/unit", "price", "charge_price", "price_ex_gst", "price_inc_gst", "luc", "price_inc", "price_$/kg", "unit_price_($)_excluding_tax", "lineitemunitprice" });
            public static readonly FieldSpec UnitPriceIncludingGst = new("UnitPriceIncludingGst", FieldFormat.Currency,
                new[] { "unit_price_including_gst", "unitpriceincludinggst", "unit_price_inc.gst", "inc._gst_value", "inc-gst_amount" });
            public static readonly FieldSpec UnitPriceExcludingGst = new("UnitPriceExcludingGst", FieldFormat.Currency,
                new[] { "unit_price_excluding_gst", "unitpriceexcludinggst", "unit_price_excl.gst", "excl._gst_value", "ex-gst_amount" });
            public static readonly FieldSpec Discount = new("Discount", FieldFormat.Number,
                new[] { "discount", "discount_amount", "disc", "promo_price", "lineitemdiscount" });
            public static readonly FieldSpec LineTotal = new("LineTotal", FieldFormat.Currency,
                new[] { "line_total", "linetotal", "total", "amount", "total_amount", "total_value", "net_value", "subtotal", "line_amount", "line_amount_excl.gst", "amount_$", "$_value", "extended_price", "amount_ex_gst", "total_price", "ex_gst", "extended", "amountaud", "total_inc", "value", "amount_$_excluding_tax", "lineitemtotal" });
            public static readonly FieldSpec LineTotalIncludingGst = new("LineTotalIncludingGst", FieldFormat.Currency,
                new[] { "line_total_including_gst", "linetotalincludinggst", "total_including_gst", "totalincludinggst", "amount_including_gst", "amountincludinggst", "total_inc", "amount_inc", "inc_gst_value", "line_total_inc_gst", "total_inc_gst", "value_incl_gst" });
            public static readonly FieldSpec LineTotalExcludingGst = new("LineTotalExcludingGst", FieldFormat.Currency,
                new[] { "line_total_excluding_gst", "linetotalexcludinggst", "total_excluding_gst", "totalexcludinggst", "amount_excluding_gst", "amountexcludinggst", "total_ex", "amount_ex", "excl_gst_value", "line_total_ex_gst", "total_ex_gst", "value_ex_gst" });
            public static readonly FieldSpec Tax = new("LineItemTax", FieldFormat.Text,
                new[] { "tax", "gst", "tax_amount", "gst_amount", "gst_value", "gst%", "gst_amt.", "tax_$", "lineitemtax" });
            public static readonly FieldSpec AdditionalFees = new("LineItemAdditionalFees", FieldFormat.Currency,
                new[] { "additional_fees", "additional_fees_amount", "wet_tax", "wet", "wet_amount", "gw", "gwi", "wine tax", "wg", "wc", "wet", "wet&gst", "gst&wet", "gwc", "wet&", "lineitemadditionalfees" });
            public static readonly FieldSpec Freight = new("LineItemFreight", FieldFormat.Currency,
                new[] { "freight", "freight_amount", "lineitemfreight" });
            public static readonly FieldSpec Brand = new("Brand", FieldFormat.Text,
                new[] { "brand", "brand_name", "lineitembrand" });
            public static readonly FieldSpec Measurement = new("Measurement", FieldFormat.Text,
                new[] { "measurement", "measurement_type", "measurementtype", "unit", "unit_type", "unittype", "unit_of_measure", "unitofmeasure", "uom", "unit/ctn", "lineitemunitofmeasurement" });
            public static readonly FieldSpec Category = new("Category", FieldFormat.Text,
                new[] { "category", "category_name", "categoryname", "cat" });
            public static readonly FieldSpec UnitPack = new("UnitPack", FieldFormat.Text,
                new[] { "size", "case", "case_size", "pack_qty" });
            public static readonly FieldSpec SpecialTax = new("LineItemSpecialTax", FieldFormat.Text,
                new[] { "gw", "gwi", "wine tax", "wg", "wc", "wet", "wet&gst", "gwc", "wet &", "wet&", "41.9%", "48.35%", "gst&wet", "lineitemspecialtax" });
            public static readonly FieldSpec Indicator = new("Indicators", FieldFormat.Text,
                new[] { "indicator", "indicators", "lineitemindicator" });
            public static readonly FieldSpec WeightOrVolume = new("WeightOrVolume", FieldFormat.Text,
                new[] { "weight", "volume", "unit", "weight_or_volume", "weight/volume", "weight/vol", "weight_or_vol", "wt/vol.", "wt/vol" });
        }

        /// <summary>Invoice-summary-scope field specs (full keyword lists, verbatim + ordered).</summary>
        public static class Summary
        {
            public static readonly FieldSpec InvoiceDate = new("InvoiceDate", FieldFormat.Date,
                new[] { "invoice_date", "invoicedate" });
            public static readonly FieldSpec DueDate = new("DueDate", FieldFormat.Date,
                new[] { "invoice_due_date", "invoiceduedate", "due_date", "duedate", "payment_due_date", "date_due" });
            public static readonly FieldSpec InvoiceNumber = new("InvoiceNumber", FieldFormat.Text,
                new[] { "invoice_number", "invoicenumber", "invoice_no", "invoice#", "invoice" });
            public static readonly FieldSpec SupplierAbn = new("SupplierAbn", FieldFormat.Text,
                new[] { "supplierabn", "abn", "supplier_abn", "supplier_abn_no", "supplier_abn_number", "seller_abn", "vendor_abn", "from_abn", "biller_abn", "customer_abn", "gst_number", "company_abn", "abn_from", "abn_number", "abn_supplier" });
            public static readonly FieldSpec SupplierName = new("SupplierName", FieldFormat.Text,
                new[] { "supplier_name", "supplier", "customer", "seller", "seller_name", "suppliername" });
            public static readonly FieldSpec SupplierAddress = new("SupplierAddress", FieldFormat.Text,
                new[] { "supplier_address", "address", "seller_address", "deliverto" });
            public static readonly FieldSpec Total = new("TotalAmount", FieldFormat.Currency,
                new[] { "total", "total_amount", "invoice_total", "total_aud_incl._gst", "total_amount_due", "total_(inc-gst)", "total_value", "total_aud", "invoicetotalamount" });
            public static readonly FieldSpec SubTotal = new("SubTotal", FieldFormat.Currency,
                new[] { "sub_total", "sub_total_amount", "subtotal", "subtotal_amount", "invoicesubtotal" });
            public static readonly FieldSpec DocumentType = new("DocumentType", FieldFormat.Text,
                new[] { "document_type", "documenttype", "doc_type" });
            public static readonly FieldSpec Freight = new("Freight", FieldFormat.Currency,
                new[] { "freight", "freight_amount", "fuel_levy", "courier", "invoicefreighttotal" });
            public static readonly FieldSpec AdditionalFees = new("AdditionalFees", FieldFormat.Currency,
                new[] { "additional_fees", "additional_fee", "additional_fees_amount", "additional_fee_amount", "additional_charges", "additional_charge", "charges", "invoiceadditionalfees" });
            public static readonly FieldSpec TotalDiscount = new("TotalDiscount", FieldFormat.Currency,
                new[] { "total_discount", "discount", "discount_amount", "discounts", "discounts_amount", "invoicetotaldiscount" });
            public static readonly FieldSpec InvoiceDetails = new("InvoiceDetails", FieldFormat.Text,
                new[] { "invoice_details", "invoice", "totals", "summary_totals", "summary" });
            public static readonly FieldSpec SupplierDetails = new("SupplierDetails", FieldFormat.Text,
                new[] { "supplier_details", "supplier", "customer", "customer_details", "seller", "seller_details", "vendor_details", "vendor", "company_details", "from", "bill_from", "biller", "billing_address" });
            public static readonly FieldSpec PaymentDetails = new("PaymentDetails", FieldFormat.Text,
                new[] { "payment_details", "payment", "eft_payments", "bank_details", "bankdetails", "bank", "payment_instructions" });
            public static readonly FieldSpec Bsb = new("Bsb", FieldFormat.Text,
                new[] { "bsb", "bsb_no", "bsb#", "bsb_number", "bsbnumber", "bsbno", "bank_branch_no" });
            public static readonly FieldSpec AccountNumber = new("AccountNumber", FieldFormat.Text,
                new[] { "account_number", "account_no", "account#", "account", "accountnumber", "accountno", "account_no.", "acc", "bankaccountnumber" });
            public static readonly FieldSpec Tax = new("TotalTax", FieldFormat.Currency,
                new[] { "invoice_tax", "tax", "tax_amount", "taxes", "taxes_amount", "gst", "gst_amount", "gst_incl.", "gst_incl", "gst_excl.", "gst_excl", "gst_inclusive", "gst_exclusive", "invoicetaxtotal" });
            public static readonly FieldSpec Credit = new("Credit", FieldFormat.Currency,
                new[] { "Credit" });
            public static readonly FieldSpec ReferenceNumber = new("ReferenceNumber", FieldFormat.Text,
                new[] { "reference_number", "reference_no", "reference#", "reference", "invoicereferencenumber" });
            public static readonly FieldSpec OrderReferenceNumber = new("OrderReferenceNumber", FieldFormat.Text,
                new[] { "order_reference_number", "order_reference_no", "order_reference#", "order_reference", "order_no", "invoicepurchasereferencenumber" });
            public static readonly FieldSpec SpecialTax = new("InvoiceSpecialTax", FieldFormat.Text,
                new[] { "invoicespecialtax" });
            public static readonly FieldSpec StampDuty = new("StampDuty", FieldFormat.Currency,
                new[] { "stampduty" });
        }

        /// <summary>All invoice-summary-scope specs.</summary>
        public static readonly IReadOnlyList<FieldSpec> InvoiceFields = new[]
        {
            Summary.InvoiceDate, Summary.DueDate, Summary.InvoiceNumber, Summary.SupplierAbn, Summary.SupplierName, Summary.SupplierAddress,
            Summary.Total, Summary.SubTotal, Summary.DocumentType, Summary.Freight, Summary.AdditionalFees,
            Summary.TotalDiscount, Summary.InvoiceDetails, Summary.SupplierDetails, Summary.PaymentDetails, Summary.Bsb,
            Summary.AccountNumber, Summary.Tax, Summary.Credit, Summary.ReferenceNumber, Summary.OrderReferenceNumber,
            Summary.SpecialTax, Summary.StampDuty
        };

        /// <summary>All line-item-scope specs.</summary>
        public static readonly IReadOnlyList<FieldSpec> LineItemFields = new[]
        {
            Line.Quantity, Line.ProductCode, Line.Description, Line.UnitPrice, Line.UnitPriceIncludingGst,
            Line.UnitPriceExcludingGst, Line.Discount, Line.LineTotal, Line.LineTotalIncludingGst, Line.LineTotalExcludingGst,
            Line.Tax, Line.AdditionalFees, Line.Freight, Line.Brand, Line.Measurement, Line.Category, Line.UnitPack,
            Line.SpecialTax, Line.Indicator, Line.WeightOrVolume
        };

        /// <summary>Finds the first spec (invoice then line-item scope) matching a normalised column header.</summary>
        public static FieldSpec? MatchColumn(string? columnName)
            => InvoiceFields.Concat(LineItemFields).FirstOrDefault(spec => spec.MatchesColumn(columnName));

        /// <summary>Looks up a spec by its target field <see cref="FieldSpec.Name"/> (case-insensitive).</summary>
        public static FieldSpec? ByName(string name)
            => InvoiceFields.Concat(LineItemFields)
                .FirstOrDefault(spec => string.Equals(spec.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
