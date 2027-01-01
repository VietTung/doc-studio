using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;
using static DocumentExtraction.Tests.SampleInvoiceGenerator;
using static DocumentExtraction.Tests.SampleLayoutGenerator;

namespace DocumentExtraction.Tests
{
    /// <summary>Several documents in one file, tables on their side, service bills, freight and statements.</summary>
    [TestFixture]
    public sealed class LayoutTests
    {
        private static readonly DocumentPipeline Pipeline = new(new InvoiceReconciler(NullLogger<InvoiceReconciler>.Instance));
        private static readonly Item A = new("Sample Product A", 10, 10), B = new("Sample Product B", 2, 25), C = new("Sample Product C", 3, 30);
        private static readonly string[] Letter = { "Dear customer,", "Please find our documents enclosed.", "Kind regards, the Sample Supplier team" };

        private static Task<DocumentBundle> RunAsync(params Page[] pages) => RunAsync(BuildA4Pages(pages));
        private static Task<DocumentBundle> RunAsync(byte[] pdf) => Pipeline.RunAsync(pdf, "document.pdf", ProcessingRegion.Resolve("AUS", 10));
        private static Page Invoice(string number, params Item[] items) => InvoicePage(number, items, items);

        private static string Why(DocumentPipelineResult result) => string.Join("; ", result.Failures.Select(f => $"{f.Check}: {f.Message}"));
        private static string Pages(DocumentBundle bundle) => string.Join(" ", bundle.Segments.Select(s => s.Pages.Count == 1 ? $"{s.Pages.StartPage}" : $"{s.Pages.StartPage}-{s.Pages.EndPage}"));
        private static bool Doubtful(DocumentPipelineResult result) => result.Decision == GateDecision.ManualReview && result.Failures.Any(f => f.Check == AcceptanceCheck.DocumentBoundary);

        // ── The phase's verification gate ─────────────────────────────────────────────────────────

        [Test]
        public async Task TheMixedFile()
        {
            var bundle = await RunAsync(MixedDocumentsSample());

            Assert.That(Pages(bundle), Is.EqualTo("1 2-3 4"));
            Assert.That(bundle.Segments.Select(s => s.PredictedKind), Is.EqualTo(new[] { DocumentKind.Statement, DocumentKind.Invoice, DocumentKind.Invoice }));
            Assert.That(bundle.Results.Select(r => r.Decision), Is.All.EqualTo(GateDecision.Accepted), string.Join(" | ", bundle.Results.Select(Why)));
            Assert.That(bundle.Results.Select(r => r.Statement?.Confidence.Confidence ?? r.Reconciliation!.Confidence.Confidence), Is.All.GreaterThanOrEqualTo(0.95));
            var first = (TransactionDocument)bundle.Results[1].Document!;
            Assert.That(first.Lines, Has.Count.EqualTo(14));
            Assert.That(first.Totals.GrandTotal!.Page, Is.EqualTo(3), "the totals are on its second page");
            // The statement agrees with the invoices in the same file.
            var entries = ((StatementDocument)bundle.Results[0].Document!).Entries;
            Assert.That(entries.Where(e => e.Type == StatementEntryType.Invoice).Select(e => (e.DocNumber!.Value, e.Amount.Value)),
                Is.EqualTo(bundle.Results.Skip(1).Select(r => (((TransactionDocument)r.Document!).Number!.Value, r.Reconciliation!.Totals.GrandTotal))));
        }

        [Test]
        public async Task ATransposedTable()
        {
            var result = (await RunAsync(TransposedSample())).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Confidence.Confidence, Is.GreaterThanOrEqualTo(0.95));
            Assert.That(result.Document!.Source, Is.EqualTo(ExtractionSource.DeterministicTransposed));
            Assert.That(((TransactionDocument)result.Document).Lines.Select(l => (l.ItemCode!.Value, l.Quantity!.Value, l.LineTotal!.Value)),
                Is.EqualTo(new[] { ("SMP-E1", 4m, 250m), ("SMP-E2", 12m, 99m), ("SMP-E3", 2m, 290m) }));
        }

        [Test]
        public async Task AServiceBill()
        {
            var result = (await RunAsync(ServiceBillSample())).Results.Single();
            var document = (TransactionDocument)result.Document!;

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Confidence.Confidence, Is.GreaterThanOrEqualTo(0.95));
            Assert.That(document.Source, Is.EqualTo(ExtractionSource.DeterministicService));
            Assert.That(document.Lines.Select(l => (l.Kind, l.Quantity!.Value, l.UnitPrice!.Value)),
                Is.EqualTo(new[] { (LineKind.Service, 12m, 45m), (LineKind.Service, 2m, 80m), (LineKind.Usage, 320m, 0.30m) }));
            Assert.That(document.Period, Is.EqualTo(new ServicePeriod(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))));
        }

        [Test]
        public async Task AStatement()
        {
            var result = (await RunAsync(StatementSample())).Results.Single();
            var statement = (StatementDocument)result.Document!;

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Statement!.Confidence.Confidence, Is.EqualTo(1));
            Assert.That(statement.AccountNumber, Is.EqualTo("ACC-0042"));
            Assert.That(statement.StatementDate!.Value, Is.EqualTo(new DateOnly(2026, 10, 31)));
            Assert.That((statement.OpeningBalance!.Value, statement.ClosingBalance!.Value), Is.EqualTo((187m, 407m)));
            Assert.That(statement.Entries.Select(e => (e.Type, e.Amount.Value)), Is.EqualTo(new[]
            {
                (StatementEntryType.Invoice, 165m), (StatementEntryType.Invoice, 220m), (StatementEntryType.Payment, -110m), (StatementEntryType.CreditNote, -55m),
            }));
            Assert.That(statement.Aging, Is.EqualTo(new AgingSummary(330, 77, 0, 0)));
        }

        // ── Where documents start and end ─────────────────────────────────────────────────────────

        private static IEnumerable<TestCaseData> ClearBoundaries()
        {
            TestCaseData Case(string name, string pages, params Page[] file) => new TestCaseData(file, pages).SetArgDisplayNames(name);
            yield return Case("two numbers", "1 2", Invoice("D-1001", A, B), Invoice("D-1002", C));
            yield return Case("an invoice and a credit note", "1 2", Invoice("D-1001", A, B), InvoicePage("CN-1001", new[] { A }, new[] { A }, "CREDIT NOTE"));
            yield return Case("the same number on two pages", "1-2", InvoicePage("D-1001", new[] { A, B }, null), InvoicePage("D-1001", new[] { C }, new[] { A, B, C }));
            yield return Case("a second page without a heading", "1-2", InvoicePage("D-1001", new[] { A, B }, null), InvoicePage("", new[] { C }, new[] { A, B, C }, "", "", labelled: false));
            yield return Case("totals alone on the second page", "1-2", InvoicePage("D-1001", new[] { A, B, C }, null), InvoicePage("", Array.Empty<Item>(), new[] { A, B, C }, "", "", labelled: false));
            yield return Case("page numbers on a second page without a number", "1-2",
                InvoicePage("D-1001", new[] { A, B }, null, footer: "Page 1 of 2"), InvoicePage("", new[] { C }, new[] { A, B, C }, footer: "Page 2 of 2"));
            yield return Case("terms on the back", "1-2", Invoice("D-1001", A, B), TextPage("Terms and conditions", "Goods remain our property until paid in full."));
            yield return Case("two suppliers", "1 2", Invoice("D-1001", A, B), InvoicePage("X-77", new[] { C }, new[] { C }, abn: "61 000 000 002"));
        }

        [TestCaseSource(nameof(ClearBoundaries))]
        public async Task AClearBoundaryIsAccepted(Page[] file, string pages)
        {
            var bundle = await RunAsync(file);
            Assert.That(Pages(bundle), Is.EqualTo(pages), string.Join(" | ", bundle.Segments.SelectMany(s => s.Signals)));
            Assert.That(bundle.Results.Select(r => r.Decision), Is.All.EqualTo(GateDecision.Accepted), string.Join(" | ", bundle.Results.Select(Why)));
        }

        private static IEnumerable<TestCaseData> UnclearBoundaries()
        {
            TestCaseData Case(string name, string pages, string doubtful, params Page[] file) => new TestCaseData(file, pages, doubtful).SetArgDisplayNames(name);
            yield return Case("line items after the total, no heading", "1 2", "1 2", Invoice("D-1001", A, B), InvoicePage("", new[] { C }, new[] { C }, "", "", labelled: false));
            yield return Case("titles without numbers", "1 2", "1 2", Invoice("", A, B), Invoice("", C));
            yield return Case("a copy", "1 2", "1 2", Invoice("D-1001", A, B), Invoice("D-1001", A, B));
            yield return Case("one number, each page 1 of 1", "1 2", "1 2",
                InvoicePage("D-1001", new[] { A }, new[] { A }, footer: "Page 1 of 1"), InvoicePage("D-1001", new[] { C }, new[] { C }, footer: "Page 1 of 1"));
            yield return Case("a number after none", "1 2", "1 2", Invoice("", A, B), Invoice("D-1002", C));
            yield return Case("a scan between two pages of one invoice", "1 2 3", "1 3",
                InvoicePage("D-1001", new[] { A, B }, null), ScanPage(), InvoicePage("D-1001", new[] { C }, new[] { A, B, C }));
            yield return Case("another tax number without a heading", "1 2", "1 2", Invoice("D-1001", A, B), InvoicePage("", new[] { C }, null, "", "61 000 000 002", labelled: false));
        }

        /// <summary>Never joined and never accepted: a person decides.</summary>
        [TestCaseSource(nameof(UnclearBoundaries))]
        public async Task AnUnclearBoundaryGoesToReview(Page[] file, string pages, string doubtful)
        {
            var bundle = await RunAsync(file);
            Assert.That(Pages(bundle), Is.EqualTo(pages), string.Join(" | ", bundle.Segments.SelectMany(s => s.Signals)));
            Assert.That(string.Join(" ", bundle.Results.Where(Doubtful).Select(r => r.SegmentIndex + 1)), Is.EqualTo(doubtful));
            Assert.That(bundle.Results.Select(r => r.Decision), Has.None.EqualTo(GateDecision.Accepted));
        }

        [Test]
        public async Task ALetterNeedsNobodyUnlessItNamesAnAmount()
        {
            var plain = await RunAsync(TextPage(Letter), Invoice("D-1001", A, B));
            Assert.That(plain.Results.Select(r => r.Decision), Is.EqualTo(new[] { GateDecision.Ignored, GateDecision.Accepted }));

            var amount = await RunAsync(TextPage(Letter.Append("You still owe us 1,250.00 from last year.").ToArray()), Invoice("D-1001", A, B));
            Assert.That(amount.Results.Select(r => r.Decision), Is.EqualTo(new[] { GateDecision.ManualReview, GateDecision.Accepted }));

            var alone = await RunAsync(TextPage(Letter));
            Assert.That(alone.Results.Single().Decision, Is.EqualTo(GateDecision.ManualReview));
        }

        // ── Transposed ────────────────────────────────────────────────────────────────────────────

        [Test]
        public async Task ATransposedTableOfOneItem()
        {
            var result = (await RunAsync(TransposedPage("D-2001", new Item("Sample Product E1", 4, 62.50m)))).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Lines.Single().Quantity, Is.EqualTo(4));
        }

        [Test]
        public async Task AMisprintInATransposedTable()
        {
            var result = (await RunAsync(TransposedPage("D-2002", new Item("E1", 4, 62.50m), new Item("E2", 12, 8.25m), new Item("E3", 3, 10), new Item("E4", 5, 10), new Item("E5", 2, 145, 300)))).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.ManualReview));
        }

        // ── Services ──────────────────────────────────────────────────────────────────────────────

        [TestCase("Service", "Hours", "Hourly Rate", "Amount", LineKind.Service)]
        [TestCase("Description", "Hrs", "Rate", "Total", LineKind.Service)]
        [TestCase("Description", "Usage", "Tariff", "Amount", LineKind.Usage)]
        [TestCase("Particulars", "kWh", "Rate", "Amount", LineKind.Usage)]
        public async Task AServiceTable(string a, string b, string c, string d, LineKind kind)
        {
            var texts = Heading("SAMPLE SUPPLIER F PTY LTD", "TAX INVOICE", "42 000 000 003", ("Invoice Number:", "D-3001"), ("Invoice Date:", "31/10/2026"));
            float y = Table(texts, 585, new float[] { 48, 300, 390, 485 }, new[] { new[] { a, b, c, d }, new[] { "First sample service", "12", "45.00", "540.00" }, new[] { "Second sample service", "3", "20.00", "60.00" } });
            Totals(texts, y - 24, ("Sub Total:", 600), ("GST:", 60), ("Total Amount:", 660));
            var result = (await RunAsync(new Page(texts))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(((TransactionDocument)result.Document!).Lines.Select(l => l.Kind), Is.All.EqualTo(kind));
        }

        /// <summary>Nothing on such a line confirms its amount: shown as not printed, and the confidence stays at 0.90.</summary>
        [Test]
        public async Task AmountsAlone()
        {
            var result = (await RunAsync(ServicePage("D-3002", new[] { "Description", "Amount" }, ("Garden maintenance, October", 300), ("Call-out fee", 80)))).Results.Single();
            var lines = ((TransactionDocument)result.Document!).Lines;

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Confidence.Confidence, Is.EqualTo(0.9));
            Assert.That(lines.Select(l => (l.Kind, l.Quantity, l.UnitPrice, l.LineTotal!.Value)), Is.EqualTo(new[]
            {
                (LineKind.Service, (Extracted<decimal>?)null, (Extracted<decimal>?)null, 300m), (LineKind.Fee, null, null, 80m),
            }));
        }

        [Test]
        public async Task LinesWithoutAHeader()
        {
            var result = (await RunAsync(ServicePage("D-3003", null, ("Monthly cleaning: 12 hrs @ $45.00/hr", 540), ("Carpet cleaning: 2 hrs @ $60.00/hr", 120)))).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Lines.Select(l => l.Quantity), Is.EqualTo(new[] { 12m, 2m }));
        }

        /// <summary>12 x 45 is 540, whatever the totals add up to.</summary>
        [Test]
        public async Task ARateThatDoesNotGiveTheAmount()
        {
            var result = (await RunAsync(ServicePage("D-3004", new[] { "Description", "Amount" }, ("Cleaning: 12 hrs @ $45.00/hr", 560), ("Windows: 2 visits @ $80.00", 160)))).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.ManualReview));
        }

        [Test]
        public async Task AListOfAmountsThatMissesTheTotal()
        {
            var texts = Heading("SAMPLE SUPPLIER F PTY LTD", "TAX INVOICE", "42 000 000 003", ("Invoice Number:", "D-3005"), ("Invoice Date:", "31/10/2026"));
            float y = Table(texts, 585, new float[] { 48, 485 }, new[] { new[] { "Description", "Amount" }, new[] { "Garden maintenance", "300.00" }, new[] { "Pruning", "80.00" } });
            Totals(texts, y - 24, ("Sub Total:", 480), ("GST:", 48), ("Total Amount:", 528));
            Assert.That((await RunAsync(new Page(texts))).Results.Single().Decision, Is.EqualTo(GateDecision.ManualReview));
        }

        // ── Freight (F16) ─────────────────────────────────────────────────────────────────────────

        [TestCase("Freight:", 150, 10, 16, 176, 10, true)]
        [TestCase("Delivery Fee:", 150, 10, 15, 175, 10, true)] // no tax on it
        [TestCase("Shipping:", 160, 10, 16, 176, 10, true)] // already in the subtotal
        [TestCase("Freight:", 150, 10, 15.5, 175.5, 10, false)] // the tax fits neither
        [TestCase("Freight:", 150, 10, 16, 186, 10, false)]
        public async Task FreightAmongTheTotals(string label, double net, double freight, double tax, double total, double expected, bool accepted)
        {
            var texts = Heading("SAMPLE SUPPLIER D PTY LTD", "TAX INVOICE", "80 000 000 001", ("Invoice Number:", "D-4001"), ("Invoice Date:", "14/10/2026"));
            float y = Table(texts, 585, new float[] { 48, 112, 340, 400, 485 }, new[]
            {
                new[] { "Code", "Description", "Qty", "Unit Price", "Amount" }, new[] { "SMP-1", "Sample Product A", "10", "10.00", "100.00" }, new[] { "SMP-2", "Sample Product B", "2", "25.00", "50.00" },
            });
            Totals(texts, y - 24, (label, (decimal)freight), ("Sub Total:", (decimal)net), ("GST:", (decimal)tax), ("Total Amount:", (decimal)total));
            var result = (await RunAsync(new Page(texts))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(accepted ? GateDecision.Accepted : GateDecision.ManualReview), Why(result));
            Assert.That(((TransactionDocument)result.Document!).Totals.Freight!.Value, Is.EqualTo((decimal)expected));
            if (accepted) Assert.That(result.Reconciliation!.Totals.Tax, Is.EqualTo((decimal)tax));
        }

        // ── Discount (F28) ────────────────────────────────────────────────────────────────────────

        /// <summary>Goods of 150 and no tax column. A discount is used only when the printed totals add up with it.</summary>
        [TestCase("Discount:", "-$15.00", 13.5, 148.5, 15, true)]
        [TestCase("Discount:", "$15.00", 13.5, 148.5, 15, true)]
        [TestCase("Discount:", "($15.00)", 13.5, 148.5, 15, true)]
        [TestCase("Discount:", "15.00-", 13.5, 148.5, 15, true)]
        [TestCase("Discount:", "$-15.00", 13.5, 148.5, 15, true)]
        [TestCase("Total Discount", "-15.00", 13.5, 148.5, 15, true)]
        [TestCase("Less Discount:", "$15.00", 13.5, 148.5, 15, true)]
        [TestCase("Discount (10%):", "-$15.00", 13.5, 148.5, 15, true)]
        [TestCase("Less 10% Discount", "$15.00", 13.5, 148.5, 15, true)]
        [TestCase("Trade Discount:", "$0.50", 14.95, 164.45, 0.5, true)]
        [TestCase("Discount:", "$15.00", 15, 150, 15, true)] // taken after the tax
        [TestCase("Discount:", "$15.00", 0, 135, 15, true)] // GST-free
        [TestCase("Discount:", "$15.00", 13.5, 158.5, 15, false)] // the total doesn't add up
        [TestCase("Discount:", "$15.00", 9, 144, 15, false)] // the total does, the tax doesn't
        [TestCase("Early Payment Discount:", "$15.00", 15, 165, null, true)] // an offer, not taken off
        public async Task DiscountAmongTheTotals(string label, string discount, double tax, double total, double? printed, bool accepted)
        {
            var result = await TotalsBlock(("Sub Total:", "$150.00"), (label, discount), ("GST:", "$" + Money((decimal)tax)), ("Total Amount:", "$" + Money((decimal)total)));

            Assert.That(result.Decision, Is.EqualTo(accepted ? GateDecision.Accepted : GateDecision.ManualReview), Why(result));
            Assert.That(((TransactionDocument)result.Document!).Totals.TotalDiscount?.Value, Is.EqualTo((decimal?)printed));
            if (accepted) Assert.That((result.Reconciliation!.Totals.Discount, result.Reconciliation.Totals.Tax), Is.EqualTo(((decimal)(printed ?? 0), (decimal)tax)));
        }

        /// <summary>The subtotal may be after the discount, and a freight charge may stand beside it, taxed or not.</summary>
        [TestCase(135, 0, 13.5, 148.5)]
        [TestCase(135, 10, 14.5, 159.5)]
        [TestCase(150, 10, 13.5, 158.5)]
        [TestCase(150, 10, 16, 161)] // off after the tax
        [TestCase(150, 15, 15, 165)] // as large as the freight: both cancel out
        public async Task DiscountBesideFreight(double subTotal, double freight, double tax, double total)
        {
            var rows = new List<(string, string)> { ("Discount:", "-$15.00"), ("Sub Total:", Money((decimal)subTotal)) };
            if (freight > 0) rows.Add(("Freight:", Money((decimal)freight)));
            rows.AddRange(new[] { ("GST:", Money((decimal)tax)), ("Total Amount:", Money((decimal)total)) });
            var result = await TotalsBlock(rows.ToArray());

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            var totals = result.Reconciliation!.Totals;
            Assert.That((totals.Discount, totals.Freight, totals.Tax, totals.GrandTotal), Is.EqualTo((15m, (decimal)freight, (decimal)tax, (decimal)total)));
        }

        /// <summary>Prices with the tax in them: 165 less 16.50 is 148.50, of which 13.50 is tax. The page's figure is kept as printed.</summary>
        [Test]
        public async Task DiscountOnPricesWithTax()
        {
            var result = await TotalsBlock(new[] { new[] { "SMP-1", "Sample Product A", "10", "11.00", "110.00" }, new[] { "SMP-2", "Sample Product B", "2", "27.50", "55.00" } },
                ("Discount:", "-$16.50"), ("Total Amount:", "$148.50"), ("GST:", "$13.50"));

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Totals.Tax, Is.EqualTo(13.5m));
            Assert.That(((TransactionDocument)result.Document!).Totals.TotalDiscount!.Value, Is.EqualTo(16.5m));
        }

        /// <summary>"Total Discount" under a discount column is the sum of the lines' discounts: it is not taken off again.</summary>
        [Test]
        public async Task TheSumOfTheLineDiscounts()
        {
            var texts = Heading("SAMPLE SUPPLIER D PTY LTD", "TAX INVOICE", "80 000 000 001", ("Invoice Number:", "D-4003"), ("Invoice Date:", "14/10/2026"));
            float y = Table(texts, 585, new float[] { 48, 112, 300, 350, 420, 485 }, new[]
            {
                new[] { "Code", "Description", "Qty", "Unit Price", "Disc %", "Amount" }, new[] { "SMP-1", "Sample Product A", "10", "10.00", "10%", "90.00" },
                new[] { "SMP-2", "Sample Product B", "2", "25.00", "0%", "50.00" },
            });
            Totals(texts, y - 24, ("Total Discount:", 10), ("Sub Total:", 140), ("GST:", 14), ("Total Amount:", 154));
            var result = (await RunAsync(new Page(texts))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That((result.Reconciliation!.Totals.Discount, result.Reconciliation.Totals.SubTotal, result.Reconciliation.Totals.Tax), Is.EqualTo((10m, 140m, 14m)));
        }

        /// <summary>The totals of a two-page invoice, on a page without a table.</summary>
        [Test]
        public async Task DiscountOnTheLastPage()
        {
            var items = Enumerable.Range(1, 6).Select(n => new Item($"Sample Product A{n}", n + 1, 10)).ToArray(); // 270
            var last = Heading("SAMPLE SUPPLIER D PTY LTD", "TAX INVOICE", "80 000 000 001", ("Invoice Number:", "D-4004"), ("Invoice Date:", "14/10/2026"));
            Totals(last, 560, ("Sub Total:", 270), ("Discount:", -20), ("GST:", 25), ("Total Amount:", 275));
            last.Add(new(270, 40, 8, "Page 2 of 2"));
            var result = (await RunAsync(InvoicePage("D-4004", items, null, footer: "Page 1 of 2"), new Page(last))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Reconciliation!.Totals.Discount, Is.EqualTo(20m));
        }

        private static Task<DocumentPipelineResult> TotalsBlock(params (string Label, string Amount)[] totals) =>
            TotalsBlock(new[] { new[] { "SMP-1", "Sample Product A", "10", "10.00", "100.00" }, new[] { "SMP-2", "Sample Product B", "2", "25.00", "50.00" } }, totals);

        private static async Task<DocumentPipelineResult> TotalsBlock(string[][] items, params (string Label, string Amount)[] totals)
        {
            var texts = Heading("SAMPLE SUPPLIER D PTY LTD", "TAX INVOICE", "80 000 000 001", ("Invoice Number:", "D-4002"), ("Invoice Date:", "14/10/2026"));
            float y = Table(texts, 585, new float[] { 48, 112, 340, 400, 485 }, items.Prepend(new[] { "Code", "Description", "Qty", "Unit Price", "Amount" })) - 24;
            foreach (var (label, amount) in totals)
            {
                texts.Add(new(365, y, 9, label, true));
                texts.Add(new(485, y, 9, amount));
                y -= 18;
            }
            return (await RunAsync(new Page(texts))).Results.Single();
        }

        // ── Statements ────────────────────────────────────────────────────────────────────────────

        private static readonly string[] Ledger = { "Date", "Reference", "Debit", "Credit", "Balance" }, OneColumn = { "Date", "Type", "Invoice No", "Amount", "Balance" };

        private static IEnumerable<TestCaseData> GoodStatements()
        {
            TestCaseData Case(string name, string amounts, params Page[] file) => new TestCaseData(file, amounts).SetArgDisplayNames(name);
            yield return Case("payments without a sign in one column", "165 -100 -20", StatementPage(new[]
            {
                OneColumn, new[] { "01/10/2026", "Balance brought forward", "", "", "50.00" }, new[] { "05/10/2026", "Invoice", "D-5001", "165.00", "215.00" },
                new[] { "06/10/2026", "Payment", "R-77", "100.00", "115.00" }, new[] { "07/10/2026", "Credit Note", "D-5002", "20.00", "95.00" },
            }, new[] { ("Amount Due:", 95m) }));
            yield return Case("CR and brackets", "-165 200", StatementPage(new[]
            {
                OneColumn, new[] { "05/10/2026", "Payment", "R-78", "165.00 CR", "(165.00)" }, new[] { "06/10/2026", "Invoice", "D-5003", "200.00", "35.00" },
            }, new[] { ("Balance Due:", 35m) }));
            yield return Case("what is left of each invoice", "65 200", StatementPage(new[]
            {
                new[] { "Date", "Invoice No", "Amount", "Paid", "Outstanding" }, new[] { "05/10/2026", "D-5004", "165.00", "100.00", "65.00" }, new[] { "06/10/2026", "D-5005", "200.00", "", "200.00" },
            }, new[] { ("Total Outstanding:", 265m) }));
            yield return Case("outstanding only", "65 200", StatementPage(new[]
            {
                new[] { "Date", "Invoice No", "Due Date", "Details", "Balance" }, new[] { "05/10/2026", "D-5006", "04/11/2026", "Sample goods", "65.00" }, new[] { "06/10/2026", "D-5007", "05/11/2026", "Sample goods", "200.00" },
            }, new[] { ("Total Due:", 265m) }));
            yield return Case("two pages", "165 110", StatementPage(new[]
            {
                Ledger, new[] { "01/10/2026", "Opening balance", "", "", "20.00" }, new[] { "05/10/2026", "Invoice D-5008", "165.00", "", "185.00" }, new[] { "", "Carried forward", "", "", "185.00" },
            }, Array.Empty<(string, decimal)>(), footer: "Page 1 of 2"), StatementPage(new[]
            {
                Ledger, new[] { "", "Brought forward", "", "", "185.00" }, new[] { "06/10/2026", "Invoice D-5009", "110.00", "", "295.00" },
            }, new[] { ("Closing Balance:", 295m) }, footer: "Page 2 of 2"));
        }

        [TestCaseSource(nameof(GoodStatements))]
        public async Task AStatementThatAgrees(Page[] file, string amounts)
        {
            var result = (await RunAsync(file)).Results.Single();
            Assert.That(string.Join(" ", ((StatementDocument)result.Document!).Entries.Select(e => e.Amount.Value.ToString("0.##"))), Is.EqualTo(amounts));
            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
        }

        private static IEnumerable<TestCaseData> BadStatements()
        {
            string[] opening = { "01/10/2026", "Opening balance", "", "", "50.00" };
            TestCaseData Case(string name, string[][] rows, decimal closing, string[][]? aging = null, params (string, decimal)[] more) =>
                new TestCaseData(StatementPage(rows.Prepend(Ledger).ToArray(), more.Append(("Closing Balance:", closing)).ToArray(), aging)).SetArgDisplayNames(name);
            string[] good = { "05/10/2026", "Invoice D-6001", "165.00", "", "215.00" };
            yield return Case("closing balance", new[] { opening, good }, 225);
            yield return Case("a wrong entry", new[] { opening, new[] { "05/10/2026", "Invoice D-6001", "156.00", "", "215.00" } }, 215);
            yield return Case("two wrong running balances that end right", new[] { opening, new[] { "05/10/2026", "Invoice D-6001", "165.00", "", "210.00" }, new[] { "06/10/2026", "Invoice D-6002", "10.00", "", "225.00" } }, 225);
            yield return Case("an amount that cannot be read", new[] { opening, good, new[] { "06/10/2026", "Invoice D-6002", "1O.5O", "", "" } }, 215);
            yield return Case("aging", new[] { opening, good }, 215, new[] { new[] { "Current", "30 days", "60 days", "90+ days", "Total" }, new[] { "165.00", "5.00", "0.00", "0.00", "215.00" } });
            yield return Case("another opening balance", new[] { opening, good }, 215, null, ("Opening Balance:", 60));
        }

        [TestCaseSource(nameof(BadStatements))]
        public async Task AStatementThatDoesNotAgree(Page page)
        {
            var result = (await RunAsync(page)).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.ManualReview));
            Assert.That(result.Failures.Select(f => f.Check), Has.Member(AcceptanceCheck.StatementBalance));
        }

        /// <summary>Nothing wrong, but nothing confirmed either by a running balance or an aging.</summary>
        [Test]
        public async Task AStatementWithoutRunningBalances()
        {
            var result = (await RunAsync(StatementPage(new[]
            {
                new[] { "Date", "Invoice No", "Details", "Amount" }, new[] { "05/10/2026", "D-7001", "Sample goods", "65.00" }, new[] { "06/10/2026", "D-7002", "Sample goods", "200.00" },
            }, new[] { ("Total Due:", 265m) }, x: new float[] { 48, 120, 300, 485 }))).Results.Single();
            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), Why(result));
            Assert.That(result.Statement!.Confidence.Confidence, Is.EqualTo(0.9));
        }
    }
}
