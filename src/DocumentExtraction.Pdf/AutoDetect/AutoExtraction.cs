using System.Drawing;
using System.Globalization;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Pdf.Template.CustomisedExtractors;
using DocumentExtraction.Pdf.TemplateSelection;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Shared.DataTransfer;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>What auto-detection found on a page, and the template generated from it.</summary>
    /// <param name="Table">The line-items table, or null when none was found.</param>
    /// <param name="Warnings">Plain statements for the person looking at the result: what is missing or doubtful.</param>
    /// <param name="Kind">The kind of document its title names; UNKNOWN when it prints none.</param>
    public sealed record AutoDetectResult(
        int PageIndex,
        DetectedTable? Table,
        IReadOnlyList<DetectedHeaderField> HeaderFields,
        AutoTemplateResult Template,
        IReadOnlyList<string> Warnings,
        PdfDocumentType Kind = PdfDocumentType.UNKNOWN)
    {
        public bool FoundTable => Table != null && Table.Rows.Count > 0;
    }

    /// <summary>Where an auto-extracted invoice's content came from.</summary>
    public enum AutoExtractSource
    {
        /// <summary>Nothing could be extracted.</summary>
        None,
        /// <summary>The template engine, run with the generated template: the same path a saved template takes.</summary>
        Engine,
        /// <summary>The detector's own rows, because the engine returned nothing, or fewer line items than the detector saw.</summary>
        Detector,
    }

    /// <summary>The outcome of auto-extraction: the detection, and the invoices read with it.</summary>
    /// <param name="Info">Why the result is what it is, when it isn't a plain engine success.</param>
    /// <param name="EngineLineCount">Line items the template engine read with the generated template (0 when it returned nothing).</param>
    /// <param name="DetectorLineCount">Item rows with a price or a total that the detector saw on the detected page.</param>
    public sealed record AutoExtractResult(
        AutoDetectResult Detection,
        AutoExtractSource Source,
        IReadOnlyList<InvoiceCTB> Invoices,
        string Info,
        int EngineLineCount = 0,
        int DetectorLineCount = 0,
        IReadOnlyDictionary<Guid, LineTaxCells>? LineTaxCells = null,
        int TaxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS)
    {
        /// <summary>The invoices in the internal extraction shape, with their line-item tax flags (plan extraction-shape-and-tax-flags).</summary>
        public List<ExtractedInvoice> ExtractedInvoices() => InternalExtractionBuilder.From(Invoices, LineTaxCells, TaxRate / 100.0);
    }

    /// <summary>
    /// Auto-detect and auto-extract in one place, for the API and the replay tool.
    /// Nothing here touches blob storage, SQL or configuration: PDF bytes in, result out.
    /// </summary>
    public static class AutoExtraction
    {
        /// <summary>
        /// Reader options for auto-detect and auto-extract. Text search is the core's search over words
        /// (<see cref="PdfTextSearch.Words"/>), not the PDF library's: on the 2,247 sample PDFs it gave the engine's
        /// result on 1,692 files instead of 1,664.
        /// Saved templates keep <see cref="PdfReaders.DefaultOptions"/>.
        /// Set <see cref="PdfReaderOptions.TextSearch"/> back to <see cref="PdfTextSearch.Library"/> here to undo it.
        /// </summary>
        public static PdfReaderOptions ReaderOptions { get; set; } = PdfReaderOptions.Default with { TextSearch = PdfTextSearch.Words };

        /// <summary>Finds the line-items table and the invoice-level fields on one page and builds a template from them.</summary>
        /// <param name="abn">The supplier ABN when the caller knows it; used when none is found on the page.</param>
        public static AutoDetectResult Detect(IPdfTextReader reader, int pageIndex = 0, string docType = "INVOICE", string? abn = null)
        {
            var warnings = new List<string>();
            var table = pageIndex < reader.GetPageCount() ? LineItemTableDetector.Detect(reader, pageIndex) : null;
            var kind = pageIndex < reader.GetPageCount() ? DocumentKindDetector.Detect(reader, pageIndex, table) : PdfDocumentType.UNKNOWN;
            var fields = pageIndex < reader.GetPageCount()
                ? HeaderFieldDetector.Detect(reader, pageIndex, table, kind).ToList()
                : new List<DetectedHeaderField>();

            var template = AutoTemplateBuilder.Build(table, fields, docType);

            // The engine skips a page without a supplier ABN. It accepts one given as the section's text.
            string? knownAbn = NormaliseAbn(abn);
            if (fields.All(f => f.Field != HeaderField.SupplierAbn) && knownAbn != null)
                template.Template.FindSectionByType(typeof(SectionSupplierABN)).Text = knownAbn;

            if (table == null) warnings.Add("No line-items table was found on this page.");
            else
            {
                if (table.Rows.Count == 0) warnings.Add("A table header was found, but no item rows under it.");
                warnings.AddRange(table.Warnings);
            }
            foreach (HeaderField field in new[] { HeaderField.SupplierAbn, HeaderField.InvoiceNumber, HeaderField.InvoiceDate, HeaderField.TotalAmount })
            {
                if (fields.Any(f => f.Field == field)) continue;
                if (field == HeaderField.SupplierAbn && knownAbn != null) continue;
                warnings.Add($"{Describe(field)} was not found on this page.");
            }
            foreach (string item in template.NotRepresentable) warnings.Add("Detected but not put in the template: " + item + ".");

            return new AutoDetectResult(pageIndex, table, fields, template, warnings, kind);
        }

        /// <summary>
        /// Detects on the first page, then runs the template engine over the whole document with the generated
        /// template. If the engine returns nothing, or fewer line items than the detector saw, the detector's own rows
        /// are returned instead and <see cref="AutoExtractResult.Info"/> says why.
        /// <para>Why the second rule: on the sample corpus the legacy engine's row scan dropped rows on more than
        /// half of the files it accepted (166 of 293 in the first folder), with or without the template's row
        /// settings. An invoice with missing lines is worse than one read by the detector and labelled as such.</para>
        /// </summary>
        /// <param name="honourTemplateSettings">
        /// Pass the template to the engine's details extractor, so the template's row settings apply and the engine's
        /// own table search doesn't replace the detected rectangle. Saved templates don't get this today
        /// (see <see cref="GeneratedTemplateExtractor"/>).
        /// </param>
        public static AutoExtractResult Extract(byte[] pdf, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, CultureInfo? culture = null,
            string? abn = null, bool honourTemplateSettings = true, CancellationToken cancellationToken = default)
        {
            AutoDetectResult detection;
            using (var reader = PdfReaders.Open(pdf, ReaderOptions))
                detection = Detect(reader, 0, "INVOICE", abn);

            if (!detection.FoundTable)
                return new AutoExtractResult(detection, AutoExtractSource.None, Array.Empty<InvoiceCTB>(), "No line-items table was found, so there is nothing to extract.");

            var (fromDetector, detectorCells) = FromDetector(detection);
            int detectorLines = PricedLines(fromDetector);
            int engineLines = 0;

            // The engine gets its own copy, made the way a saved template is loaded, so nothing it changes on the
            // template reaches the one returned to the caller.
            var template = InvoicePageTemplate.BuildTemplateFromJson(detection.Template.Template.ToJson()) ?? detection.Template.Template;
            var abnSection = template.FindSectionByType(typeof(SectionSupplierABN));
            bool placeholderAbn = string.IsNullOrWhiteSpace(abnSection.Text);
            // The engine drops a page with no ABN. The ABN isn't needed to read the lines, so a placeholder gets the
            // page through and is removed from the result again.
            if (placeholderAbn) abnSection.Text = PlaceholderAbn;
            string? detectedNumber = detection.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.InvoiceNumber)?.Value;

            string engineInfo;
            try
            {
                using var stream = new MemoryStream(pdf);
                using var extractor = new GeneratedTemplateExtractor(template, stream, honourTemplateSettings, honourTemplateSettings ? ReaderOptions : null)
                {
                    TaxRate = taxRate,
                    CultureInfo = culture ?? CultureInfo.GetCultureInfo("en-AU"),
                };
                var result = extractor.ExtractPDF(cancellationToken);
                var invoices = result.invoices?.ToList() ?? new List<InvoiceCTB>();
                engineLines = invoices.Sum(i => i.InvoiceDetails?.Count ?? 0);
                if (result.IsSuccess && engineLines >= detectorLines && engineLines > 0)
                {
                    if (placeholderAbn) foreach (var invoice in invoices.Where(i => i.SupplierABN == PlaceholderAbn)) invoice.SupplierABN = string.Empty;
                    // The engine widens the ABN region when it reads it and can bring a neighbouring line along
                    // (a suburb and postcode above the number, for example). The detector already read the 11 digits.
                    string? detectedAbn = detection.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.SupplierAbn)?.Value;
                    if (detectedAbn != null) foreach (var invoice in invoices) invoice.SupplierABN = detectedAbn;
                    // The engine is let through without an invoice number (see GeneratedTemplateExtractor).
                    foreach (var invoice in invoices.Where(i => string.IsNullOrWhiteSpace(i.InvoiceNumber))) invoice.InvoiceNumber = detectedNumber ?? string.Empty;
                    FillDates(invoices, detection, culture ?? CultureInfo.GetCultureInfo("en-AU"));
                    if (invoices.Count == 1) FillTotals(invoices[0], detection);
                    foreach (var invoice in invoices) SetKind(invoice, detection.Kind);
                    return new AutoExtractResult(detection, AutoExtractSource.Engine, invoices, "Success", engineLines, detectorLines, extractor.LineTaxCells, taxRate);
                }
                engineInfo = result.IsSuccess && engineLines > 0
                    ? $"The template engine read {engineLines} line item(s) with the generated template, but the detector sees {detectorLines} on the page."
                    : result.IsSuccess
                    ? "The template engine accepted the generated template but read no line items with it."
                    : "The template engine returned nothing with the generated template.";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                engineInfo = "The template engine failed with the generated template: " + ex.Message;
            }

            SetKind(fromDetector, detection.Kind);
            return new AutoExtractResult(detection, AutoExtractSource.Detector, new[] { fromDetector },
                engineInfo + " These line items are the detector's own reading of the table, not the engine's.", engineLines, detectorLines, detectorCells, taxRate);
        }

        /// <summary>
        /// The line items the detector reads on the page that the engine would keep: the measure an engine result is
        /// held against (here, and by the template selector's score). 0 when no table was found.
        /// </summary>
        public static int DetectorLineCount(AutoDetectResult detection) =>
            detection.FoundTable ? PricedLines(FromDetector(detection).Invoice) : 0;

        // The title decides, over the engine's own reading (a negative total). A page without a title keeps the engine's.
        private static void SetKind(InvoiceCTB invoice, PdfDocumentType kind)
        {
            if (kind is PdfDocumentType.CREDIT_NOTE or PdfDocumentType.STATEMENT) invoice.DocumentType = kind.ToString();
        }

        // The engine leaves out a row with no price and no total (out of stock, a free item), by its own rule.
        // Those rows are not lines it lost, so they don't count against it.
        private static int PricedLines(InvoiceCTB invoice) => invoice.InvoiceDetails.Count(d =>
            d.TaxExclusiveUnitPrice != 0 || d.TaxInclusiveUnitPrice != 0 || d.SubTotal != 0 || d.TaxInclusiveTotal != 0);

        // Eleven zeros: passes the engine's "ABN is present" gate and can't be mistaken for a real ABN.
        private const string PlaceholderAbn = "00000000000";

        private static string? NormaliseAbn(string? abn)
        {
            if (string.IsNullOrWhiteSpace(abn)) return null;
            string digits = new string(abn.Where(char.IsDigit).ToArray());
            return digits.Length == 11 ? digits : null;
        }

        private static string Describe(HeaderField field) => field switch
        {
            HeaderField.SupplierAbn => "The supplier ABN",
            HeaderField.InvoiceNumber => "The invoice number",
            HeaderField.InvoiceDate => "The invoice date",
            HeaderField.SubTotal => "The subtotal",
            HeaderField.TotalTax => "The GST total",
            HeaderField.DueDate => "The due date",
            _ => "The invoice total",
        };

        /// <summary>
        /// The detector's dates where the engine fell back to its defaults: today for an invoice date it couldn't read, the
        /// invoice date for a due date (the engine reads only some date forms; the detector also reads "21 April 2025").
        /// </summary>
        private static void FillDates(IEnumerable<InvoiceCTB> invoices, AutoDetectResult detection, CultureInfo culture)
        {
            DateOnly? Detected(HeaderField f) =>
                DateTime.TryParse(detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value, culture, DateTimeStyles.None, out var d) ? DateOnly.FromDateTime(d) : null;
            var date = Detected(HeaderField.InvoiceDate);
            var due = Detected(HeaderField.DueDate);
            var today = DateOnly.FromDateTime(DateTime.Today);
            foreach (var invoice in invoices)
            {
                bool dueWasDefault = invoice.PromisedDate == invoice.InvoiceDate;
                if (date is { } d && invoice.InvoiceDate == today && d != today) invoice.InvoiceDate = d;
                if (due is { } u && dueWasDefault && u >= invoice.InvoiceDate) invoice.PromisedDate = u;
                else if (invoice.PromisedDate < invoice.InvoiceDate) invoice.PromisedDate = invoice.InvoiceDate;
            }
        }

        /// <summary>
        /// The detector's printed invoice total and GST total where the engine replaced them with its own. The engine
        /// swaps a read total for the sum of its lines once the two differ by more than 10%
        /// (<c>CustomisedInvoiceExtractor.AdjustInvoiceSummary</c>), and its line GST is 10% of the net, so on a WET
        /// invoice the line sum leaves out WET and the GST on it (for example $352 for a printed $454.08).
        /// Two guards against a misread label: a detected total under half the engine's is something else
        /// (a tax or a line amount); one equal to the engine's net while the engine has GST
        /// is the subtotal. The GST total follows the total and must be under half of it.
        /// <para>Measured against the AI totals for the same files (2026-10-17, 864 invoices): total matches
        /// 613 → 705 (+93, −1); GST 598 → 630 (+32, −0); WET invoices 0 → 4 of 12.</para>
        /// </summary>
        internal static void FillTotals(InvoiceCTB invoice, AutoDetectResult detection)
        {
            double Detected(HeaderField f) => LineItemTableDetector.ParseNumber(detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value ?? string.Empty) ?? 0;
            FillTotals(invoice, Detected(HeaderField.TotalAmount), Detected(HeaderField.TotalTax));
        }

        /// <summary>The rule of <see cref="FillTotals(InvoiceCTB, AutoDetectResult)"/> on detected values (0 = not read); true when it changed the total.</summary>
        public static bool FillTotals(InvoiceCTB invoice, double total, double tax)
        {
            if (total <= 0 || total < 0.5 * invoice.TotalAmount) return false;
            if (invoice.TotalTax > 0.005 && Near(total, invoice.TotalLines) && !Near(invoice.TotalAmount, invoice.TotalLines)) return false;
            bool changed = !Near(invoice.TotalAmount, total);
            invoice.TotalAmount = total;
            if (tax > 0 && tax < 0.5 * total) invoice.TotalTax = tax;
            return changed;
        }

        /// <summary>
        /// True when the engine's invoice total is its own line sum (what it puts there once a read total is more than 10%
        /// away from the lines): the total can't be told from the lines, so a printed one is worth more.
        /// </summary>
        public static bool TotalIsLineSum(InvoiceCTB invoice) =>
            invoice.InvoiceDetails.Count > 0
            && Near(invoice.TotalAmount, invoice.InvoiceDetails.Sum(d => d.SubTotal) - invoice.TotalDiscount + invoice.TaxInclusiveFreight + invoice.Rounding);

        private static bool Near(double a, double b) => Math.Abs(a - b) <= 0.05;

        /// <summary>An invoice built from the detector's rows and header fields, for when the engine returns nothing.</summary>
        private static (InvoiceCTB Invoice, Dictionary<Guid, LineTaxCells> Cells) FromDetector(AutoDetectResult detection)
        {
            var table = detection.Table!;
            string Header(HeaderField f) => detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value ?? string.Empty;
            double Number(HeaderField f) => LineItemTableDetector.ParseNumber(Header(f)) ?? 0;

            int Column(params string[] fields) => fields
                .Select(name => table.ColumnFor(name)?.Index ?? -1).FirstOrDefault(i => i >= 0, -1);
            int code = Column("ProductCode"), description = Column("Description"), quantity = Column("Quantity"), unit = Column("Measurement");
            int price = Column("UnitPrice", "UnitPriceExcludingGst"), priceInc = Column("UnitPriceIncludingGst");
            int total = Column("LineTotal", "LineTotalExcludingGst"), totalInc = Column("LineTotalIncludingGst");
            // Tax and special tax (2026-10-17): the cells as printed go to processing with the line, read for its flags.
            // With no special-tax column, an additional-fee column takes its place (its header says it isn't WET).
            int tax = Column("LineItemTax"), special = Column("LineItemSpecialTax", "LineItemAdditionalFees");
            // The discount cell keeps its "%" (or "$"): the number alone can't tell a percentage from an amount.
            int discount = Column("Discount");
            string? discountHeader = discount >= 0 ? table.Columns[discount].Header : null;
            string? specialHeader = special >= 0 ? table.Columns[special].Header : null;
            var cells = new Dictionary<Guid, LineTaxCells>();

            string Text(IReadOnlyList<string> row, int i) => i >= 0 ? row[i] : string.Empty;
            double Value(IReadOnlyList<string> row, int i) => i >= 0 ? LineItemTableDetector.ParseNumber(row[i]) ?? 0 : 0;

            var details = new List<InvoiceDetail>();
            foreach (var row in table.Rows)
            {
                // Continuation lines (a description wrapped onto a second line) carry no numbers: fold them into the item above.
                bool hasNumbers = new[] { quantity, price, priceInc, total, totalInc }.Any(i => i >= 0 && LineItemTableDetector.ParseNumber(row[i]) != null);
                if (!hasNumbers)
                {
                    if (details.Count > 0 && Text(row, description).Length > 0) details[^1].Description += " " + Text(row, description);
                    continue;
                }
                // Numbers with nothing naming an item are a totals line printed inside the table
                // ("38 | 304.34 Kgs | 1,978.21" under the only item, for example).
                if ((code >= 0 || description >= 0) && Text(row, code).Length == 0 && Text(row, description).Length == 0) continue;
                var detail = new InvoiceDetail
                {
                    ItemNumber = Text(row, code),
                    Description = Text(row, description),
                    Unit = Text(row, unit),
                    Quantity = Value(row, quantity),
                    TaxExclusiveUnitPrice = Value(row, price),
                    TaxInclusiveUnitPrice = Value(row, priceInc),
                    SubTotal = Value(row, total),
                    TaxExclusiveTotal = Value(row, total),
                    TaxInclusiveTotal = Value(row, totalInc),
                    DiscountPercentage = Value(row, discount),
                };
                // A tax column printing an amount ("4.55", not "GST" or "10%") gives the line's tax.
                if (tax >= 0 && !Text(row, tax).Contains('%') && LineItemTableDetector.ParseNumber(Text(row, tax)) is double taxAmount)
                    detail.TaxBasisAmount = taxAmount;
                details.Add(detail);
                if (tax >= 0 || special >= 0 || discount >= 0 || total >= 0)
                    cells[detail.UID] = new LineTaxCells(tax >= 0 ? Text(row, tax).Trim() : null, special >= 0 ? Text(row, special).Trim() : null, specialHeader,
                        totalInc >= 0 ? Text(row, totalInc).Trim() : null, discount >= 0 ? Text(row, discount).Trim() : null, discountHeader,
                        total >= 0 ? Text(row, total).Trim() : null);
            }

            var invoice = new InvoiceCTB
            {
                DocumentType = PdfDocumentType.INVOICE.ToString(),
                SupplierABN = Header(HeaderField.SupplierAbn),
                InvoiceNumber = Header(HeaderField.InvoiceNumber),
                TotalLines = Number(HeaderField.SubTotal),
                TotalTax = Number(HeaderField.TotalTax),
                TotalAmount = Number(HeaderField.TotalAmount),
                ImageFilePath = detection.PageIndex.ToString(CultureInfo.InvariantCulture),
                InvoiceDetails = details,
            };
            if (DateTime.TryParse(Header(HeaderField.InvoiceDate), CultureInfo.GetCultureInfo("en-AU"), DateTimeStyles.None, out var date))
                invoice.InvoiceDate = DateOnly.FromDateTime(date);
            // The engine's rule: no due date, or one before the invoice date, means the invoice date.
            invoice.PromisedDate = DateTime.TryParse(Header(HeaderField.DueDate), CultureInfo.GetCultureInfo("en-AU"), DateTimeStyles.None, out var due)
                && DateOnly.FromDateTime(due) >= invoice.InvoiceDate ? DateOnly.FromDateTime(due) : invoice.InvoiceDate;
            return (invoice, cells);
        }
    }

    /// <summary>
    /// The template engine for a generated template. It differs from <see cref="CustomisedInvoiceExtractor"/> in one
    /// way: it hands the template to the details extractor. The base class doesn't, so a template's row settings
    /// (row detection by font size, empty-area limit, row-height offset) are ignored, and the engine's own table
    /// search may replace the template's details rectangle. For a generated template that rectangle is the whole
    /// point, so the engine's table search is switched off.
    /// <para>Saved templates keep the base behaviour (the flag is for the auto path only).</para>
    /// </summary>
    public sealed class GeneratedTemplateExtractor : CustomisedInvoiceExtractor
    {
        private readonly bool _honourTemplateSettings;

        /// <param name="readerOptions">
        /// Options for the readers the engine opens, here and in its detector. Null: what saved templates use
        /// (<see cref="PdfReaders.DefaultOptions"/>).
        /// </param>
        public GeneratedTemplateExtractor(InvoicePageTemplate template, Stream document, bool honourTemplateSettings = true, PdfReaderOptions? readerOptions = null)
            : base(template, document, readerOptions)
        {
            _honourTemplateSettings = honourTemplateSettings;
            if (honourTemplateSettings) template.EnableAutoDetectDetailsTable = false;
            FillNullRegions(template.RootSection);
        }

        /// <summary>
        /// The default template leaves <c>Region</c> null on sections nothing was mapped to, and the engine reads
        /// <c>Region.IsEmpty</c> without a null check (the item-number section, on every row). The exception is
        /// swallowed per page, so a table without an item-code column would return no invoice at all.
        /// </summary>
        public static void FillNullRegions(InvoiceSection section)
        {
            section.Region ??= new SectionRegion();
            if (section.Children == null) return;
            foreach (var child in section.Children) FillNullRegions(child);
        }

        /// <summary>
        /// The engine skips a page it can't read an invoice number from. The number isn't needed to read the lines,
        /// and the caller has the detector's reading of it, so a page without one is let through.
        /// </summary>
        protected override string exInvoiceNumber(int pageIndex, InvoiceSection section, out bool isByPassCheckingEmptyInvoiceNumber)
        {
            string number = base.exInvoiceNumber(pageIndex, section, out isByPassCheckingEmptyInvoiceNumber);
            if (_honourTemplateSettings && string.IsNullOrWhiteSpace(number)) isByPassCheckingEmptyInvoiceNumber = true;
            return number;
        }

        protected override InvoiceDetailsExtractor GetDetailsExtractor() =>
            _honourTemplateSettings
                ? new GeneratedDetailsExtractor(_template.RootSection, GetTextExtractor(), _detector, TaxRate, _template)
                : base.GetDetailsExtractor();
    }

    /// <summary>
    /// The row scan for a generated template: the legacy scan with its bottom-left corrections switched on.
    /// Saved templates keep the legacy scan until the corrections are approved for them.
    /// </summary>
    public class GeneratedDetailsExtractor : CustomisedDetailsExtractor
    {
        public GeneratedDetailsExtractor(InvoiceSection root, IPdfTextReader reader, IInvoiceDetector detector, int taxRate, InvoicePageTemplate template)
            : base(root, reader, detector, taxRate, template) { }

        protected override bool RowSearchTakesLowestLine => true;

        // The details rectangle was detected on this very page, so it already ends at the last item row. Starting
        // at the bottom of the page instead lets footer text pass for a first line item, and the scan then stops
        // short of the table ("All claims to be made within 24 hours", for example).
        protected override float ScanStartOffset(RectangleF rectSectionInvoiceDetails) => 0f;

        /// <summary>
        /// Pages after the first: the table where it is on that page. The generated template has one details rectangle,
        /// detected on the first page, and a later page often starts its table higher (no totals block above it): on
        /// one sample's page 2 the table spans y 262–550 against page 1's 60–478, so items 14 and 15 fell outside it.
        /// The table detector runs on the page and the details section and its columns are moved to the rows it found
        /// for this page only (the columns keep their x positions); with no table found the first page's rectangle stays.
        /// <para>Measured against the AI's line counts (2026-10-17, 410 multi-page files): exact 169 → 194 (+29 / −4); requiring High confidence removed the overshoots.</para>
        /// </summary>
        public override IList<InvoiceDetail> ExtractDetails(int pageIndex)
        {
            if (pageIndex == 0 || section?.Region == null || section.Region.IsEmpty || textExtractor == null) return base.ExtractDetails(pageIndex);
            DetectedTable? table;
            try { table = LineItemTableDetector.Detect(textExtractor, pageIndex); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { table = null; }
            // Only a confidently found table: on a page without one the detector can take the totals and terms block for
            // a table (seen at Medium confidence), and its rows would be read as items.
            if (table == null || table.Rows.Count == 0 || table.Confidence != DetectionConfidence.High) return base.ExtractDetails(pageIndex);

            var first = section.Region.RectangleF;
            var here = table.TableRegion;
            if (Math.Abs(here.Y - first.Y) < 1 && Math.Abs(here.Height - first.Height) < 1) return base.ExtractDetails(pageIndex);

            var saved = new List<(InvoiceSection Section, SectionRegion Region)>();
            void Move(InvoiceSection s)
            {
                if (s.Region != null && !s.Region.IsEmpty)
                {
                    var r = s.Region.RectangleF;
                    // A column spanning the table takes the page's rows; anything else moves with the table.
                    var moved = Math.Abs(r.Y - first.Y) < 1 && Math.Abs(r.Height - first.Height) < 1
                        ? new RectangleF(r.X, here.Y, r.Width, here.Height)
                        : new RectangleF(r.X, r.Y + (here.Y - first.Y), r.Width, r.Height);
                    saved.Add((s, s.Region));
                    s.Region = new SectionRegion(moved);
                }
                foreach (var child in s.Children) Move(child);
            }
            Move(section);
            try { return base.ExtractDetails(pageIndex); }
            finally { foreach (var (s, region) in saved) s.Region = region; }
        }
    }
}
