using System.Text.Json.Nodes;

namespace DocumentExtraction.Domain.DataTransfer
{
    /// <summary>
    /// Response for loading a supplier template (keyed by abn + mutant).
    /// Template is the mapping config as JSON; Attachments is the list of source PDFs as
    /// base64. Attachments is null when no attachment blob exists yet (UI shows an Empty
    /// state with an upload button to initialise the blob).
    /// </summary>
    public class TemplateLoadResponse
    {
        /// <summary>Mapping template as JSON (converted from the stored template.xml).</summary>
        public JsonNode? Template { get; set; }

        /// <summary>Source PDF attachments as base64; null when none exist.</summary>
        public List<string>? Attachments { get; set; }

        /// <summary>True when a default template was created on load (no template existed).</summary>
        public bool CreatedDefault { get; set; }
    }

    /// <summary>
    /// Request for creating/updating a supplier template (keyed by abn + mutant).
    /// </summary>
    public class TemplateSaveRequest
    {
        public string Abn { get; set; } = string.Empty;
        public int Mutant { get; set; }

        /// <summary>Mapping template as JSON, persisted as template.xml.</summary>
        public JsonNode? Template { get; set; }

        /// <summary>
        /// When true, the attachment blobs are replaced with <see cref="Attachments"/>.
        /// The UI defaults this to true when the load response returned null/empty attachments,
        /// or when the user explicitly re-uploads via the toggle.
        /// </summary>
        public bool UpdateAttachments { get; set; }

        /// <summary>Source PDF attachments as base64; applied only when UpdateAttachments is true.</summary>
        public List<string>? Attachments { get; set; }
    }

    /// <summary>
    /// Result of pulling a supplier's template + source PDF from the legacy V1 API (the editor's
    /// "Fetch data from V1" recovery action, used when the migration into the V3 blob layout failed).
    /// </summary>
    public class TemplateFetchV1Response
    {
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }

        /// <summary>Mapping template as JSON (converted from the V1 template XML); null when V1 has none.</summary>
        public JsonNode? Template { get; set; }

        /// <summary>
        /// Source PDF as base64; null when V1 has no PDF for this supplier. Loaded into the editor as
        /// a local/unsaved upload — the "Upload PDF on save" toggle governs whether it is persisted.
        /// </summary>
        public string? Attachment { get; set; }
    }

    /// <summary>
    /// Request for real-time text extraction of a drawn boundary, used by the mapping UI to
    /// preview what the engine will read for a region. Coordinates are PDF points (bottom-left
    /// origin), matching the stored template regions. Text-based PDFs only (no OCR).
    /// </summary>
    public class TemplateExtractRegionRequest
    {
        public string Abn { get; set; } = string.Empty;
        public int Mutant { get; set; }
        public int AttachmentIndex { get; set; }
        public int PageIndex { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }

        /// <summary>
        /// Optional base64 PDF to extract from directly. Used when the attachment hasn't been
        /// saved to blob yet (e.g. a freshly uploaded file, or an entry whose blob folder doesn't
        /// exist due to a faulty migration). When set, this file is used instead of resolving the
        /// attachment from blob storage by abn/mutant/attachmentIndex.
        /// </summary>
        public string? File { get; set; }

        /// <summary>
        /// The mapped section's type discriminator (e.g. "SectionInvoiceNumber",
        /// "SectionInvoiceDetailsQuantity"), used to slice the extracted text into keyword vs value.
        /// When null/empty, no slicing is applied (Value = full text, Keywords empty).
        /// </summary>
        public string? SectionType { get; set; }
    }

    /// <summary>
    /// Result of a boundary extraction: the raw text plus the keyword/value split produced by
    /// <c>MappingTextSlicer</c> so the UI can pre-fill the section's Keywords and Text properties.
    /// </summary>
    public class TemplateExtractRegionResponse
    {
        /// <summary>Full extracted text of the boundary (unsliced).</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>The keyword portion (column header / left-of-value words).</summary>
        public string Keywords { get; set; } = string.Empty;

        /// <summary>The value portion (rightmost word / lines below the header).</summary>
        public string Value { get; set; } = string.Empty;
    }

    /// <summary>
    /// Request to run a full mapping-template extraction over a chosen PDF (the WinForms
    /// "Test extraction" flow). Uses the SAVED template for abn/mutant; the file is supplied
    /// inline (base64) so the user can test any PDF without uploading it to the template.
    /// </summary>
    public class TemplateTestExtractRequest
    {
        public string Abn { get; set; } = string.Empty;
        public int Mutant { get; set; }

        /// <summary>Base64 PDF to run extraction against (required).</summary>
        public string File { get; set; } = string.Empty;

        /// <summary>Optional overrides; default to the template's custom code / AU tax / AU culture.</summary>
        public string? CustomCode { get; set; }
        public int? TaxRate { get; set; }
        public string? Country { get; set; }
    }

    /// <summary>Result of a test extraction: structured invoice(s) + a plain-text dump.</summary>
    public class TemplateTestExtractResponse
    {
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }
        public string? DocType { get; set; }

        /// <summary>Extracted invoice(s) as a typed, web-renderable DTO.</summary>
        public List<TestExtractInvoiceDto>? Invoices { get; set; }

        /// <summary>Human-readable dump (invoice.ToString()) for a quick text view.</summary>
        public string? PlainText { get; set; }
    }

    /// <summary>
    /// Web-renderable projection of an extracted invoice (mapped from the engine's InvoiceCTB),
    /// using the field names the client's invoice detail view expects.
    /// </summary>
    public class TestExtractInvoiceDto
    {
        public string? InvoiceNumber { get; set; }
        public string? SupplierABN { get; set; }
        public string? SupplierName { get; set; }
        public string? DocType { get; set; }
        public string? InvoiceDate { get; set; }
        public string? DueDate { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? OrderReferenceNumber { get; set; }
        public string? DeliverTo { get; set; }

        public double SubTotal { get; set; }
        public double TotalTax { get; set; }
        public double TotalDiscount { get; set; }
        public double Freight { get; set; }
        public double TaxExclusiveFreight { get; set; }
        public double TaxInclusiveFreight { get; set; }
        public double AdditionalFees { get; set; }
        public double RoundingAmount { get; set; }
        public double TotalAmount { get; set; }

        public List<TestExtractLineItemDto> LineItems { get; set; } = new();
    }

    /// <summary>
    /// Summary of a bulk "backfill from V1" run over InvoiceTemplate (docType=INVOICE) entries.
    /// For each entry missing its source PDF or still holding a default/unmapped template, the
    /// process pulls the template + PDF from the legacy V1 API and saves whatever V1 returned
    /// (the batch equivalent of the editor's "Fetch data from V1" → Save). Local/maintenance use.
    /// See <c>TemplateService.BackfillFromV1Async</c>.
    /// </summary>
    public class TemplateBackfillResponse
    {
        /// <summary>True when the run only reported eligibility (nothing fetched or saved).</summary>
        public bool DryRun { get; set; }

        /// <summary>Number of docType=INVOICE entries examined.</summary>
        public int Scanned { get; set; }

        /// <summary>Number of entries found to need a backfill (missing PDF or default template).</summary>
        public int Eligible { get; set; }

        /// <summary>Templates written from V1 (non-dry-run).</summary>
        public int TemplatesSaved { get; set; }

        /// <summary>Attachment sets replaced with a V1 PDF (non-dry-run).</summary>
        public int AttachmentsSaved { get; set; }

        /// <summary>Entries left untouched (already complete, or V1 had nothing).</summary>
        public int Skipped { get; set; }

        /// <summary>Entries that errored during load/fetch/save.</summary>
        public int Failed { get; set; }

        /// <summary>Per-entry outcomes.</summary>
        public List<TemplateBackfillItemResult> Items { get; set; } = new();
    }

    /// <summary>Per-entry outcome of a <see cref="TemplateBackfillResponse"/> run.</summary>
    public class TemplateBackfillItemResult
    {
        public string Abn { get; set; } = string.Empty;
        public int Mutant { get; set; }
        public string? DocType { get; set; }

        /// <summary>Why the entry was (not) eligible, e.g. "no-attachment; default-template".</summary>
        public string? Reason { get; set; }

        /// <summary>What happened: skipped-ok | would-backfill | backfilled | v1-empty | failed.</summary>
        public string Action { get; set; } = string.Empty;

        /// <summary>Extra detail (what was saved, the V1 info string, or an error message).</summary>
        public string? Detail { get; set; }
    }

    /// <summary>Web-renderable line item (mapped from InvoiceDetail).</summary>
    public class TestExtractLineItemDto
    {
        public int LineItemId { get; set; }
        public string? ProductCode { get; set; }
        public string? Description { get; set; }
        public string? BrandName { get; set; }
        public string? UnitOfMeasure { get; set; }
        public double Quantity { get; set; }
        public double UnitPrice { get; set; }
        public double UnitPriceTaxExclusive { get; set; }
        public double UnitPriceTaxInclusive { get; set; }
        public double LineTotal { get; set; }
        public double LineTotalTaxExclusive { get; set; }
        public double LineTotalTaxInclusive { get; set; }
        public double Tax { get; set; }
        public double Discount { get; set; }
        public bool HasTax { get; set; }
    }

    // ── Auto-detect template / auto-extract ──────────

    /// <summary>
    /// Request for <c>POST api/Template/auto-detect</c>: find the line-items table and the invoice-level fields on one
    /// page of an inline PDF and return a generated template. Nothing is saved.
    /// </summary>
    public class TemplateAutoDetectRequest
    {
        /// <summary>Base64 PDF (required).</summary>
        public string File { get; set; } = string.Empty;
        /// <summary>Zero-based page to detect on. Defaults to the first page.</summary>
        public int PageIndex { get; set; }
        public string? DocType { get; set; }
        /// <summary>Supplier ABN when the caller knows it; used when none is found on the page.</summary>
        public string? Abn { get; set; }
    }

    /// <summary>A rectangle in PDF points: bottom-left origin, Y is the bottom edge (RegionCoordinates.BottomLeft).</summary>
    public class AutoDetectRegionDto
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    /// <summary>One column of the detected line-items table and the line-item property it was mapped to.</summary>
    public class AutoDetectColumnDto
    {
        /// <summary>The header as printed on the PDF.</summary>
        public string Header { get; set; } = string.Empty;
        /// <summary>The line-item field (FieldSpecCatalog name, e.g. "Quantity"); null when no field fits.</summary>
        public string? Field { get; set; }
        /// <summary>The template section that received this column; null when the field has no section or the column is empty.</summary>
        public string? SectionType { get; set; }
        /// <summary>Keyword match × how well the column's values fit the field (0–1).</summary>
        public double Score { get; set; }
        public AutoDetectRegionDto Region { get; set; } = new();
        /// <summary>Other fields that also matched this column.</summary>
        public List<string> Contested { get; set; } = new();
        public bool HasValues { get; set; }
    }

    /// <summary>An invoice-level value found on the page (ABN, invoice number, date, totals).</summary>
    public class AutoDetectHeaderFieldDto
    {
        public string Field { get; set; } = string.Empty;
        public string? SectionType { get; set; }
        /// <summary>The label as printed, e.g. "Invoice No".</summary>
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public AutoDetectRegionDto Region { get; set; } = new();
    }

    /// <summary>A region to draw over the PDF, with what it is.</summary>
    public class AutoDetectOverlayDto
    {
        /// <summary>"table", "column" or "header".</summary>
        public string Kind { get; set; } = string.Empty;
        /// <summary>What to show next to the box, e.g. "Quantity" or "InvoiceNumber".</summary>
        public string Label { get; set; } = string.Empty;
        public string SectionType { get; set; } = string.Empty;
        public int PageIndex { get; set; }
        public AutoDetectRegionDto Region { get; set; } = new();
    }

    /// <summary>What auto-detection found, for showing next to the generated template.</summary>
    public class AutoDetectDetectionDto
    {
        public int PageIndex { get; set; }
        public bool FoundTable { get; set; }
        /// <summary>
        /// "High": at least 80% of the checkable rows satisfy quantity × unit price = line total, including a row
        /// whose quantity isn't 1. "Medium": a table with rows that couldn't be verified that way. "Low": a header
        /// with no rows. "None": no table.
        /// </summary>
        public string Confidence { get; set; } = "None";
        public int ItemRows { get; set; }
        /// <summary>Rows where quantity, unit price and line total all parsed.</summary>
        public int CheckableRows { get; set; }
        /// <summary>Checkable rows where quantity × unit price gives the line total.</summary>
        public int PassedRows { get; set; }
        public AutoDetectRegionDto? HeaderRegion { get; set; }
        public AutoDetectRegionDto? TableRegion { get; set; }
        public List<AutoDetectColumnDto> Columns { get; set; } = new();
        public List<AutoDetectHeaderFieldDto> HeaderFields { get; set; } = new();
        /// <summary>Every mapped region, ready to draw.</summary>
        public List<AutoDetectOverlayDto> Overlays { get; set; } = new();
        /// <summary>The first item rows as laid into the columns, for a preview table.</summary>
        public List<List<string>> SampleRows { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>Response of <c>POST api/Template/auto-detect</c>.</summary>
    public class TemplateAutoDetectResponse
    {
        /// <summary>True when a line-items table with rows was found.</summary>
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }
        /// <summary>
        /// The generated template in the same JSON shape the template endpoints load and save
        /// (CoordinateSystem = BottomLeft). When no table is found it is the default template with only the
        /// invoice-level fields that were found.
        /// </summary>
        public JsonNode? Template { get; set; }
        public AutoDetectDetectionDto Detection { get; set; } = new();
    }

    /// <summary>
    /// Request for <c>POST api/Template/auto-extract</c> (beta): auto-detect, then run the template engine with the
    /// generated template and return the invoice. Nothing is saved.
    /// </summary>
    public class TemplateAutoExtractRequest
    {
        /// <summary>Base64 PDF (required).</summary>
        public string File { get; set; } = string.Empty;
        public int? TaxRate { get; set; }
        public string? Country { get; set; }
        /// <summary>Supplier ABN when the caller knows it; used when none is found on the page.</summary>
        public string? Abn { get; set; }
    }

    /// <summary>Response of <c>POST api/Template/auto-extract</c>.</summary>
    public class TemplateAutoExtractResponse
    {
        /// <summary>True when line items were extracted, from either source.</summary>
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }
        /// <summary>
        /// "Engine": read by the template engine with the generated template, as a saved template would be.
        /// "Detector": the detector's own reading of the table, used when the engine returned nothing or fewer line
        /// items than the detector saw. "None": nothing extracted.
        /// </summary>
        public string Source { get; set; } = "None";
        public int EngineLineCount { get; set; }
        public int DetectorLineCount { get; set; }
        public List<InvoiceDTO> Invoices { get; set; } = new();
        public AutoDetectDetectionDto Detection { get; set; } = new();
        /// <summary>The generated template that was used.</summary>
        public JsonNode? Template { get; set; }
        /// <summary>
        /// The invoice(s) as extraction JSON (<see cref="TemplateExtractionEnvelope"/>, source auto_extract, with a
        /// warning saying so), ready for the playground's processing step; null when nothing was extracted.
        /// </summary>
        public string? ExtractionJson { get; set; }
    }
}
