using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using DocumentExtraction.Regions;
using DocumentExtraction.Regions.Packs;
using Microsoft.Extensions.Logging.Abstractions;
using static DocumentExtraction.Tests.RegionDocuments;

namespace DocumentExtraction.Tests
{
    /// <summary>Countries: their packs, how one is recognised, and invoices of Singapore and Japan from PDF to decision.</summary>
    [TestFixture]
    public sealed class RegionTests
    {
        private static async Task<DocumentPipelineResult> RunAsync(byte[] pdf, string? country)
        {
            var region = country == null ? ProcessingRegion.Automatic() : ProcessingRegion.Resolve(country, null);
            return (await new DocumentPipeline(new InvoiceReconciler(NullLogger<InvoiceReconciler>.Instance)).RunAsync(pdf, "region.pdf", region)).Results.Single();
        }

        private static string Why(DocumentPipelineResult r) => string.Join("\n", r.Trace.Select(t => $"{(t.Passed ? "ok" : "FAILED")} {t.Step}: {t.Detail}"));

        private static void Accepted(DocumentPipelineResult r, string region, decimal tax, decimal total, decimal rounding = 0) => Assert.Multiple(() =>
        {
            Assert.That(r.Decision, Is.EqualTo(GateDecision.Accepted), Why(r));
            Assert.That(r.Document?.RegionCode, Is.EqualTo(region));
            Assert.That(r.Reconciliation?.SelectedStrategy, Is.EqualTo("TaxByRate"));
            Assert.That(r.Reconciliation?.Totals.Tax, Is.EqualTo(tax));
            Assert.That(r.Reconciliation?.Totals.GrandTotal, Is.EqualTo(total));
            Assert.That(r.Reconciliation?.RoundingVariance, Is.EqualTo(rounding));
        });

        private static void Reviewed(DocumentPipelineResult r, params AcceptanceCheck[] among)
        {
            Assert.That(r.Decision, Is.EqualTo(GateDecision.ManualReview), Why(r));
            foreach (var check in among) Assert.That(r.Failures.Select(f => f.Check), Does.Contain(check), Why(r));
        }

        // ── Packs ──

        [Test]
        public void PacksNameOnlyKnownStrategies()
        {
            LogicClassResolver.RequireKnown(RegionPackRegistry.Countries.Append(RegionPackRegistry.Universal));
            Assert.That(RegionPackRegistry.Universal.StrategyIds, Is.EqualTo(InvoiceProcessor.AutoCoreLogics));
        }

        /// <summary>The ported code still reads the rates in ApplicationConstant; they must not drift from the pack's.</summary>
        [Test]
        public void AustraliasRatesAreThoseOfTheEngine()
        {
            Assert.That(RegionPackRegistry.TryGet("AUS", out var australia), Is.True);
            var day = new DateOnly(2026, 10, 14);
            Assert.That(australia!.StandardRateOn(day), Is.EqualTo(ApplicationConstant.DEFAULT_TAX_RATE.AUS));
            Assert.That(australia.ExciseRateOn(day), Is.EqualTo(29));
            Assert.That(australia.TaxesByRate, Is.False);
        }

        [TestCase(2022, 12, 31, 7)]
        [TestCase(2023, 1, 1, 8)]
        [TestCase(2023, 12, 31, 8)]
        [TestCase(2024, 1, 1, 9)]
        public void SingaporeRateOfADay(int year, int month, int day, int rate)
        {
            Assert.That(ProcessingRegion.Resolve("SG", null).On(new DateOnly(year, month, day)).TaxRate, Is.EqualTo(rate));
            Assert.That(ProcessingRegion.Resolve("SG", 5).On(new DateOnly(year, month, day)).TaxRate, Is.EqualTo(5), "a given rate stays");
        }

        [TestCase("8700110005901", true)] // the example of the National Tax Agency
        [TestCase("7700110005901", false)]
        [TestCase("8700110005910", false)]
        [TestCase("870011000590", false)]
        public void JapaneseCorporateNumber(string digits, bool valid) => Assert.That(JapanInvoiceScheme.IsCorporateNumber(digits), Is.EqualTo(valid));

        [TestCase("ABN 80 000 000 001", "AUS")]
        [TestCase("Total S$ 12.00", "SG")]
        [TestCase("GST Reg No: M2-1234567-8", "SG")]
        [TestCase("登録番号 T8700110005901", "JP")]
        [TestCase("Registration No T8700110005901", "JP")]
        [TestCase("Total $12.00", null)]
        [TestCase("Total SGD 12.00 or JPY 1,400", null)]
        public void CountryOfAText(string text, string? code) => Assert.That(RegionPackRegistry.FromText(text, out _)?.Code, Is.EqualTo(code));

        [TestCase("2026年4月3日", "2026-04-03")]
        [TestCase("2026 年 10 月 14 日", "2026-10-14")]
        [TestCase("令和8年4月3日", "2026-04-03")]
        [TestCase("令和元年5月1日", "2019-05-01")]
        [TestCase("平成31年4月30日", "2019-04-30")]
        [TestCase("3 April 2026", null)]
        public void JapaneseDates(string text, string? iso) => Assert.That(DateTimeHelper.JapaneseDate(text), Is.EqualTo(iso));

        // ── Singapore ──

        /// <summary>Either side of each change of rate, without a rate in the request.</summary>
        [TestCase("2022-12-31", "7", "11.55", "176.55")]
        [TestCase("2023-01-01", "8", "13.20", "178.20")]
        [TestCase("2023-12-31", "8", "13.20", "178.20")]
        [TestCase("2024-01-01", "9", "14.85", "179.85")]
        public async Task SingaporeEitherSideOfARateChange(string date, string rate, string tax, string total)
        {
            var pdf = Singapore(DateOnly.Parse(date), Goods, new[] { ("Sub Total:", "165.00"), ($"GST @ {rate}%:", tax), ("Total Amount:", total) });
            foreach (string? country in new[] { "SG", null })
                Accepted(await RunAsync(pdf, country), "SG", decimal.Parse(tax), decimal.Parse(total));
        }

        [Test]
        public async Task SingaporeRateOfAnotherDayGoesToReview() => Reviewed(
            await RunAsync(Singapore(new(2023, 12, 31), Goods, new[] { ("Sub Total:", "165.00"), ("GST @ 9%:", "14.85"), ("Total Amount:", "179.85") }), "SG"), AcceptanceCheck.TaxRates);

        [Test]
        public async Task SingaporeZeroRatedLines()
        {
            var pdf = Singapore(new(2026, 10, 14), new[] { Goods[0] with { Mark = "SR" }, Goods[1] with { Mark = "ZR" } },
                new[] { ("Zero-rated supplies:", "65.00"), ("Sub Total:", "165.00"), ("GST 9%:", "9.00"), ("Total Amount:", "174.00") }, taxColumn: true);
            var result = await RunAsync(pdf, "SG");
            Accepted(result, "SG", 9, 174);
            Assert.That(result.Reconciliation!.TaxSubtotals!.Select(s => (s.RatePercent, s.TaxableBase)), Is.EqualTo(new (decimal, decimal?)[] { (9, 100), (0, 65) }));
            Assert.That(((TransactionDocument)result.Document!).Issuer!.TaxIdValue, Is.EqualTo("M0-0000001-0"));
        }

        /// <summary>164.80 and 14.83 tax are 179.63, which may be paid as 179.65; a total that is off in any other way does not fit.</summary>
        [TestCase("179.65", true)]
        [TestCase("179.67", false)]
        public async Task SingaporeCashRounding(string total, bool accepted)
        {
            var lines = new[] { Goods[0], Goods[1] with { Price = 12.96m, Total = 64.80m } };
            var pdf = Singapore(new(2026, 10, 14), lines, new[] { ("Sub Total:", "164.80"), ("GST 9%:", "14.83"), ("Total Amount:", total) });
            var result = await RunAsync(pdf, "SG");
            if (accepted) Accepted(result, "SG", 14.83m, 179.65m, 0.02m);
            else Assert.That(result.Reconciliation?.SelectedStrategy, Is.Not.EqualTo("TaxByRate"), Why(result));
        }

        private static readonly Line[] Goods = { new("Sample Product A", 10, 10, 100), new("Sample Product B", 5, 13, 65) };

        // ── Japan ──

        // 10% of 1,235 is 123.5 and 8% of 1,013 is 81.04: each way of rounding gives other figures.
        private static readonly Line[] Food = { new("サンプル洗剤", 5, 247, 1235, "10%"), new("サンプル茶", 1, 1013, 1013, "8%") };

        private static (string, string)[] ByRate(decimal ten, decimal eight) => new[]
        {
            ("小計", Yen(2248)), ("10%対象 ¥1,235 消費税", Yen(ten)), ("8%対象 ¥1,013 消費税", Yen(eight)), ("合計", Yen(2248 + ten + eight)),
        };

        [TestCase(123, 81, "down")]
        [TestCase(124, 81, "nearest")]
        [TestCase(124, 82, "up")]
        public async Task JapanRoundsEachRateAsTheSellerChose(int ten, int eight, string how)
        {
            foreach (string? country in new[] { "JP", null })
            {
                var result = await RunAsync(Japan(Food, ByRate(ten, eight), taxColumn: true), country);
                Accepted(result, "JP", ten + eight, 2248 + ten + eight);
                Assert.That(result.Reconciliation!.TaxRounding, Does.Contain(how).And.Contain("each rate"));
                var document = (TransactionDocument)result.Document!;
                Assert.That(document.Number?.Value, Is.EqualTo("EVAL-JP01"));
                Assert.That(document.IssueDate?.Value, Is.EqualTo(new DateOnly(2026, 10, 14)));
                Assert.That(document.Currency, Is.EqualTo("JPY"));
                Assert.That(document.Issuer!.TaxIdValue, Is.EqualTo("T8700110005901"));
            }
        }

        /// <summary>No way of rounding gives these: one yen is not within a tolerance.</summary>
        [TestCase(122, 81)]
        [TestCase(123, 82)]
        public async Task JapanTaxOneYenOffGoesToReview(int ten, int eight) =>
            Reviewed(await RunAsync(Japan(Food, ByRate(ten, eight), taxColumn: true), "JP"), AcceptanceCheck.TaxRates);

        /// <summary>Food marked on the line, the rest unmarked.</summary>
        [Test]
        public async Task JapanReducedRateByMark() =>
            Accepted(await RunAsync(Japan(new[] { Food[0] with { Mark = "" }, Food[1] with { Mark = " ※" } }, ByRate(123, 81)), "JP"), "JP", 204, 2452);

        [Test]
        public async Task JapanPricesWithTax()
        {
            // 1,100 with 10% has 100; 1,080 with 8% has 80.
            var lines = new[] { new Line("サンプル洗剤", 2, 550, 1100, "10%"), new Line("サンプル茶", 4, 270, 1080, "8%") };
            var pdf = Japan(lines, new[] { ("10%対象(税込) ¥1,100 内消費税", "¥100"), ("8%対象(税込) ¥1,080 内消費税", "¥80"), ("合計(税込)", "¥2,180") }, taxColumn: true);
            Accepted(await RunAsync(pdf, "JP"), "JP", 180, 2180);
        }

        [Test]
        public async Task JapanOneRateInAnEra() =>
            Accepted(await RunAsync(Japan(new[] { Food[0] with { Mark = "" } }, new[] { ("小計", "¥1,235"), ("消費税(10%)", "¥123"), ("合計", "¥1,358") }, date: "令和8年10月14日"), null), "JP", 123, 1358);

        /// <summary>Two rates, and nothing on the lines says which is which.</summary>
        [Test]
        public async Task JapanUnmarkedMixedRatesGoToReview() =>
            Reviewed(await RunAsync(Japan(Food.Select(l => l with { Mark = "" }).ToArray(), ByRate(123, 81)), "JP"), AcceptanceCheck.TaxRates);

        // ── No country ──

        [TestCase(5, true)]
        [TestCase(20, false)]
        public async Task ADateThatReadsTwoWaysNeedsACountry(int day, bool fails)
        {
            var pdf = Singapore(new(2026, 10, day), Goods, new[] { ("Sub Total:", "165.00"), ("Tax:", "9.90"), ("Total Amount:", "174.90") }, taxId: "", currency: "$");
            var result = await RunAsync(pdf, null);
            Assert.That(result.Document!.RegionCode, Is.Null);
            Assert.That(result.Failures.Select(f => f.Check).Contains(AcceptanceCheck.Region), Is.EqualTo(fails), Why(result));
            Assert.That(result.Reconciliation!.Totals.Tax, Is.EqualTo(9.90m).Within(0.005m), "6%, from the printed figures");
        }
    }
}