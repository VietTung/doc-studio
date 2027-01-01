using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Regions.Packs
{
    /// <summary>
    /// Japan. A qualified invoice rounds once for each rate, and the seller chooses up, down or nearest (National Tax
    /// Agency). Yen have no decimals. The reduced rate is for food and drink; its lines carry a mark explained on the page.
    /// </summary>
    internal static class JapanPack
    {
        private const string InvoiceUrl = "https://www.nta.go.jp/english/taxes/consumption_tax/pdf/2026/general_02.pdf";
        private static readonly DateOnly TwoRates = new(2019, 10, 1);

        internal static readonly RegionPack Pack = new(ApplicationConstant.COUNTRY_CODES.JAPAN, "Japan", "ja-JP")
        {
            Aliases = new[] { "JPN" },
            Currency = "JPY",
            CurrencyDecimalPlaces = 0,
            TaxId = new JapanInvoiceScheme(),
            Rates = new TaxRateRule[]
            {
                new("STD", 10, TwoRates, IsStandard: true, SourceUrl: InvoiceUrl),
                new("RED", 8, TwoRates, SourceUrl: InvoiceUrl, LineMarks: new[] { "※", "軽減", "軽", "*", "★", "☆" }),
                new("STD", 8, new(2014, 4, 1), TwoRates.AddDays(-1), IsStandard: true),
                new("EX", 0, LineMarks: new[] { "非課税", "不課税", "対象外", "免税" }),
            },
            AllowedRounding = new TaxRoundingMethod[]
            {
                new(TaxRoundingScope.PerRatePerDocument, TaxRoundingMode.Down), new(TaxRoundingScope.PerRatePerDocument, TaxRoundingMode.HalfUp),
                new(TaxRoundingScope.PerRatePerDocument, TaxRoundingMode.Up),
            },
            Hints = new[] { @"\bJPY\b|\d\s*円|消費税|請求書|登録番号" },
            StrategyIds = RegionPack.ByRateFirst,
            IsResearched = true,
            Words = new RegionWords(
                Columns: new Dictionary<string, string[]>
                {
                    ["ProductCode"] = new[] { "品番", "商品コード", "商品番号", "コード", "型番" },
                    ["Description"] = new[] { "品名", "商品名", "品目", "内容", "摘要", "件名", "品名・規格", "品目・内容" },
                    ["Quantity"] = new[] { "数量", "個数" },
                    ["Measurement"] = new[] { "単位" },
                    ["UnitPrice"] = new[] { "単価", "単価(円)", "税抜単価" },
                    ["LineTotal"] = new[] { "金額", "金額(円)", "価格", "税抜金額", "小計" },
                    ["LineItemTax"] = new[] { "税率", "税区分", "消費税率" },
                    ["Discount"] = new[] { "値引", "値引き", "割引" },
                },
                Labels: new Dictionary<string, string[]>
                {
                    ["InvoiceNumber"] = new[] { "請求番号", "請求書番号", "請求書no", "請求no", "伝票番号" },
                    ["InvoiceDate"] = new[] { "請求日", "発行日", "請求書発行日", "請求年月日", "発行年月日" },
                    ["DueDate"] = new[] { "支払期限", "お支払期限", "支払期日", "お支払期日", "お支払い期限", "振込期限", "お振込期限" },
                    ["SubTotal"] = new[] { "小計", "税抜合計", "合計(税抜)", "税抜金額", "小計(税抜)", "税抜小計" },
                    ["TotalTax"] = new[] { "消費税", "消費税額", "消費税等", "消費税合計", "消費税額合計", "内消費税", "消費税計", "うち消費税" },
                    ["TotalAmount"] = new[] { "合計", "合計金額", "ご請求金額", "御請求金額", "請求金額", "ご請求額", "税込合計", "合計(税込)", "合計金額(税込)", "ご請求金額(税込)", "総合計", "請求合計" },
                    ["Freight"] = new[] { "送料", "配送料", "運賃" },
                    ["Discount"] = new[] { "値引", "値引き", "お値引き", "割引", "出精値引" },
                },
                TableEnds: new[] { "小計", "合計", "消費税", "税抜合計", "税込合計", "総合計", "10%対象", "8%対象", "(10%対象", "(8%対象", "内訳" },
                InvoiceTitles: new[] { "請求書", "御請求書", "ご請求書", "適格請求書", "納品書兼請求書", "請求書兼納品書", "請求明細書" },
                CreditNoteTitles: new[] { "返還請求書", "適格返還請求書", "赤伝票", "返品伝票" },
                StatementTitles: Array.Empty<string>()),
        };
    }

    /// <summary>
    /// The number a registered seller prints: T and 13 digits. A company's is its corporate number, whose first digit checks
    /// the other twelve. One that fails the check may be a sole trader's, so it is reported and only not verified.
    /// </summary>
    public sealed class JapanInvoiceScheme : ITaxIdScheme
    {
        private static readonly Regex Number = new(@"(?<![A-Za-z0-9])T[ -]?(\d[ -]?){12}\d(?!\d)", RegexOptions.Compiled);

        public string Name => "T-number";

        public IEnumerable<TaxIdMatch> FindIn(string text) => Number.Matches(text)
            .Select(m => new string(m.Value.Where(char.IsAsciiDigit).ToArray())).Distinct().Select(d => new TaxIdMatch("T" + d, IsCorporateNumber(d)));

        /// <param name="digits">13 digits, without the T.</param>
        public static bool IsCorporateNumber(string digits)
        {
            if (digits.Length != 13 || !digits.All(char.IsAsciiDigit)) return false;
            // From the right, the odd places count once and the even ones twice.
            int sum = digits.Skip(1).Reverse().Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 2)).Sum();
            return digits[0] - '0' == 9 - sum % 9;
        }
    }
}