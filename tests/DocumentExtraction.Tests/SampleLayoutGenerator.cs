using System.Globalization;
using static DocumentExtraction.Tests.SampleInvoiceGenerator;

namespace DocumentExtraction.Tests
{
    /// <summary>
    /// Synthetic documents in other layouts than one horizontal table on one page: demo samples, and the parts the layout
    /// tests build theirs from. Fictional like <see cref="SampleInvoiceGenerator"/>; the same ABN rule applies.
    /// </summary>
    public static class SampleLayoutGenerator
    {
        public sealed record Item(string Name, decimal Quantity, decimal Price, decimal? Printed = null)
        {
            public decimal Total => Printed ?? Quantity * Price;
        }

        public static string Money(decimal value) => value.ToString("#,##0.00", CultureInfo.InvariantCulture);

        /// <summary>The top of a page: supplier, title and labelled fields.</summary>
        public static List<TextItem> Heading(string supplier, string title, string abn, params (string Label, string Value)[] fields)
        {
            var texts = new List<TextItem> { new(52, 780, 16, supplier, true), new(52, 762, 9, "4 Example Street, Sampletown NSW 2000") };
            if (abn != "") texts.Add(new(52, 749, 9, "ABN: " + abn));
            if (title != "") texts.Add(new(415, 778, 18, title, true));
            float y = 712;
            foreach (var (label, value) in fields)
            {
                texts.Add(new(340, y, 9, label, true));
                texts.Add(new(455, y, 9, value));
                y -= 16;
            }
            return texts;
        }

        /// <summary>Labelled amounts under each other, from <paramref name="y"/> down.</summary>
        public static void Totals(List<TextItem> texts, float y, params (string Label, decimal Amount)[] rows)
        {
            foreach (var (label, amount) in rows)
            {
                texts.Add(new(365, y, 9, label, true));
                texts.Add(new(485, y, 9, (amount < 0 ? "-$" : "$") + Money(Math.Abs(amount))));
                y -= 18;
            }
        }

        /// <summary>Rows of text at the given columns; an empty cell prints nothing. Returns the y under the last row.</summary>
        public static float Table(List<TextItem> texts, float y, float[] x, IEnumerable<string[]> rows)
        {
            bool header = true;
            foreach (var row in rows)
            {
                for (int c = 0; c < row.Length; c++)
                    if (row[c] != "") texts.Add(new(x[c], y, 9, row[c], header));
                y -= header ? 26 : 20;
                header = false;
            }
            return y;
        }

        /// <summary>One page of an invoice with an ordinary table.</summary>
        /// <param name="totals">Null: no totals on this page. Otherwise the lines the 10% GST and the total are worked out from.</param>
        public static Page InvoicePage(string number, Item[] items, Item[]? totals, string title = "TAX INVOICE", string abn = "80 000 000 001", string footer = "", bool labelled = true)
        {
            var fields = new List<(string, string)>();
            if (number != "") fields.Add((title == "CREDIT NOTE" ? "Credit Note No:" : "Invoice Number:", number));
            if (labelled) fields.Add((title == "CREDIT NOTE" ? "Date:" : "Invoice Date:", "14/10/2026"));
            var texts = Heading("SAMPLE SUPPLIER D PTY LTD", title, abn, fields.ToArray());
            float y = 585;
            if (items.Length > 0)
                y = Table(texts, y, new float[] { 48, 112, 340, 400, 485 }, items.Select((item, i) => new[] { $"SMP-{i + 1}", item.Name, item.Quantity.ToString("0.##", CultureInfo.InvariantCulture), Money(item.Price), Money(item.Total) })
                    .Prepend(new[] { "Code", "Description", "Qty", "Unit Price", "Amount" }));
            if (totals != null)
            {
                decimal net = totals.Sum(i => i.Total);
                Totals(texts, y - 24, ("Sub Total:", net), ("GST (10%):", Math.Round(net * 0.1m, 2)), ("Total Amount:", net + Math.Round(net * 0.1m, 2)));
            }
            if (footer != "") texts.Add(new(270, 40, 8, footer));
            return new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578) });
        }

        /// <summary>A page of text lines.</summary>
        public static Page TextPage(params string[] lines) => new(lines.Select((line, i) => new TextItem(52, 712 - 20 * i, 9, line)).ToList());

        public static Page ScanPage() => new(Array.Empty<TextItem>(), null, new[] { new RectFill(60, 60, 475, 720, 0.9f, 0.9f, 0.9f) });

        /// <summary>A page with entries under a header, the first row, and labelled amounts below.</summary>
        public static Page StatementPage(string[][] rows, (string Label, decimal Amount)[] totals, string[][]? aging = null, float[]? x = null, string footer = "")
        {
            var texts = Heading("SAMPLE SUPPLIER D PTY LTD", "STATEMENT", "23 000 000 004", ("Account No:", "ACC-0042"), ("Statement Date:", "31/10/2026"));
            float y = Table(texts, 585, x ?? new float[] { 48, 120, 300, 390, 485 }, rows) - 30;
            Totals(texts, y, totals);
            if (aging != null) Table(texts, y - 60, new float[] { 48, 150, 250, 350, 450 }, aging);
            if (footer != "") texts.Add(new(270, 40, 8, footer));
            return new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578) });
        }

        /// <summary>Sample 4: a statement and the two invoices on it in one file of four pages; the first invoice has two.</summary>
        public static byte[] MixedDocumentsSample()
        {
            var first = Enumerable.Range(1, 14).Select(n => new Item($"Sample Product D{n}", n % 5 + 2, 5 + n)).ToArray();
            var second = new[] { new Item("Sample Product D15", 10, 12), new Item("Sample Product D16", 3, 25) };
            const string abn = "23 000 000 004"; // as on the statement: one supplier sent all three
            decimal a = first.Sum(i => i.Total) * 1.1m, b = second.Sum(i => i.Total) * 1.1m;
            return BuildA4Pages(
                StatementPage(new[]
                {
                    new[] { "Date", "Reference", "Debit", "Credit", "Balance" },
                    new[] { "01/10/2026", "Opening balance", "", "", "220.00" },
                    new[] { "09/10/2026", "Payment received", "", "220.00", "0.00" },
                    new[] { "14/10/2026", "Invoice SAMPLE-0401", Money(a), "", Money(a) },
                    new[] { "14/10/2026", "Invoice SAMPLE-0402", Money(b), "", Money(a + b) },
                }, new[] { ("Closing Balance:", a + b) }, footer: "Page 1 of 1"),
                InvoicePage("SAMPLE-0401", first[..9], null, abn: abn, footer: "Page 1 of 2"),
                InvoicePage("SAMPLE-0401", first[9..], first, abn: abn, footer: "Page 2 of 2"),
                InvoicePage("SAMPLE-0402", second, second, abn: abn, footer: "Page 1 of 1"));
        }

        /// <summary>Sample 5: the field names down the left, one column per item.</summary>
        public static byte[] TransposedSample() => BuildA4Pages(TransposedPage("SAMPLE-0005",
            new Item("Sample Product E1", 4, 62.50m), new Item("Sample Product E2", 12, 8.25m), new Item("Sample Product E3", 2, 145)));

        public static Page TransposedPage(string number, params Item[] items)
        {
            var texts = Heading("SAMPLE SUPPLIER E PTY LTD", "TAX INVOICE", "61 000 000 002", ("Invoice Number:", number), ("Invoice Date:", "18/10/2026"), ("Due Date:", "17/11/2026"));
            string[][] rows =
            {
                items.Select((_, i) => $"SMP-E{i + 1}").Prepend("Item Code").ToArray(), items.Select(i => i.Name).Prepend("Description").ToArray(),
                items.Select(i => i.Quantity.ToString("0.##", CultureInfo.InvariantCulture)).Prepend("Quantity").ToArray(),
                items.Select(i => Money(i.Price)).Prepend("Unit Price").ToArray(), items.Select(i => Money(i.Total)).Prepend("Amount").ToArray(),
            };
            float y = 585;
            foreach (var row in rows)
            {
                for (int c = 0; c < row.Length; c++) texts.Add(new(c == 0 ? 48 : 50 + 120 * c, y, 9, row[c], c == 0));
                y -= 20;
            }
            decimal net = items.Sum(i => i.Total), tax = Math.Round(net * 0.1m, 2);
            Totals(texts, y - 24, ("Sub Total:", net), ("GST (10%):", tax), ("Total Amount:", net + tax));
            return new Page(texts, new[] { new LineRule(140, 600, 140, 498), new LineRule(40, 600, 555, 600), new LineRule(40, 498, 555, 498) });
        }

        /// <summary>Sample 6: a service bill with the quantity and the rate inside the description.</summary>
        public static byte[] ServiceBillSample() => BuildA4Pages(ServicePage("SAMPLE-0006", new[] { "Description", "Amount" },
            ("Office cleaning, October 2026: 12 hrs @ $45.00/hr", 540), ("Window cleaning: 2 visits @ $80.00", 160), ("Electricity usage 320 kWh @ $0.30", 96)));

        public static Page ServicePage(string number, string[]? header, params (string Text, decimal Amount)[] lines)
        {
            var texts = Heading("SAMPLE SUPPLIER F PTY LTD", "TAX INVOICE", "42 000 000 003", ("Invoice Number:", number), ("Invoice Date:", "31/10/2026"), ("Billing period:", "01/10/2026 - 31/10/2026"));
            var rows = lines.Select(l => new[] { l.Text, Money(l.Amount) });
            float y = Table(texts, 585, new float[] { 48, 485 }, rows.Prepend(header ?? new[] { "", "" }));
            decimal net = lines.Sum(l => l.Amount), tax = Math.Round(net * 0.1m, 2);
            Totals(texts, y - 24, ("Sub Total:", net), ("GST (10%):", tax), ("Total Amount:", net + tax));
            return new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578) });
        }

        /// <summary>Sample 7: a statement with running balances and an aging.</summary>
        public static byte[] StatementSample() => BuildA4Pages(StatementPage(new[]
        {
            new[] { "Date", "Reference", "Debit", "Credit", "Balance" },
            new[] { "01/10/2026", "Opening balance", "", "", "187.00" },
            new[] { "05/10/2026", "Invoice SAMPLE-0701", "165.00", "", "352.00" },
            new[] { "09/10/2026", "Invoice SAMPLE-0702", "220.00", "", "572.00" },
            new[] { "12/10/2026", "Payment received, thank you", "", "110.00", "462.00" },
            new[] { "20/10/2026", "Credit note SAMPLE-CN07", "", "55.00", "407.00" },
        }, new[] { ("Closing Balance:", 407m) }, new[] { new[] { "Current", "30 days", "60 days", "90+ days", "Total" }, new[] { "330.00", "77.00", "0.00", "0.00", "407.00" } }));
    }
}
