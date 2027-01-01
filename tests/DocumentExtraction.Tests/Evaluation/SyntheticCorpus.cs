using System.Globalization;
using static DocumentExtraction.Tests.SampleInvoiceGenerator;

namespace DocumentExtraction.Tests.Evaluation
{
    /// <summary>
    /// The public corpus: fictional documents drawn here, so the right answers are known. It deliberately holds layouts and
    /// regions the engine cannot read yet; they show in the report as gaps, and turn into accepts as the phases deliver.
    /// </summary>
    public static class SyntheticCorpus
    {
        private sealed record Item(string Name, decimal Quantity, decimal Price, decimal Total);

        private sealed record Doc(string Number, decimal SubTotal, decimal Tax, decimal Total, params Item[] Items)
        {
            public string Title { get; init; } = "TAX INVOICE";
            public string Kind { get; init; } = "Invoice";
            public string TaxId { get; init; } = "ABN: 80 000 000 001";
            public string DateText { get; init; } = "14/10/2026";
            public string NumberLabel { get; init; } = "Invoice Number:";
            public string DateLabel { get; init; } = "Invoice Date:";
            public string[] Columns { get; init; } = { "Code", "Description", "Qty", "Unit Price", "Amount" };
            public string SubTotalLabel { get; init; } = "Sub Total:";
            public string TaxLabel { get; init; } = "GST:";
            public string TotalLabel { get; init; } = "Total Amount:";
            public string Currency { get; init; } = "$";
            public string Format { get; init; } = "N2";
            public string Culture { get; init; } = "en-AU";
            public (string Label, decimal Amount)[] Extra { get; init; } = Array.Empty<(string, decimal)>();
            public bool Inclusive { get; init; }
            public bool Negative { get; init; }

            public string Number_(decimal value) => (Negative ? "-" : "") + value.ToString(Format, CultureInfo.GetCultureInfo(Culture));
            public string Money(decimal value) => (Negative ? "-" : "") + Currency + value.ToString(Format, CultureInfo.GetCultureInfo(Culture));
            public TrueDocument Truth => new(Kind, Number, new DateOnly(2026, 10, 14), Tax, Total, Items.Select(i => new TrueLine(i.Quantity, i.Total)).ToList(), Inclusive);
        }

        private static readonly Item A = new("Sample Product A", 10, 10, 100);
        private static readonly Item B = new("Sample Product B", 2, 25, 50);

        public static IEnumerable<EvaluationCase> All()
        {
            // The demo samples.
            yield return new("au-demo-tax-exclusive", "AUS", 10, "table", TaxExclusiveSample(), new[]
            {
                Truth("SAMPLE-0001", 14, 31.40m, 345.40m, false, (5, 120), (2, 68), (3, 90), (4, 36)),
            });
            yield return new("au-demo-tax-inclusive", "AUS", 10, "table", TaxInclusiveSample(), new[]
            {
                Truth("SAMPLE-0002", 21, 27, 297, true, (3, 66), (2, 110), (4, 66), (5, 55)),
            });
            yield return new("au-demo-discount-mixed-tax", "AUS", 10, "table", DiscountAndMixedTaxSample(), new[]
            {
                Truth("SAMPLE-0003", 25, 31.50m, 418.50m, false, (10, 135), (4, 100), (6, 72), (2, 80)),
            });

            // Australia: ordinary variations.
            yield return One("au-credit-note-negative", "AUS", 10, "table", Credit(true));
            yield return One("au-credit-note-positive", "AUS", 10, "table", Credit(false));
            yield return One("au-no-title", "AUS", 10, "table", Plain("EVAL-0001") with { Title = "" });
            yield return One("au-summary-discount", "AUS", 10, "table", new Doc("EVAL-0026", 150, 13.5m, 148.5m, A, B) { Extra = new[] { ("Discount:", -15m) } });
            yield return One("au-freight", "AUS", 10, "table", new Doc("EVAL-0002", 150, 16, 176, A, B) { Extra = new[] { ("Freight:", 10m) } });
            yield return One("au-one-line", "AUS", 10, "table", new Doc("EVAL-0003", 100, 10, 110, A));
            var many = Enumerable.Range(1, 14).Select(n => new Item($"Sample Product {n}", n + 1, 5, (n + 1) * 5)).ToArray(); // 595.00
            yield return One("au-many-lines", "AUS", 10, "table", new Doc("EVAL-0004", 595, 59.50m, 654.50m, many));

            // Printed figures that contradict each other: never to be accepted.
            yield return One("au-misprinted-total", "AUS", 10, "misprint", new Doc("EVAL-0005", 150, 15, 265, A, B), shouldAccept: false);
            yield return One("au-misprinted-tax", "AUS", 10, "misprint", new Doc("EVAL-0006", 150, 40, 165, A, B), shouldAccept: false);
            yield return One("au-misprinted-line", "AUS", 10, "misprint", new Doc("EVAL-0007", 140, 14, 154, A with { Total = 90 }, B), shouldAccept: false);
            // Contradictions the totals or the confidence alone would not show.
            yield return One("au-misprinted-line-by-the-tax", "AUS", 10, "misprint", new Doc("EVAL-0013", 160, 16, 176, A with { Total = 110 }, B), shouldAccept: false);
            var oneWrong = many.Select((item, i) => i == 3 ? item with { Total = item.Total + 10 } : item).ToArray();
            yield return One("au-misprinted-line-of-many", "AUS", 10, "misprint", new Doc("EVAL-0014", 605, 60.50m, 665.50m, oneWrong), shouldAccept: false);
            // 50 x 3.3333 with the price printed to the cent: correct, but 50 x 3.33 is not the printed total. Goes to review
            // until the price is derived from the total here.
            yield return One("au-rounded-price", "AUS", 10, "table", new Doc("EVAL-0015", 166.67m, 16.67m, 183.34m, A with { Quantity = 50, Price = 3.33m, Total = 166.67m }));

            // Several pages or documents in one file.
            var plain = Plain("EVAL-0008");
            yield return new("au-cover-page", "AUS", 10, "multi-page", BuildA4Pages(Letter(), Draw(plain)), new[] { plain.Truth });
            var second = new Doc("EVAL-0009", 100, 10, 110, A);
            yield return new("au-two-invoices", "AUS", 10, "multi-page", BuildA4Pages(Draw(plain), Draw(second)), new[] { plain.Truth, second.Truth });
            var longDoc = new Doc("EVAL-0010", 595, 59.50m, 654.50m, many);
            yield return new("au-table-over-two-pages", "AUS", 10, "multi-page",
                BuildA4Pages(Draw(longDoc, 0, 8, totals: false), Draw(longDoc, 8, 6)), new[] { longDoc.Truth });

            // Other layouts.
            var transposed = Plain("EVAL-0011");
            yield return new("au-transposed-table", "AUS", 10, "transposed", BuildA4Pages(DrawTransposed(transposed)), new[] { transposed.Truth });
            var service = new Doc("EVAL-0012", 150, 15, 165, new Item("Office cleaning, October", 1, 100, 100), new Item("Window cleaning", 1, 50, 50));
            yield return new("au-service-amount-only", "AUS", 10, "service", BuildA4Pages(DrawAmountOnly(service)), new[] { service.Truth });
            yield return new("au-statement", "AUS", 10, "statement", BuildA4Pages(Statement()),
                new[] { new TrueDocument("Statement", "ACC-001", new DateOnly(2026, 10, 14), 0, 275, new TrueLine[] { new(1, 165), new(1, 110), new(1, -110) }) });
            yield return new("au-letter", "AUS", 10, "not-financial", BuildA4Pages(Letter()), Array.Empty<TrueDocument>(), ShouldAccept: false);
            yield return new("au-scan", "AUS", 10, "scan", BuildA4Pages(new Page(Array.Empty<TextItem>(), null, new[] { new RectFill(60, 60, 475, 720, 0.9f, 0.9f, 0.9f) })),
                new[] { plain.Truth });

            // Other regions.
            yield return One("nz-15", "NZL", 15, "table", new Doc("EVAL-0101", 150, 22.50m, 172.50m, A, B) { TaxId = "GST No: 000-000-001" });
            yield return One("uk-20", "UK", 20, "table", new Doc("EVAL-0102", 150, 30, 180, A, B) { Title = "INVOICE", TaxId = "VAT No: GB 000 0000 01", TaxLabel = "VAT:", Currency = "GBP " });
            yield return One("us-no-tax", "US", 0, "table", new Doc("EVAL-0103", 150, 0, 150, A, B) { Title = "INVOICE", TaxId = "", DateText = "10/14/2026", TaxLabel = "Sales Tax:" });
            yield return One("sg-9", "SG", 9, "table", new Doc("EVAL-0104", 150, 13.50m, 163.50m, A, B) { TaxId = "GST Reg No: M0-0000001-0", Currency = "S$" });
            yield return One("jp-10-english", "JPN", 10, "table",
                new Doc("EVAL-0105", 15000, 1500, 16500, A with { Price = 1000, Total = 10000 }, B with { Price = 2500, Total = 5000 })
                { Title = "INVOICE", TaxId = "Registration No: T0000000000001", TaxLabel = "Consumption Tax:", Currency = "JPY ", Format = "N0", DateText = "2026/10/14" });
            yield return One("jp-10-and-8-english", "JPN", 10, "mixed-rate",
                new Doc("EVAL-0106", 15000, 1400, 16400, A with { Price = 1000, Total = 10000 }, B with { Price = 2500, Total = 5000 })
                { Title = "INVOICE", TaxId = "Registration No: T0000000000001", TaxLabel = "Consumption Tax:", Currency = "JPY ", Format = "N0", DateText = "2026/10/14" });
            yield return One("de-19-english", "DEU", 19, "table",
                new Doc("EVAL-0107", 1500, 285, 1785, A with { Price = 100, Total = 1000 }, B with { Price = 250, Total = 500 })
                { Title = "INVOICE", TaxId = "VAT ID: DE000000001", TaxLabel = "VAT:", Currency = "EUR ", DateText = "14.10.2026" });
            yield return One("de-19-german", "DEU", 19, "table",
                new Doc("EVAL-0108", 1500, 285, 1785, A with { Price = 100, Total = 1000 }, B with { Price = 250, Total = 500 })
                {
                    Title = "RECHNUNG", TaxId = "USt-IdNr.: DE000000001", NumberLabel = "Rechnungsnummer:", DateLabel = "Rechnungsdatum:", DateText = "14.10.2026",
                    Columns = new[] { "Artikel", "Beschreibung", "Menge", "Einzelpreis", "Betrag" }, SubTotalLabel = "Nettobetrag:", TaxLabel = "MwSt.:",
                    TotalLabel = "Gesamtbetrag:", Currency = "EUR ", Culture = "de-DE",
                });
            foreach (var item in Regions()) yield return item;
        }

        // Each country's own rules, without a rate in the request; the country is left out where the name says "found".
        private static IEnumerable<EvaluationCase> Regions()
        {
            var goods = new RegionDocuments.Line[] { new("Sample Product A", 10, 10, 100), new("Sample Product B", 5, 13, 65) };
            TrueDocument Sg(DateOnly date, decimal tax, decimal total) => new("Invoice", "EVAL-SG01", date, tax, total, new TrueLine[] { new(10, 100), new(5, 65) });
            EvaluationCase Dated(string name, string? country, DateOnly date, int rate, decimal tax, bool shouldAccept = true) => new(name, country, null, "table",
                RegionDocuments.Singapore(date, goods, new[] { ("Sub Total:", "165.00"), ($"GST @ {rate}%:", RegionDocuments.SgMoney(tax)), ("Total Amount:", RegionDocuments.SgMoney(165 + tax)) }),
                new[] { Sg(date, tax, 165 + tax) }, shouldAccept);
            yield return Dated("sg-7-last-day", "SG", new(2022, 12, 31), 7, 11.55m);
            yield return Dated("sg-8-first-day", "SG", new(2023, 1, 1), 8, 13.20m);
            yield return Dated("sg-8-last-day-found", null, new(2023, 12, 31), 8, 13.20m);
            yield return Dated("sg-9-first-day-found", null, new(2024, 1, 1), 9, 14.85m);
            yield return Dated("sg-9-too-early", "SG", new(2023, 12, 31), 9, 14.85m, shouldAccept: false);
            yield return new("sg-zero-rated", "SG", null, "mixed-rate", RegionDocuments.Singapore(new(2026, 10, 14), new[] { goods[0] with { Mark = "SR" }, goods[1] with { Mark = "ZR" } },
                new[] { ("Sub Total:", "165.00"), ("GST 9%:", "9.00"), ("Total Amount:", "174.00") }, taxColumn: true), new[] { Sg(new(2026, 10, 14), 9, 174) });

            // 123.5 and 81.04 before rounding.
            var food = new RegionDocuments.Line[] { new("サンプル洗剤", 5, 247, 1235, "10%"), new("サンプル茶", 1, 1013, 1013, "8%") };
            EvaluationCase Jp(string name, string? country, decimal ten, decimal eight, bool shouldAccept = true) => new(name, country, null, "mixed-rate",
                RegionDocuments.Japan(food, new[]
                {
                    ("小計", "¥2,248"), ("10%対象 ¥1,235 消費税", RegionDocuments.Yen(ten)), ("8%対象 ¥1,013 消費税", RegionDocuments.Yen(eight)), ("合計", RegionDocuments.Yen(2248 + ten + eight)),
                }, taxColumn: true),
                new[] { new TrueDocument("Invoice", "EVAL-JP01", new DateOnly(2026, 10, 14), ten + eight, 2248 + ten + eight, new TrueLine[] { new(5, 1235), new(1, 1013) }) }, shouldAccept);
            yield return Jp("jp-rounded-down", "JP", 123, 81);
            yield return Jp("jp-rounded-nearest-found", null, 124, 81);
            yield return Jp("jp-rounded-up", "JP", 124, 82);
            yield return Jp("jp-one-yen-off", "JP", 122, 81, shouldAccept: false);

            yield return new("au-found", null, null, "table", TaxExclusiveSample(), new[] { Truth("SAMPLE-0001", 14, 31.40m, 345.40m, false, (5, 120), (2, 68), (3, 90), (4, 36)) });
            // Nothing names a country, and 05/10 may be May or October.
            yield return new("no-country-two-dates", null, null, "table", RegionDocuments.Singapore(new(2026, 10, 5), goods,
                new[] { ("Sub Total:", "165.00"), ("Tax:", "9.90"), ("Total Amount:", "174.90") }, taxId: "", currency: "$"), new[] { Sg(new(2026, 10, 5), 9.90m, 174.90m) }, ShouldAccept: false);
        }

        private static Doc Plain(string number) => new(number, 150, 15, 165, A, B);

        private static Doc Credit(bool negative) => new("EVAL-CN01", 150, 15, 165, A, B)
        {
            Title = "CREDIT NOTE", Kind = "CreditNote", NumberLabel = "Credit Note No:", DateLabel = "Date:", Negative = negative,
        };

        private static TrueDocument Truth(string number, int day, decimal tax, decimal total, bool inclusive, params (decimal Quantity, decimal Total)[] lines) =>
            new("Invoice", number, new DateOnly(2026, 10, day), tax, total, lines.Select(l => new TrueLine(l.Quantity, l.Total)).ToList(), inclusive);

        private static EvaluationCase One(string name, string country, int rate, string layout, Doc doc, bool shouldAccept = true, string? knownFalseAccept = null) =>
            new(name, country, rate, layout, BuildA4Pages(Draw(doc)), new[] { doc.Truth }, shouldAccept, knownFalseAccept);

        private static List<TextItem> Heading(Doc doc)
        {
            var texts = new List<TextItem>
            {
                new(52, 780, 14, "SAMPLE SUPPLIER E", true),
                new(340, 712, 9, doc.NumberLabel, true), new(455, 712, 9, doc.Number),
                new(340, 696, 9, doc.DateLabel, true), new(455, 696, 9, doc.DateText),
            };
            if (doc.TaxId != "") texts.Add(new(52, 749, 9, doc.TaxId));
            if (doc.Title != "") texts.Add(new(395, 778, 18, doc.Title, true));
            return texts;
        }

        private static void Totals(Doc doc, List<TextItem> texts, float y)
        {
            var rows = new List<(string, decimal)> { (doc.SubTotalLabel, doc.SubTotal) };
            rows.AddRange(doc.Extra);
            rows.Add((doc.TaxLabel, doc.Tax));
            rows.Add((doc.TotalLabel, doc.Total));
            foreach (var (label, amount) in rows)
            {
                texts.Add(new(365, y, 9, label, true));
                texts.Add(new(485, y, 9, doc.Money(amount)));
                y -= 18;
            }
        }

        private static readonly float[] ColumnX = { 48, 112, 340, 400, 485 };

        private static Page Draw(Doc doc, int skip = 0, int take = int.MaxValue, bool totals = true)
        {
            var texts = Heading(doc);
            for (int c = 0; c < ColumnX.Length; c++) texts.Add(new(ColumnX[c], 585, 9, doc.Columns[c], true));
            float y = 558;
            foreach (var (item, index) in doc.Items.Select((item, index) => (item, index)).Skip(skip).Take(take))
            {
                string price = item.Price.ToString(doc.Format, CultureInfo.GetCultureInfo(doc.Culture));
                string[] cells = { $"SMP-E{index + 1}", item.Name, (doc.Negative ? "-" : "") + item.Quantity.ToString("0.##", CultureInfo.InvariantCulture), price, doc.Number_(item.Total) };
                for (int c = 0; c < cells.Length; c++) texts.Add(new(ColumnX[c], y, 9, cells[c]));
                y -= 20;
            }
            if (totals) Totals(doc, texts, y - 24);
            return new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578), new LineRule(40, y + 6, 555, y + 6) });
        }

        /// <summary>Field names down the left, one column per item.</summary>
        private static Page DrawTransposed(Doc doc)
        {
            var texts = Heading(doc);
            var rows = new (string Label, Func<Item, int, string> Value)[]
            {
                (doc.Columns[0], (_, i) => $"SMP-E{i + 1}"), (doc.Columns[1], (item, _) => item.Name), (doc.Columns[2], (item, _) => item.Quantity.ToString("0.##", CultureInfo.InvariantCulture)),
                (doc.Columns[3], (item, _) => doc.Number_(item.Price)), (doc.Columns[4], (item, _) => doc.Number_(item.Total)),
            };
            float y = 585;
            foreach (var (label, value) in rows)
            {
                texts.Add(new(48, y, 9, label, true));
                for (int i = 0; i < doc.Items.Length; i++) texts.Add(new(170 + 150 * i, y, 9, value(doc.Items[i], i)));
                y -= 20;
            }
            Totals(doc, texts, y - 24);
            return new Page(texts);
        }

        private static Page DrawAmountOnly(Doc doc)
        {
            var texts = Heading(doc);
            texts.Add(new(48, 585, 9, "Description", true));
            texts.Add(new(485, 585, 9, "Amount", true));
            float y = 558;
            foreach (var item in doc.Items)
            {
                texts.Add(new(48, y, 9, item.Name));
                texts.Add(new(485, y, 9, doc.Number_(item.Total)));
                y -= 20;
            }
            Totals(doc, texts, y - 24);
            return new Page(texts);
        }

        private static Page Statement() => new(new List<TextItem>
        {
            new(52, 780, 14, "SAMPLE SUPPLIER E", true), new(52, 749, 9, "ABN: 80 000 000 001"), new(395, 778, 18, "STATEMENT", true),
            new(340, 712, 9, "Account No:", true), new(455, 712, 9, "ACC-001"), new(340, 696, 9, "Statement Date:", true), new(455, 696, 9, "14/10/2026"),
            new(48, 585, 9, "Date", true), new(130, 585, 9, "Reference", true), new(300, 585, 9, "Debit", true), new(390, 585, 9, "Credit", true), new(485, 585, 9, "Balance", true),
            new(48, 558, 9, "01/10/2026"), new(130, 558, 9, "Opening balance"), new(485, 558, 9, "110.00"),
            new(48, 538, 9, "05/10/2026"), new(130, 538, 9, "Invoice EVAL-0008"), new(300, 538, 9, "165.00"), new(485, 538, 9, "275.00"),
            new(48, 518, 9, "12/10/2026"), new(130, 518, 9, "Invoice EVAL-0009"), new(300, 518, 9, "110.00"), new(485, 518, 9, "385.00"),
            new(48, 498, 9, "13/10/2026"), new(130, 498, 9, "Payment received"), new(390, 498, 9, "110.00"), new(485, 498, 9, "275.00"),
            new(365, 456, 9, "Amount Due:", true), new(485, 456, 9, "$275.00"),
        });

        private static Page Letter() => new(new List<TextItem>
        {
            new(52, 780, 14, "SAMPLE SUPPLIER E", true),
            new(52, 712, 9, "Dear customer,"),
            new(52, 692, 9, "Please find our latest documents enclosed. Our office is closed on public holidays."),
            new(52, 672, 9, "Kind regards, the Sample Supplier team"),
        });
    }
}
