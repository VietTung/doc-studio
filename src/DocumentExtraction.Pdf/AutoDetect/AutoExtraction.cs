using System.Drawing;
using System.Globalization;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Pdf.Template.CustomisedExtractors;
using DocumentExtraction.Pdf.TemplateSelection;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;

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

        /// <summary>The same document's tables on its later pages (<see cref="AutoExtraction.DetectDocument"/>).</summary>
        public IReadOnlyList<DetectedTable> MoreTables { get; init; } = Array.Empty<DetectedTable>();

        /// <summary>The page is in yen: its amounts have no cents.</summary>
        public bool WholeAmounts { get; init; }

        /// <summary>The tax per rate printed under the lines. It counts only in a country that has several rates (<see cref="AutoExtraction.ForRegion"/>).</summary>
        public IReadOnlyList<TaxSubtotal> TaxSummary { get; init; } = Array.Empty<TaxSubtotal>();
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
    /// <param name="DetectorLineCount">Item rows with a price or a total that the detector saw in the document.</param>
    public sealed record AutoExtractResult(
        AutoDetectResult Detection,
        AutoExtractSource Source,
        IReadOnlyList<InvoiceCTB> Invoices,
        string Info,
        int EngineLineCount = 0,
        int DetectorLineCount = 0,
        IReadOnlyDictionary<Guid, LineTaxCells>? LineTaxCells = null,
        int TaxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS,
        IRegionPack? Pack = null)
    {
        /// <summary>The invoices in the internal extraction shape, with their line-item tax flags (plan extraction-shape-and-tax-flags).</summary>
        public List<ExtractedInvoice> ExtractedInvoices() => 
            InternalExtractionBuilder.From(Invoices, LineTaxCells, TaxRate / 100.0, Pack, Invoices.Count == 1 ? Detection.TaxSummary : null);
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

            // Only a horizontal table can be a template: the engine reads rows.
            var template = AutoTemplateBuilder.Build(table is { Layout: TableLayout.Horizontal } ? table : null, fields, docType);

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
                warnings.Add(NotFound(field));
            }
            foreach (string item in template.NotRepresentable) warnings.Add("Detected but not put in the template: " + item + ".");

            var rows = pageIndex < reader.GetPageCount() ? LineItemTableDetector.BuildRows(reader.ExtractWordInfos(pageIndex)) : new List<LineItemTableDetector.Row>();
            bool wholeAmounts = EastAsianText.HasWholeAmounts(rows);
            // A table that doesn't check out may be the totals themselves.
            float bottom = ChecksOut(table) ? table!.TableRegion.Y : float.MaxValue;
            return new AutoDetectResult(pageIndex, table, fields, template, warnings, kind)
            {
                WholeAmounts = wholeAmounts,
                TaxSummary = TaxSummaryDetector.Detect(rows.Where(r => r.Y < bottom), wholeAmounts),
            };
        }

        /// <summary>
        /// What one document of several pages holds: the first page with a table that checks out is the one the template is
        /// made from, later tables are added to it, and the totals are those printed at or after the last table.
        /// </summary>
        /// <param name="pageAt">The detection of a page (0-based in the file), when the caller already has it.</param>
        public static AutoDetectResult DetectDocument(IPdfTextReader reader, PdfPages pages, Func<int, AutoDetectResult>? pageAt = null)
        {
            pageAt ??= index => Detect(reader, index);
            var all = Enumerable.Range(pages.First, Math.Max(1, pages.Count)).Select(pageAt).ToList();
            if (all.Count == 1) return all[0];

            var main = all.FirstOrDefault(p => ChecksOut(p.Table)) ?? all.FirstOrDefault(p => p.FoundTable) ?? all[0];
            // On a page without a table the totals or the terms can pass for one, so a later table has to check out too,
            // or be the next page of a list that has no quantities to check.
            var later = all.Where(p => p.PageIndex > main.PageIndex
                && (ChecksOut(p.Table) || (p.FoundTable && p.Table!.Layout == TableLayout.ServiceBlock && main.Table?.Layout == TableLayout.ServiceBlock))).ToList();
            int lastTable = later.Count > 0 ? later[^1].PageIndex : main.PageIndex;

            var fields = new List<DetectedHeaderField>();
            foreach (var field in Enum.GetValues<HeaderField>().Where(f => !HeaderFieldDetector.IsTotal(f)))
            {
                var hit = all.OrderBy(p => p == main ? 0 : 1).SelectMany(p => p.HeaderFields).FirstOrDefault(f => f.Field == field);
                if (hit != null) fields.Add(hit);
            }
            IReadOnlyList<DetectedHeaderField> Totals(AutoDetectResult page)
            {
                var found = page.HeaderFields;
                if (!ChecksOut(page.Table) && found.All(f => f.Field != HeaderField.TotalAmount)) found = HeaderFieldDetector.Detect(reader, page.PageIndex, null, page.Kind);
                return found.Where(f => HeaderFieldDetector.IsTotal(f.Field)).ToList();
            }
            var totals = all.Where(p => p.PageIndex >= lastTable).Select(Totals).FirstOrDefault(t => t.Any(f => f.Field == HeaderField.TotalAmount));
            fields.AddRange(totals ?? main.HeaderFields.Where(f => HeaderFieldDetector.IsTotal(f.Field)));

            // What is missing on the main page may stand on another one.
            var warnings = main.Warnings.Where(w => !fields.Any(f => w == NotFound(f.Field))).ToList();
            var kind = all.Select(p => p.Kind).FirstOrDefault(k => k != PdfDocumentType.UNKNOWN, PdfDocumentType.UNKNOWN);
            return main with
            {
                HeaderFields = fields, Kind = kind, Warnings = warnings, MoreTables = later.Select(p => p.Table!).ToList(),
                TaxSummary = all.Where(p => p.PageIndex >= lastTable).Select(p => p.TaxSummary).FirstOrDefault(s => s.Count > 0) ?? Array.Empty<TaxSubtotal>(),
            };
        }

        /// <summary>
        /// The detection as a country's documents are read. Where tax is checked by rate, a total tax that was not found, or is
        /// only that of one rate, becomes the sum of the printed ones; elsewhere the summary per rate is not used.
        /// </summary>
        public static AutoDetectResult ForRegion(AutoDetectResult detection, IRegionPack pack, DateOnly date)
        {
            if (detection.TaxSummary.Count == 0) return detection;
            if (!pack.TaxesByRate) return detection with { TaxSummary = Array.Empty<TaxSubtotal>() };

            var rules = pack.RatesOn(date).Where(r => !r.IsExcise).ToList();
            var summary = detection.TaxSummary.Select(s => rules.Any(r => r.Code == s.Code && r.RatePercent == s.RatePercent) ? s
                : s with { Code = rules.FirstOrDefault(r => r.RatePercent == s.RatePercent)?.Code ?? "TAX" }).ToList();
            var fields = detection.HeaderFields.ToList();
            var taxes = summary.Where(s => s.RatePercent != 0).Select(s => s.TaxAmount).OfType<decimal>().ToList();
            int at = fields.FindIndex(f => f.Field == HeaderField.TotalTax);
            decimal? read = at < 0 ? null : (decimal?)LineItemTableDetector.ParseNumber(fields[at].Value);
            if (taxes.Count > 0 && (read == null || (taxes.Count > 1 && taxes.Contains(read.Value))))
            {
                string sum = taxes.Sum().ToString(detection.WholeAmounts ? "0" : "0.00", CultureInfo.InvariantCulture);
                if (at >= 0) fields[at] = fields[at] with { Value = sum };
                else fields.Add(new DetectedHeaderField(HeaderField.TotalTax, "Sum of the tax per rate", sum, RectangleF.Empty) { PageIndex = detection.PageIndex });
            }
            return detection with { TaxSummary = summary, HeaderFields = fields };
        }

        /// <summary>True when most of the table's rows that can be checked multiply out.</summary>
        internal static bool ChecksOut(DetectedTable? table) => table is { PassedRows: > 0 } && table.PassedRows >= 0.8 * table.CheckableRows;

        private static string NotFound(HeaderField field) => $"{Describe(field)} was not found on this page.";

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
        /// <param name="pages">One document's pages (<see cref="AttachmentSegmenter"/>); the result is then one invoice at most. Null: the whole file, detected on its first page.</param>
        /// <param name="detected">What <see cref="DetectDocument"/> found on <paramref name="pages"/>, when the caller already has it.</param>
        /// <param name="pack">The document's country, for the rates its lines may have.</param>
        public static AutoExtractResult Extract(byte[] pdf, int taxRate = ApplicationConstant.DEFAULT_TAX_RATE.AUS, CultureInfo? culture = null,
            string? abn = null, bool honourTemplateSettings = true, CancellationToken cancellationToken = default,
            PdfPages? pages = null, AutoDetectResult? detected = null, IRegionPack? pack = null)
        {
            AutoDetectResult detection;
            if (detected != null) detection = detected;
            else
                using (var reader = PdfReaders.Open(pdf, ReaderOptions))
                    detection = pages is { } document ? DetectDocument(reader, document) : Detect(reader, 0, "INVOICE", abn);
            culture ??= CultureInfo.GetCultureInfo("en-AU");

            if (!detection.FoundTable)
                return new AutoExtractResult(detection, AutoExtractSource.None, Array.Empty<InvoiceCTB>(), "No line-items table was found, so there is nothing to extract.");

            var (fromDetector, detectorCells) = FromDetector(detection, culture);
            bool? pricesWithTax = FillFreightAndDiscount(fromDetector, detection, taxRate);
            SetKind(fromDetector, detection.Kind);
            int detectorLines = PricedLines(fromDetector);
            int engineLines = 0;
            if (detection.Table!.Layout != TableLayout.Horizontal || detection.MoreTables.Any(t => t.Layout != TableLayout.Horizontal))
                return new AutoExtractResult(detection, AutoExtractSource.Detector, new[] { fromDetector },
                    detection.Table.Layout == TableLayout.Transposed ? "The field names stand down the side of the table, so the detector read it."
                        : "The lines have no quantity and price columns, so the detector read them.", 0, detectorLines, detectorCells, taxRate, pack);

            if (detection.WholeAmounts)
                return new AutoExtractResult(detection, AutoExtractSource.Detector, new[] { fromDetector },
                    "The template engine knows an amount by its cents, and yen have none, so the detector read the lines.", 0, detectorLines, detectorCells, taxRate, pack);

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
                var options = honourTemplateSettings ? ReaderOptions : pages != null ? PdfReaders.DefaultOptions : null;
                using var extractor = new GeneratedTemplateExtractor(template, stream, honourTemplateSettings, pages == null ? options : options! with { Pages = pages })
                {
                    TaxRate = taxRate,
                    CultureInfo = culture,
                    OneDocument = pages is { Count: > 1 },
                    DocumentNumber = detectedNumber,
                    FirstTablePage = pages is { } range ? detection.PageIndex - range.First : 0,
                };
                var result = extractor.ExtractPDF(cancellationToken);
                var invoices = result.invoices?.ToList() ?? new List<InvoiceCTB>();
                engineLines = invoices.Sum(i => i.InvoiceDetails?.Count ?? 0);
                // Lines that add up to the total look tax-inclusive to the engine, which doesn't know of a discount as large as
                // the tax (150 + 15 tax - 15 discount): it then takes tax out of prices that have none.
                bool wrongBasis = fromDetector.TotalDiscount != 0 && pricesWithTax == false && invoices.Count == 1
                    && !Near(invoices[0].InvoiceDetails.Sum(d => d.TaxExclusiveTotal), fromDetector.InvoiceDetails.Sum(d => d.SubTotal));
                if (result.IsSuccess && engineLines >= detectorLines && engineLines > 0 && (pages == null || invoices.Count == 1) && !wrongBasis)
                {
                    if (placeholderAbn) foreach (var invoice in invoices.Where(i => i.SupplierABN == PlaceholderAbn)) invoice.SupplierABN = string.Empty;
                    // The engine widens the ABN region when it reads it and can bring a neighbouring line along
                    // (a suburb and postcode above the number, for example). The detector already read the 11 digits.
                    string? detectedAbn = detection.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.SupplierAbn)?.Value;
                    if (detectedAbn != null) foreach (var invoice in invoices) invoice.SupplierABN = detectedAbn;
                    // The engine is let through without an invoice number (see GeneratedTemplateExtractor).
                    foreach (var invoice in invoices.Where(i => string.IsNullOrWhiteSpace(i.InvoiceNumber))) invoice.InvoiceNumber = detectedNumber ?? string.Empty;
                    FillDates(invoices, detection, culture);
                    if (invoices.Count == 1)
                    {
                        FillTotals(invoices[0], detection);
                        FillFreightAndDiscount(invoices[0], detection, taxRate);
                    }
                    if (pages is { First: > 0 } offset)
                        foreach (var invoice in invoices) invoice.ImageFilePath = offset.First.ToString(CultureInfo.InvariantCulture);
                    foreach (var invoice in invoices) SetKind(invoice, detection.Kind);
                    return new AutoExtractResult(detection, AutoExtractSource.Engine, invoices, "Success", engineLines, detectorLines, extractor.LineTaxCells, taxRate, pack);
                }
                engineInfo = wrongBasis
                    ? "The template engine took tax out of the prices, but the printed totals show they have none."
                    : result.IsSuccess && engineLines > 0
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

            return new AutoExtractResult(detection, AutoExtractSource.Detector, new[] { fromDetector },
                engineInfo + " These line items are the detector's own reading of the table, not the engine's.", engineLines, detectorLines, detectorCells, taxRate, pack);
        }

        /// <summary>
        /// The line items the detector reads in the document that the engine would keep: the measure an engine result is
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

        /// <summary>The printed invoice date; null when there is none or it is no date in this culture.</summary>
        public static DateOnly? IssueDate(AutoDetectResult detection, CultureInfo culture) =>
            DateTimeHelper.TryParseDate(detection.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.InvoiceDate)?.Value, culture, out var date) ? date : null;

        /// <summary>
        /// The detector's dates where the engine fell back to its defaults: today for an invoice date it couldn't read, the
        /// invoice date for a due date (the engine reads only some date forms; the detector also reads "21 April 2025").
        /// </summary>
        private static void FillDates(IEnumerable<InvoiceCTB> invoices, AutoDetectResult detection, CultureInfo culture)
        {
            DateOnly? Detected(HeaderField f) =>
                DateTimeHelper.TryParseDate(detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value, culture, out var d) ? d : null;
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
        /// Freight and a discount printed among the totals, when the printed figures prove what they are: the lines less the
        /// discount, with the freight and the tax, give the total. Tax on the freight is told from the printed tax. Anything
        /// else is left alone, and the totals then don't balance: a person looks at it. A "total discount" that sums up the
        /// lines' own discounts proves nothing, as the lines are after them.
        /// </summary>
        /// <returns>Whether the lines' prices include tax; null when nothing was proven.</returns>
        internal static bool? FillFreightAndDiscount(InvoiceCTB invoice, AutoDetectResult detection, int taxRate)
        {
            double Detected(HeaderField f) => LineItemTableDetector.ParseNumber(detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value ?? string.Empty) ?? 0;
            double total = Detected(HeaderField.TotalAmount), tax = Detected(HeaderField.TotalTax), rate = taxRate / 100.0;
            double freight = Math.Max(0, Detected(HeaderField.Freight)), discount = Math.Abs(Detected(HeaderField.Discount)); // printed with a minus or without
            if (total <= 0 || invoice.TaxExclusiveFreight != 0 || invoice.TaxInclusiveFreight != 0 || invoice.TotalDiscount != 0) return null;
            double lines = FromDetector(detection).Invoice.InvoiceDetails.Sum(d => d.SubTotal != 0 ? d.SubTotal : d.TaxInclusiveTotal);

            return (freight > 0 && discount > 0 ? Fit(freight, discount) : null) ?? (freight > 0 ? Fit(freight, 0) : null) ?? (discount > 0 ? Fit(0, discount) : null);

            bool? Fit(double freight, double discount)
            {
                // Tax in whole yen is up to one off, and not more than that.
                bool Near(double a, double b) => Math.Abs(a - b) <= (detection.WholeAmounts ? 1.01 : 0.05);
                double goods = lines - discount;
                bool withTax = false;
                // Without tax: goods + freight + tax = total.
                if (Near(goods + freight + tax, total))
                {
                    if (freight > 0)
                    {
                        // The discount comes off before the tax, or after it: then the tax is that on the full lines.
                        bool taxed = Near(tax, rate * (goods + freight)) || Near(tax, rate * (lines + freight));
                        if (!taxed && !Near(tax, rate * goods) && !Near(tax, rate * lines)) return null;
                        (invoice.TaxExclusiveFreight, invoice.TaxInclusiveFreight) = (freight, taxed ? Math.Round(freight * (1 + rate), 2) : freight);
                    }
                }
                // With tax: goods + freight = total, which includes the tax.
                else if (tax > 0 && Near(goods + freight, total) && Near(tax, total * rate / (1 + rate)))
                {
                    if (freight > 0) (invoice.TaxExclusiveFreight, invoice.TaxInclusiveFreight) = (Math.Round(freight / (1 + rate), 2), freight);
                    discount = Math.Round(discount / (1 + rate), 2);
                    withTax = true;
                }
                else return null;

                // The engine doesn't know the discount and may have put its own sums in place of the printed totals.
                if (discount > 0) (invoice.TotalDiscount, invoice.TotalAmount, invoice.TotalTax) = (discount, total, tax);
                return withTax;
            }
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
        private static (InvoiceCTB Invoice, Dictionary<Guid, LineTaxCells> Cells) FromDetector(AutoDetectResult detection, CultureInfo? culture = null)
        {
            string Header(HeaderField f) => detection.HeaderFields.FirstOrDefault(x => x.Field == f)?.Value ?? string.Empty;
            double Number(HeaderField f) => LineItemTableDetector.ParseNumber(Header(f)) ?? 0;

            var cells = new Dictionary<Guid, LineTaxCells>();
            var details = new List<InvoiceDetail>();
            foreach (var table in detection.MoreTables.Prepend(detection.Table!)) AddLines(table, details, cells);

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
            culture ??= CultureInfo.GetCultureInfo("en-AU");
            if (DateTimeHelper.TryParseDate(Header(HeaderField.InvoiceDate), culture, out var date))
                invoice.InvoiceDate = date;
            // The engine's rule: no due date, or one before the invoice date, means the invoice date.
            invoice.PromisedDate = DateTimeHelper.TryParseDate(Header(HeaderField.DueDate), culture, out var due)
                && due >= invoice.InvoiceDate ? due : invoice.InvoiceDate;
            return (invoice, cells);
        }

        private static void AddLines(DetectedTable table, List<InvoiceDetail> details, Dictionary<Guid, LineTaxCells> cells)
        {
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

            string Text(IReadOnlyList<string> row, int i) => i >= 0 ? row[i] : string.Empty;
            double Value(IReadOnlyList<string> row, int i) => i >= 0 ? LineItemTableDetector.ParseNumber(row[i]) ?? 0 : 0;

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
                // An amount without a quantity and a price is calculated as one of it, and marked: nothing on the line confirms it.
                bool amountOnly = table.Layout == TableLayout.ServiceBlock && detail.Quantity == 0 && detail.TaxExclusiveUnitPrice == 0;
                if (amountOnly) (detail.Quantity, detail.TaxExclusiveUnitPrice) = (1, detail.SubTotal);
                details.Add(detail);
                if (tax >= 0 || special >= 0 || discount >= 0 || total >= 0)
                    cells[detail.UID] = new LineTaxCells(tax >= 0 ? Text(row, tax).Trim() : null, special >= 0 ? Text(row, special).Trim() : null, specialHeader,
                        totalInc >= 0 ? Text(row, totalInc).Trim() : null, discount >= 0 ? Text(row, discount).Trim() : null, discountHeader,
                        total >= 0 ? Text(row, total).Trim() : null, amountOnly);
            }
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

        /// <summary>All pages belong to one document: each gets <see cref="DocumentNumber"/>, which is how the engine joins pages.</summary>
        public bool OneDocument { get; init; }
        public string? DocumentNumber { get; init; }
        /// <summary>The page the template was made from; earlier ones have no line items.</summary>
        public int FirstTablePage { get; init; }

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
            if (OneDocument)
            {
                isByPassCheckingEmptyInvoiceNumber = true;
                return DocumentNumber ?? string.Empty;
            }
            if (_honourTemplateSettings && string.IsNullOrWhiteSpace(number)) isByPassCheckingEmptyInvoiceNumber = true;
            return number;
        }

        protected override InvoiceDetailsExtractor GetDetailsExtractor() =>
            _honourTemplateSettings
                ? new GeneratedDetailsExtractor(_template.RootSection, GetTextExtractor(), _detector, TaxRate, _template) { FirstTablePage = FirstTablePage }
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

        /// <summary>The page the details rectangle was detected on.</summary>
        public int FirstTablePage { get; init; }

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
            if (pageIndex < FirstTablePage) return new List<InvoiceDetail>();
            if (pageIndex == FirstTablePage || section?.Region == null || section.Region.IsEmpty || textExtractor == null) return base.ExtractDetails(pageIndex);
            DetectedTable? table;
            try { table = LineItemTableDetector.Detect(textExtractor, pageIndex); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { table = null; }
            // Only a confidently found table: on a page without one the detector can take the totals and terms block for
            // a table (seen at Medium confidence), and its rows would be read as items.
            if (table is not { Rows.Count: > 0, Confidence: DetectionConfidence.High, Layout: TableLayout.Horizontal }) return base.ExtractDetails(pageIndex);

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
