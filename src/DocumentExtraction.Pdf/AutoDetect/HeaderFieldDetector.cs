using System.Drawing;
using System.Text.RegularExpressions;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Regions;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>The invoice-level fields the detector looks for.</summary>
    public enum HeaderField { SupplierAbn, InvoiceNumber, InvoiceDate, SubTotal, TotalTax, TotalAmount, DueDate, Freight, Discount }

    /// <summary>One invoice-level value found on the page.</summary>
    /// <param name="Label">The label as printed, e.g. <c>Invoice No</c>.</param>
    /// <param name="Value">The value as it should be used: ABN as 11 digits, others as printed.</param>
    /// <param name="Region">The box around the value only (not the label). PDF points, bottom-left origin.</param>
    public sealed record DetectedHeaderField(HeaderField Field, string Label, string Value, RectangleF Region)
    {
        /// <summary>0-based, in the file.</summary>
        public int PageIndex { get; init; }
    }

    /// <summary>
    /// Finds the invoice-level values a template needs before the engine will accept a page: supplier ABN, invoice
    /// number, invoice date and the totals; and the due date when there is
    /// one (since 2026-10-17).
    ///
    /// <para><b>Method.</b> Look for a label (one to four consecutive words that exactly match a known wording), then
    /// take the value printed to its right on the same line, or under it within two lines. A value must fit its field:
    /// 11 digits for an ABN, a date for the date, an amount with cents for a total, a token containing a digit for
    /// the invoice number. Totals are searched only below the line-items table.</para>
    ///
    /// <para>The regions cover the value alone. The template engine accepts such a region when the section's
    /// keyword list is empty (it otherwise insists on finding a keyword inside the region's text).</para>
    /// </summary>
    public static class HeaderFieldDetector
    {
        // A value under its label must start within this many line heights below it.
        private const float BelowLines = 2.5f;
        // Words taken after a label when looking for its value on the same line.
        private const int ValueWords = 4;

        private static readonly Regex AbnDigits = new(@"^\d{11}$", RegexOptions.Compiled);
        // Codes and symbols printed before an amount: "GBP 180.00", "S$163.50". Not any three letters: "INV 180.00" is no amount.
        private const string Currency = @"(?:[A-Z]{1,3}\$|[$\u00A3\u20AC\u00A5]|AUD|NZD|SGD|USD|GBP|EUR|CAD|HKD|CHF|MYR|JPY)";
        private static readonly Regex Amount = new(@"^(?<sign>\(?-?)(?<currency>" + Currency + @")?\s?(?<number>\d[\d,]*\.\d{2}\)?-?)$", RegexOptions.Compiled);
        private static readonly Regex HasDigit = new(@"\d", RegexOptions.Compiled);
        private static readonly Regex CurrencyWord = new(@"^\(?-?" + Currency + "$", RegexOptions.Compiled);
        // A date's first word: has a digit, or is a month or weekday name ("12 Mar 2026", "Tuesday, 3 March").
        private static readonly Regex DateStart = new(@"^(\d|令和|平成|(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|mon|tue|wed|thu|fri|sat|sun))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Labels of other dates printed on invoices. A bare "Date" that is part of one of these ("Due Date", "Date
        /// Shipped") is not the invoice date: it could otherwise take the due date or the date
        /// shipped.
        /// </summary>
        /// <summary>
        /// Taken as the invoice date only when the page has no invoice-date label at all: the order, statement, delivery
        /// shipping or printed date is then the invoice's date (the AI extraction reads
        /// it so too).
        /// </summary>
        private static readonly HashSet<string> InvoiceDateFallbackLabels = new()
        {
            "order_date", "date_ordered", "ordered_date", "sales_order_date", "statement_date",
            "delivery_date", "date_delivered", "delivered_date", "ship_date", "shipped_date", "date_shipped", "dispatch_date", "despatch_date",
            "printed_date", "print_date", "date_printed",
        };

        /// <summary>
        /// Used on credit notes only, before the invoice labels: a credit note also prints the number of the invoice it
        /// credits, and an invoice may print the number of a credit note.
        /// </summary>
        private static readonly HashSet<string> CreditNoteNumberLabels = new()
        {
            "credit_note_no", "credit_note_number", "credit_note_#", "credit_note", "credit_no", "credit_number", "credit_memo_no",
            "credit_memo_number", "adjustment_note_no", "adjustment_note_number", "adjustment_note", "cn_no", "cn_number",
        };

        private static readonly HashSet<string> OtherDateLabels = new()
        {
            "ship_date", "shipped_date", "date_shipped", "shipping_date", "delivery_date", "date_delivered", "delivered_date",
            "deliver_date", "delivery_due", "order_date", "date_ordered", "ordered_date", "dispatch_date", "despatch_date",
            "date_dispatched", "date_despatched", "print_date", "date_printed", "printed_date", "statement_date", "required_date",
            "date_required", "expiry_date", "pickup_date", "pick_up_date", "supply_date", "entered_date", "date_entered",
            "invoice_date_due", "due_date", "date_due", "payment_due_date", "payment_date", "date_paid", "paid_date",
        };

        /// <summary>
        /// Label wordings per field, in the catalog's keyword style (lower case, underscores). Sources: the catalog's
        /// summary fields, the engine's default template keywords (<see cref="InvoiceKeywords"/>), and common printed
        /// variants of those.
        /// </summary>
        private static readonly Dictionary<HeaderField, HashSet<string>> Labels = BuildLabels();

        private static Dictionary<HeaderField, HashSet<string>> BuildLabels()
        {
            static IEnumerable<string> FromEngine(string commaList) =>
                commaList.Split(',').SelectMany(k => LineItemTableDetector.HeaderVariants(k));

            var labels = new Dictionary<HeaderField, HashSet<string>>
            {
                [HeaderField.SupplierAbn] = new(FromEngine(InvoiceKeywords.SupplierABN)) { "abn", "abn_no", "abn_number", "supplier_abn" },
                [HeaderField.InvoiceNumber] = new(FieldSpecCatalog.Summary.InvoiceNumber.Keywords.Where(k => k != "invoice"))
                {
                    "invoice_no", "invoice_num", "invoice_#", "inv_no", "inv_#", "inv_number", "tax_invoice_no", "tax_invoice_number",
                    "tax_invoice_#", "tax_invoice", "document_no", "document_number", "invoice_number",
                },
                [HeaderField.InvoiceDate] = new(FieldSpecCatalog.Summary.InvoiceDate.Keywords)
                {
                    "invoice_date", "date", "tax_date", "document_date", "date_of_invoice", "inv_date", "date_issued", "issue_date",
                    "date_of_issue", "invoice_issue_date", "tax_invoice_date",
                },
                [HeaderField.SubTotal] = new(FieldSpecCatalog.Summary.SubTotal.Keywords)
                {
                    "sub_total", "subtotal", "sub-total", "sale_amount", "total_excl_gst", "total_ex_gst", "total_excluding_gst",
                    "total_exc_gst", "total_(ex_gst)", "total_(excl_gst)", "net_total", "nett_total", "total_ex", "subtotal_ex_gst",
                    "total_net", "total_net_amt", "total_net_amount",
                },
                [HeaderField.TotalTax] = new()
                {
                    "gst", "gst_amount", "total_gst", "gst_total", "tax", "total_tax", "tax_amount", "plus_gst", "add_gst",
                    "vat", "vat_amount", "total_vat", "vat_total", "plus_vat", "add_vat",
                },
                [HeaderField.DueDate] = new(FieldSpecCatalog.Summary.DueDate.Keywords)
                {
                    "due_date", "date_due", "payment_due", "payment_due_date", "due_by", "pay_by", "invoice_due_date", "due_on",
                    "invoice_date_due", "payment_due_by", "due_date_for_payment", "payment_due_on",
                },
                [HeaderField.TotalAmount] = new(FieldSpecCatalog.Summary.Total.Keywords)
                {
                    "total", "total_amount", "invoice_total", "total_inc_gst", "total_incl_gst", "total_including_gst", "total_(inc_gst)",
                    "total_(incl_gst)", "amount_due", "total_due", "balance_due", "total_aud", "grand_total", "total_payable", "amount_payable",
                    "total_amount_due", "total_inc", "invoice_amount", "total_amount_payable",
                },
                [HeaderField.Freight] = new()
                {
                    "freight", "freight_charge", "freight_charges", "total_freight", "freight_ex_gst", "delivery", "delivery_fee", "delivery_charge", "delivery_charges",
                    "shipping", "shipping_fee", "shipping_charge", "shipping_charges", "shipping_&_handling", "handling", "handling_fee", "courier", "courier_fee",
                    "postage", "cartage", "fuel_levy", "fuel_surcharge",
                },
                [HeaderField.Discount] = new(FieldSpecCatalog.Summary.TotalDiscount.Keywords)
                {
                    "total_discounts", "less_discount", "less_discounts", "less_total_discount", "invoice_discount", "order_discount", "discount_applied",
                    "trade_discount", "volume_discount", "special_discount", "customer_discount", "loyalty_discount", "promotional_discount",
                    "less_trade_discount", "discount_ex_gst", "discount_excl_gst", "discount_(ex_gst)", "discount_(excl_gst)", "total_discount_ex_gst",
                },
            };
            foreach (var (field, words) in RegionPackRegistry.Countries.SelectMany(p => p.Words?.Labels ?? new Dictionary<string, string[]>()))
                labels[Enum.Parse<HeaderField>(field)].UnionWith(words);
            return labels;
        }

        /// <summary>True for the amounts printed with the totals.</summary>
        internal static bool IsTotal(HeaderField field) => field is HeaderField.SubTotal or HeaderField.TotalTax or HeaderField.TotalAmount or HeaderField.Freight or HeaderField.Discount;

        /// <summary>The fields found on the page, at most one per field. <paramref name="table"/> limits where totals are looked for.</summary>
        public static IReadOnlyList<DetectedHeaderField> Detect(IPdfTextReader reader, int pageIndex, DetectedTable? table,
            PdfDocumentType kind = PdfDocumentType.INVOICE)
        {
            var cells = LineItemTableDetector.BuildRows(reader.ExtractWordInfos(pageIndex));
            bool wholeAmounts = EastAsianText.HasWholeAmounts(cells);
            var rows = cells.Select(r => ToLine(r) with { WholeAmounts = wholeAmounts }).ToList();
            if (rows.Count == 0) return Array.Empty<DetectedHeaderField>();

            float? tableTop = table == null ? null : table.HeaderRegion.Y + table.HeaderRegion.Height;
            float? tableBottom = table == null ? null : table.TableRegion.Y;

            var found = new List<DetectedHeaderField>();
            foreach (HeaderField field in Enum.GetValues<HeaderField>())
            {
                bool isTotal = IsTotal(field);
                // Freight is a charge only below the line items: above them it is a delivery address or a method.
                if (field == HeaderField.Freight && table == null) continue;
                DetectedHeaderField? hit = null;
                if (field == HeaderField.InvoiceNumber && kind == PdfDocumentType.CREDIT_NOTE)
                    hit = Find(field, CreditNoteNumberLabels, rows, isTotal, tableTop, tableBottom);
                hit ??= Find(field, Labels[field], rows, isTotal, tableTop, tableBottom);
                if (hit == null && field == HeaderField.InvoiceDate)
                    hit = Find(field, InvoiceDateFallbackLabels, rows, isTotal, tableTop, tableBottom);
                if (field is HeaderField.Freight or HeaderField.Discount && hit?.Region.Y >= tableBottom) hit = null;
                if (hit != null) found.Add(hit with { PageIndex = pageIndex });
            }
            return found;
        }

        private static Line ToLine(LineItemTableDetector.Row r) =>
            new(r.Y, r.Top, r.FontSize, r.Cells.SelectMany(c => c.Words ?? new[] { c }).OrderBy(w => w.X).ToList());

        /// <summary>A value of <paramref name="field"/>'s form beside or under one of the caller's own labels, outside the rows between top and bottom.</summary>
        internal static DetectedHeaderField? FindLabelled(HeaderField field, HashSet<string> labels, IEnumerable<LineItemTableDetector.Row> rows, int pageIndex,
            float? tableTop = null, float? tableBottom = null)
        {
            var lines = rows.Select(ToLine).ToList();
            return lines.Count == 0 ? null : Find(field, labels, lines, IsTotal(field), tableTop, tableBottom) is { } hit ? hit with { PageIndex = pageIndex } : null;
        }

        /// <summary>The field's value by the first label in <paramref name="labels"/> that has one; null when none does.</summary>
        private static DetectedHeaderField? Find(HeaderField field, HashSet<string> labels, List<Line> rows, bool isTotal, float? tableTop, float? tableBottom)
        {
            var candidates = new List<(int Row, int Start, int Length, string Label)>();
            for (int r = 0; r < rows.Count; r++)
            {
                // Totals are not in the table or its header (they sit under it, or sometimes above it);
                // the other fields are not inside it.
                if (isTotal && tableBottom is float bottom && rows[r].Y >= bottom && (tableTop is not float headerTop || rows[r].Y <= headerTop)) continue;
                if (!isTotal && tableTop is float top && tableBottom is float low && rows[r].Y < top && rows[r].Y >= low) continue;

                var words = rows[r].Words;
                for (int i = 0; i < words.Count; i++)
                    for (int len = Math.Min(4, words.Count - i); len >= 1; len--)
                    {
                        string label = string.Join(" ", words.Skip(i).Take(len).Select(w => w.Text));
                        if (!IsLabel(labels, label)) continue;
                        if (labels == Labels[field] && IsDate(field) && IsPartOfAnotherDateLabel(field, words, i, len)) break;
                        // "Early Payment Discount": an offer for paying early, not taken off this invoice.
                        if (field == HeaderField.Discount && i > 0 && PaymentTerms.IsMatch(words[i - 1].Text)) break;
                        // In a row of column labels, "Order Date Due Date" reads "Date Due" across two columns; the label
                        // is the "Due Date" that follows.
                        if (IsDate(field) && words[i + len - 1].Text.Trim(':').Equals("due", StringComparison.OrdinalIgnoreCase)
                            && i + len < words.Count && words[i + len].Text.Trim(':').Equals("date", StringComparison.OrdinalIgnoreCase)) continue;
                        candidates.Add((r, i, len, label));
                        break; // longest label at this position
                    }
            }

            // Longer labels are more specific ("Total Inc GST" over "Total"). Then: the grand total is the last
            // total printed; other fields are taken from the top of the page. A date above the line items, or in the top
            // half of a page without them, comes before one lower down, whatever its label: lower down are footers like
            // "FORM No ... Date of Issue 28/11/2007".
            float middle = (rows.Max(x => x.Y) + rows.Min(x => x.Y)) / 2;
            bool Low(int row) => tableBottom is float under ? rows[row].Y < under : rows[row].Y < middle;
            bool AboveTable(int row) => tableTop is float headerTop && rows[row].Y > headerTop;
            var ordered = isTotal
                ? candidates.OrderBy(c => AboveTable(c.Row) ? 1 : 0)
                    // An invoice total over what is due: "Amount Due $ 258.93" after a credit, for example.
                    .ThenBy(c => field == HeaderField.TotalAmount && !c.Label.Contains("total", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenByDescending(c => c.Length).ThenByDescending(c => c.Row)
                : candidates.OrderBy(c => IsDate(field) && Low(c.Row) ? 1 : 0)
                    .ThenByDescending(c => c.Length).ThenBy(c => c.Row).ThenBy(c => c.Start);

            foreach (bool lastResort in new[] { false, true })
            {
                if (lastResort && field != HeaderField.TotalAmount) break;
                foreach (var c in ordered)
                {
                    var value = ValueFor(field, rows, c.Row, c.Start, c.Length, lastResort);
                    if (value != null) return new DetectedHeaderField(field, c.Label.TrimEnd(':', '#', ' '), value.Value.Text, value.Value.Region);
                }
            }
            return null;
        }

        private sealed record Line(float Y, float Top, float FontSize, List<LineItemTableDetector.Cell> Words)
        {
            /// <summary>The page is in yen: an amount has no cents to be known by.</summary>
            public bool WholeAmounts { get; init; }
        }

        private static bool IsDate(HeaderField field) => field is HeaderField.InvoiceDate or HeaderField.DueDate;

        /// <summary>
        /// True when the label at <paramref name="start"/> is part of a longer label naming a different date, the
        /// words around it included: "Date" in "Due Date" (for the invoice date) or in "Date Shipped".
        /// </summary>
        private static bool IsPartOfAnotherDateLabel(HeaderField field, List<LineItemTableDetector.Cell> words, int start, int length)
        {
            for (int from = Math.Max(0, start - 2); from <= start; from++)
                for (int to = start + length; to <= Math.Min(words.Count, start + length + 2); to++)
                {
                    if (from == start && to == start + length) continue;
                    string wider = string.Join(" ", words.Skip(from).Take(to - from).Select(w => w.Text));
                    foreach (var variant in LineItemTableDetector.HeaderVariants(wider))
                    {
                        if (Labels[field].Contains(variant)) continue; // a longer label of the same field ("Invoice Due Date")
                        if (OtherDateLabels.Contains(variant)) return true;
                        HeaderField other = field == HeaderField.InvoiceDate ? HeaderField.DueDate : HeaderField.InvoiceDate;
                        if (Labels[other].Contains(variant) && variant != "date") return true;
                    }
                }
            return false;
        }

        private static readonly Regex PaymentTerms = new(@"^(?:payment|settlement|early|prompt)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // A rate printed inside a tax or discount label: "GST (10%):", "VAT 20%", "15% GST", "GST @ 9%", "Discount 5%".
        private static readonly Regex RateInLabel = new(@"\(?@?\s?\d+(?:\.\d+)?\s?%\)?", RegexOptions.Compiled);

        private static bool IsLabel(HashSet<string> set, string text)
        {
            if (set == Labels[HeaderField.TotalTax] || set == Labels[HeaderField.Discount]) text = RateInLabel.Replace(text, string.Empty).Trim();
            foreach (var variant in LineItemTableDetector.HeaderVariants(text))
                if (set.Contains(variant)) return true;
            return false;
        }

        /// <summary>The value for a label: to its right on the same line, else under it. Null when nothing there fits the field.</summary>
        private static (string Text, RectangleF Region)? ValueFor(HeaderField field, List<Line> rows, int row, int start, int length, bool nextLineRight = false)
        {
            var line = rows[row];
            var right = line.Words.Skip(start + length).Take(ValueWords).ToList();
            var value = Fit(field, right, line);
            if (value != null) return value;

            float labelX = line.Words[start].X, labelRight = line.Words[start + length - 1].Right;
            for (int r = row + 1; r < rows.Count && line.Y - rows[r].Y <= BelowLines * line.FontSize; r++)
            {
                var under = rows[r].Words.Where(w => w.X < labelRight + line.FontSize && w.Right > labelX - line.FontSize).Take(ValueWords).ToList();
                value = Fit(field, under, rows[r]);
                if (value != null) return value;
            }
            // The last resort, when no label has a value to its right or under it: a total printed on the line below, to
            // the right of its label ("INVOICE TOTAL" over "AU$ 1,085.20" further right). The first words
            // right of the label must be the amount. Tried first, it let "AMOUNT DUE" take a remittance figure over a
            // "Total" that had its value.
            if (nextLineRight && field == HeaderField.TotalAmount && row + 1 < rows.Count
                && line.Y - rows[row + 1].Y <= BelowLines * line.FontSize)
                return Fit(field, rows[row + 1].Words.Where(w => w.X >= labelX).Take(ValueWords).ToList(), rows[row + 1]);
            return null;
        }

        // The shortest run of leading words that forms a valid value for the field.
        private static (string Text, RectangleF Region)? Fit(HeaderField field, List<LineItemTableDetector.Cell> words, Line line)
        {
            // A label is often followed by a separator of its own (":" or "#").
            while (words.Count > 0 && words[0].Text.Trim(':', '#', '.', '-').Length == 0) words = words.Skip(1).ToList();
            if (words.Count == 0) return null;
            if (IsTotal(field)) return FitAmount(words, line);

            for (int take = 1; take <= words.Count; take++)
            {
                var run = words.Take(take).ToList();
                string text = string.Join(" ", run.Select(w => w.Text)).Trim().TrimStart(':', '#').Trim();
                string? value = field switch
                {
                    HeaderField.SupplierAbn => AbnDigits.IsMatch(Regex.Replace(text, @"[\s\-]", "")) ? Regex.Replace(text, @"[\s\-]", "") : null,
                    HeaderField.InvoiceNumber => take == 1 && IsInvoiceNumber(text) ? text : null,
                    HeaderField.InvoiceDate => DateValue(FieldSpecCatalog.Summary.InvoiceDate, run, text),
                    HeaderField.DueDate => DateValue(FieldSpecCatalog.Summary.DueDate, run, text),
                    _ => null,
                };
                if (value == null)
                {
                    // Only an ABN ("12 345 678 901") and a date ("12 Mar 2026") span several words.
                    if (field is HeaderField.SupplierAbn || IsDate(field)) continue;
                    return null;
                }
                float x = run.Min(w => w.X) - 1f, r = run.Max(w => w.Right) + 1f;
                return (value, RectangleF.FromLTRB(x, line.Y - 1f, r, line.Top + 1f));
            }
            return null;
        }

        // The amount the words start with. A currency may be a word of its own before it ("AU$ 1,085.20"); the region then
        // covers the number only. The value leaves out any currency but a plain "$", which the parsers downstream know.
        private static (string Text, RectangleF Region)? FitAmount(List<LineItemTableDetector.Cell> words, Line line)
        {
            bool ownWord = words.Count > 1 && CurrencyWord.IsMatch(words[0].Text);
            var number = words[ownWord ? 1 : 0];
            string text = ((ownWord ? words[0].Text + " " : "") + number.Text).TrimStart(':', '#').Trim();
            if (text.StartsWith("$-", StringComparison.Ordinal)) text = "-$" + text[2..];
            if (line.WholeAmounts && EastAsianText.WholeAmount(ownWord ? number.Text : text) is { } whole)
                return (whole, RectangleF.FromLTRB(number.X - 1f, line.Y - 1f, number.Right + 1f, line.Top + 1f));
            var match = Amount.Match(text);
            if (!match.Success) return null;
            string symbol = !ownWord && match.Groups["currency"].Value == "$" ? "$" : "";
            return (match.Groups["sign"].Value + symbol + match.Groups["number"].Value,
                RectangleF.FromLTRB(number.X - 1f, line.Y - 1f, number.Right + 1f, line.Top + 1f));
        }

        // A date that starts the run: "Date Shipped :20-Mar-2025" is not read as a date after its label.
        private static string? DateValue(FieldSpec spec, List<LineItemTableDetector.Cell> run, string text)
        {
            if (!DateStart.IsMatch(run[0].Text.TrimStart(':', '#', '.', '-', ' '))) return null;
            // 2026年10月14日, 令和8年10月14日.
            if (DateTimeHelper.JapaneseDate(text) is { } japanese) return japanese;
            // First: the pattern below would take "26-04-03" out of "2026-04-03", which reads as 26 April 2003.
            if (YearFirstDate.Match(text) is { Success: true } y) return $"{y.Groups[1].Value}-{y.Groups[2].Value}-{y.Groups[3].Value}";
            if (spec.Validate(text) is { IsAccepted: true } m && m.ExtractedValue.Length >= 6) return m.ExtractedValue;
            return WrittenDate(text);
        }

        // Date forms the catalog's pattern (dd/mm/yy, dd-Mon-yyyy, dd Mon yyyy) doesn't take, kept here so the mapping
        // layer that shares the pattern is unchanged: full month names, ordinals and dots ("21 April 2025", "7th May
        // 2025", "May 7, 2025", "21.5.2025"). Returned in a form DateTime parses.
        private const string MonthName = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\.?";
        private static readonly Regex DayMonthYear = new(@"\b(\d{1,2})(?:st|nd|rd|th)?[\s\-]+(" + MonthName + @")[\s,\-]+(\d{4}|\d{2})\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MonthDayYear = new(@"\b(" + MonthName + @")\s+(\d{1,2})(?:st|nd|rd|th)?,?\s+(\d{4})\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex YearFirstDate = new(@"\b((?:19|20)\d{2})[-/.](\d{1,2})[-/.](\d{1,2})(?!\d)", RegexOptions.Compiled);
        private static readonly Regex DottedDate = new(@"\b(\d{1,2})\.(\d{1,2})\.(\d{4}|\d{2})\b", RegexOptions.Compiled);

        private static string? WrittenDate(string text)
        {
            if (DayMonthYear.Match(text) is { Success: true } a) return $"{a.Groups[1].Value} {a.Groups[2].Value.TrimEnd('.')} {a.Groups[3].Value}";
            if (MonthDayYear.Match(text) is { Success: true } b) return $"{b.Groups[2].Value} {b.Groups[1].Value.TrimEnd('.')} {b.Groups[3].Value}";
            if (DottedDate.Match(text) is { Success: true } c) return $"{c.Groups[1].Value}/{c.Groups[2].Value}/{c.Groups[3].Value}";
            return null;
        }

        private static bool IsInvoiceNumber(string text) =>
            text.Length is >= 3 and <= 25
            && HasDigit.IsMatch(text)
            && !Amount.IsMatch(text)
            && !FieldSpecCatalog.Summary.InvoiceDate.Validate(text).IsAccepted;
    }
}
