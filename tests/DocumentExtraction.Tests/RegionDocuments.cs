using System.Globalization;
using static DocumentExtraction.Tests.SampleInvoiceGenerator;

namespace DocumentExtraction.Tests
{
    /// <summary>Fictional invoices from Singapore and Japan, drawn with the figures the caller gives: nothing is calculated here.</summary>
    public static class RegionDocuments
    {
        /// <param name="Mark">What the line prints about its tax: "SR", "8%", "※".</param>
        public sealed record Line(string Name, decimal Quantity, decimal Price, decimal Total, string Mark = "");

        public static string SgMoney(decimal value) => value.ToString("#,##0.00", CultureInfo.InvariantCulture);
        public static string Yen(decimal value) => "¥" + value.ToString("#,##0", CultureInfo.InvariantCulture);

        /// <summary>A page in English with Singapore's words and currency.</summary>
        /// <param name="totals">Label and value as printed.</param>
        public static byte[] Singapore(DateOnly date, Line[] lines, (string Label, string Value)[] totals, bool taxColumn = false, string taxId = "GST Reg No: M0-0000001-0", string currency = "S$")
        {
            var texts = new List<TextItem>
            {
                new(52, 780, 14, "SAMPLE SUPPLIER G PTE LTD", true), new(52, 749, 9, taxId), new(395, 778, 18, "TAX INVOICE", true),
                new(340, 712, 9, "Invoice Number:", true), new(455, 712, 9, "EVAL-SG01"),
                new(340, 696, 9, "Invoice Date:", true), new(455, 696, 9, date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
            };
            return BuildA4Pages(Body(texts, new[] { "Code", "Description", "Qty", "Unit Price", "GST", "Amount" }, lines, totals, SgMoney, taxColumn, currency));
        }

        /// <summary>A page in Japanese.</summary>
        public static byte[] Japan(Line[] lines, (string Label, string Value)[] totals, bool taxColumn = false, string date = "2026年10月14日", string taxId = "登録番号：T8700110005901")
        {
            var texts = new List<TextItem>
            {
                new(240, 790, 20, "請 求 書"), new(52, 749, 9, "サンプル商店株式会社"), new(52, 735, 9, taxId),
                new(340, 712, 9, "請求番号：EVAL-JP01"), new(340, 696, 9, "請求日：" + date), new(52, 640, 9, "下記の通りご請求申し上げます。"),
            };
            return BuildA4Pages(Body(texts, new[] { "品番", "品名", "数量", "単価", "税率", "金額" }, lines, totals, Yen, taxColumn, ""));
        }

        private static Page Body(List<TextItem> texts, string[] headers, Line[] lines, (string Label, string Value)[] totals, Func<decimal, string> money, bool taxColumn, string currency)
        {
            float[] x = { 48, 112, 300, 350, 430, 485 };
            void Row(float y, params string[] cells)
            {
                for (int c = 0; c < cells.Length; c++)
                    if (cells[c] != "" && (taxColumn || c != 4)) texts.Add(new(x[c], y, 9, cells[c]));
            }
            Row(585, headers);
            float y = 558;
            for (int i = 0; i < lines.Length; i++, y -= 20)
            {
                var line = lines[i];
                Row(y, $"SMP-G{i + 1}", line.Name + (taxColumn ? "" : line.Mark), line.Quantity.ToString("0.##", CultureInfo.InvariantCulture), money(line.Price), line.Mark, money(line.Total));
            }
            y -= 24;
            foreach (var (label, value) in totals)
            {
                texts.Add(new(300, y, 9, label));
                texts.Add(new(485, y, 9, value.StartsWith('¥') ? value : currency + value));
                y -= 18;
            }
            return new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578) });
        }
    }
}