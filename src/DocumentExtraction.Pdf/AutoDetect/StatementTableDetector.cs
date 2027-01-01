using System.Globalization;
using System.Text.RegularExpressions;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Pdf.Abstractions;
using static DocumentExtraction.Pdf.AutoDetect.LineItemTableDetector;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>A statement of account as read from its pages.</summary>
    /// <param name="UnreadRows">Rows inside the entries that could not be read: the list is then not complete.</param>
    /// <param name="Contradictions">Figures printed twice that differ.</param>
    public sealed record StatementReading(
        string? AccountNumber,
        Extracted<DateOnly>? StatementDate,
        ServicePeriod? Period,
        Extracted<decimal>? OpeningBalance,
        Extracted<decimal>? ClosingBalance,
        AgingSummary? Aging,
        IReadOnlyList<StatementEntry> Entries,
        int UnreadRows,
        IReadOnlyList<string> Contradictions);

    /// <summary>
    /// Reads a statement of account: its entries, opening and closing balance and the aging. Used only for pages whose title
    /// says statement, because its labels ("Amount due", "Account no") mean something else on an invoice.
    /// </summary>
    public static class StatementTableDetector
    {
        private enum Role { Date, Kind, Number, Text, DueDate, Debit, Credit, Amount, Balance }

        private static readonly Dictionary<string, Role> Headers = Labels(
            (Role.Date, "date trans_date transaction_date posting_date document_date invoice_date"),
            (Role.Kind, "type transaction transaction_type trans_type document_type doc_type"),
            (Role.Number, "reference ref ref_no reference_no invoice invoice_no invoice_number inv_no invoice_# document document_no document_number doc_no number no transaction_no transaction_number"),
            (Role.Text, "description details particulars transaction_details narrative activity comment"),
            (Role.DueDate, "due_date due date_due"),
            (Role.Debit, "debit debits charge charges dr invoiced debit_($) debit_$"),
            (Role.Credit, "credit credits payment payments paid cr received credit_($) credit_$ payments/credits"),
            (Role.Amount, "amount original_amount total value invoice_amount amount_($) amount_$ invoice_total"),
            (Role.Balance, "balance running_balance balance_due outstanding amount_outstanding amount_due owing balance_($) balance_$ open_balance"));

        private static readonly HashSet<string> AccountLabels = Set("account_no account_number account acc_no account_code account_ref customer_no customer_number customer_code customer_id account_id");
        private static readonly HashSet<string> DateLabels = Set("statement_date date_of_statement as_at as_of statement_as_at closing_date");
        private static readonly HashSet<string> OpeningLabels = Set("opening_balance previous_balance balance_brought_forward balance_b/f brought_forward last_balance");
        private static readonly HashSet<string> ClosingLabels = Set(
            "closing_balance statement_balance new_balance current_balance total_balance account_balance balance_outstanding outstanding_balance total_outstanding balance_due amount_due total_due "
            + "total_amount_due amount_payable total_payable balance_owing total_owing");

        private const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.Compiled;
        private static readonly Regex Money = new(@"^(?<open>\()?(?<minus>-)?\s?(?:[A-Z]{1,3}\$|[$\u00A3\u20AC]|[A-Z]{3}\s)?\s?(?<minus2>-)?(?<number>\d[\d,]*\.\d{2})(?<close>\))?(?<minus3>-)?\s?(?<side>CR|DR)?$", Ignore);
        private static readonly Regex OpeningRow = new(@"\b(?:opening|previous|brought\s+forward|b/f|b/fwd)\b", Ignore);
        private static readonly Regex CarriedRow = new(@"\b(?:carried\s+forward|c/f|c/fwd)\b", Ignore);
        private static readonly Regex ClosingRow = new(@"^(?:closing|total|balance\s+(?:due|outstanding|owing)|amount\s+(?:due|payable|owing)|current\s+balance|new\s+balance|statement\s+balance|outstanding)", Ignore);
        private static readonly Regex CreditNote = new(@"\b(?:credit\s*(?:note|memo|adj\w*)|adjustment\s+note|crn|c/n)\b|^(?:cn|cr)\b", Ignore);
        private static readonly Regex Payment = new(@"\b(?:payments?|receipts?|received|paid|eft|direct\s+debit|deposit|pmt)\b", Ignore);
        private static readonly Regex Invoice = new(@"\b(?:tax\s+)?inv(?:oice)?\b", Ignore);
        private static readonly Regex Adjustment = new(@"\b(?:adjust\w*|journal|interest|write[\s-]?off|fee)\b", Ignore);
        private static readonly Regex DocumentNumber = new(@"\S*\d\S*", RegexOptions.Compiled);
        private static readonly Regex AgeRange = new(@"^(?<from>\d{1,3})\s*(?:-|\u2013|to)\s*(?<to>\d{1,3})\s*(?:days?)?(?:\s+overdue)?$", Ignore);
        private static readonly Regex AgeOver = new(@"^(?:over|>|more\s+than)\s*(?<from>\d{1,3})\s*\+?\s*(?:days?)?(?:\s+overdue)?$|^(?<from>\d{1,3})\s*(?:\+\s*(?:days?)?|days?\s*(?:\+|and\s+over|&\s+over|or\s+more))(?:\s+overdue)?$", Ignore);
        private static readonly Regex AgeSingle = new(@"^(?<from>\d{1,3})\s*days?(?:\s+overdue)?$", Ignore);
        private const float GapPitches = 3f;

        private static Dictionary<string, Role> Labels(params (Role Role, string Names)[] roles) =>
            roles.SelectMany(r => r.Names.Split(' ').Select(n => (n, r.Role))).ToDictionary(x => x.n, x => x.Role);

        private static HashSet<string> Set(string names) => names.Split(' ').ToHashSet();

        /// <summary>The account a statement page is for; null when it prints none.</summary>
        public static string? AccountNumber(IPdfTextReader reader, int pageIndex)
        {
            var rows = BuildRows(reader.ExtractWordInfos(pageIndex));
            var (top, bottom) = Bounds(rows, HeaderRow(rows));
            return HeaderFieldDetector.FindLabelled(HeaderField.InvoiceNumber, AccountLabels, rows, pageIndex, top, bottom)?.Value;
        }

        public static StatementReading Detect(IPdfTextReader reader, PdfPages pages, CultureInfo culture)
        {
            var lines = new List<Line>();
            var contradictions = new List<string>();
            int unread = 0;
            string? account = null;
            DetectedHeaderField? date = null, openingLabel = null, closingLabel = null, totalLabel = null;
            Extracted<decimal>? opening = null, closingRow = null;
            ServicePeriod? period = null;
            AgingSummary? aging = null;

            for (int page = pages.First; page < pages.First + pages.Count; page++)
            {
                var rows = BuildRows(reader.ExtractWordInfos(page));
                int header = HeaderRow(rows);
                var (top, bottom) = Bounds(rows, header);
                if (header >= 0)
                {
                    var read = ReadRows(rows, header, page, culture, lines, contradictions);
                    unread += read.Unread;
                    bottom = read.Bottom;
                    // "Brought forward" at the top of a later page repeats the balance of the page before it.
                    if (pages.First == page || lines.Count == read.Added) opening ??= read.Opening;
                    closingRow = read.Closing ?? closingRow;
                }
                account ??= HeaderFieldDetector.FindLabelled(HeaderField.InvoiceNumber, AccountLabels, rows, page, top, bottom)?.Value;
                date ??= HeaderFieldDetector.FindLabelled(HeaderField.InvoiceDate, DateLabels, rows, page, top, bottom)
                    ?? HeaderFieldDetector.FindLabelled(HeaderField.InvoiceDate, Set("date issue_date date_issued"), rows, page, top, bottom);
                openingLabel ??= HeaderFieldDetector.FindLabelled(HeaderField.TotalAmount, OpeningLabels, rows, page, top, bottom);
                period ??= ServicePeriodReader.OnPage(reader, page, culture);
                int agingRow = rows.FindIndex(r => Ages(r) != null);
                aging = ReadAging(rows, agingRow) ?? aging;
                // The aging's own "Total" is not the statement's.
                var others = agingRow < 0 ? rows : rows.Where((_, i) => i != agingRow && i != agingRow + 1);
                closingLabel = HeaderFieldDetector.FindLabelled(HeaderField.TotalAmount, ClosingLabels, others, page, top, bottom) ?? closingLabel;
                // A bare "Total" may be that of the debits, so it counts only when nothing else names the balance.
                totalLabel = HeaderFieldDetector.FindLabelled(HeaderField.TotalAmount, Set("total"), others, page, top, bottom) ?? totalLabel;
            }

            Extracted<decimal>? Labelled(DetectedHeaderField? field) => field != null && ToMoney(field.Value) is { } value
                ? new(value, field.Value, field.PageIndex + 1, new Box(field.Region.X, field.Region.Y, field.Region.Width, field.Region.Height)) : null;
            Extracted<decimal>? Agreed(string what, Extracted<decimal>? inTable, Extracted<decimal>? labelled)
            {
                if (inTable != null && labelled != null && inTable.Value != labelled.Value)
                    contradictions.Add(Differ(what, inTable.Value, labelled.Value));
                return labelled ?? inTable;
            }
            opening = Agreed("opening", opening, Labelled(openingLabel));
            var closing = Agreed("closing", closingRow, Labelled(closingLabel ?? (closingRow == null ? totalLabel : null)));

            Extracted<DateOnly>? statementDate = date != null && DateTimeHelper.TryParseDate(date.Value, culture, out var day)
                ? new(day, date.Value, date.PageIndex + 1, new Box(date.Region.X, date.Region.Y, date.Region.Width, date.Region.Height)) : null;
            return new StatementReading(account, statementDate, period, opening, closing, aging, Entries(lines, opening?.Value), unread, contradictions);
        }

        private static string Differ(string what, decimal first, decimal second) =>
            string.Create(CultureInfo.InvariantCulture, $"The {what} balance is printed as {first:0.00} and as {second:0.00}.");

        // ── The entries ───────────────────────────────────────────────────────────────────────────

        private sealed record Line(StatementEntryType Type, Extracted<string>? Number, Extracted<DateOnly>? Date, Extracted<DateOnly>? DueDate,
            Extracted<decimal>? Net, Extracted<decimal>? Balance, string? Text);

        // The last column of the table may hold what is left of each entry, not the balance after it. The figures tell: a
        // running balance follows from the one before.
        private static List<StatementEntry> Entries(List<Line> lines, decimal? opening)
        {
            bool eachLeft = lines.Count > 0 && lines.All(l => l.Balance != null) && (lines.All(l => l.Net == null) || (lines.Count > 1 && !Runs(lines, opening)
                && lines.All(l => l.Net != null && Math.Abs(l.Balance!.Value) <= Math.Abs(l.Net.Value) && l.Balance.Value * l.Net.Value >= 0)));
            return lines.Select(l => new StatementEntry(l.Type, l.Number, l.Date, l.DueDate, eachLeft ? l.Balance! : l.Net!, eachLeft ? null : l.Balance, l.Text)).ToList();
        }

        private static bool Runs(List<Line> lines, decimal? opening)
        {
            int checkedRows = 0, right = 0;
            decimal? before = opening;
            foreach (var line in lines)
            {
                if (before != null && line.Net != null)
                {
                    checkedRows++;
                    if (Math.Abs(before.Value + line.Net.Value - line.Balance!.Value) <= 0.02m) right++;
                }
                before = line.Balance!.Value;
            }
            return right * 2 > checkedRows;
        }

        private static int HeaderRow(List<Row> rows) => rows.FindIndex(r => Roles(r) is { } roles
            && (roles.Contains(Role.Date) || roles.Contains(Role.Number)) && roles.Count(x => x != null) >= 3
            && roles.Any(x => x is Role.Debit or Role.Credit or Role.Amount or Role.Balance));

        private static Role?[]? Roles(Row row)
        {
            if (row.Cells.Count < 3) return null;
            var roles = row.Cells.Select(c => HeaderVariants(c.Text).Select(v => Headers.TryGetValue(v, out var role) ? role : (Role?)null).FirstOrDefault(r => r != null)).ToArray();
            // Two columns of one kind ("Invoice", "Reference"): the first one counts.
            for (int i = 0; i < roles.Length; i++)
                if (roles[i] != null && Array.IndexOf(roles, roles[i]) < i) roles[i] = roles[i] == Role.Number ? Role.Text : null;
            return roles;
        }

        private static (float? Top, float? Bottom) Bounds(List<Row> rows, int header) =>
            header < 0 ? (null, null) : (rows[header].Top, LastRow(rows, header) is var last && last > header ? rows[last].Y : rows[header].Y);

        // The entries end at the closing balance, the aging or a wide gap.
        private static int LastRow(List<Row> rows, int header)
        {
            var pitches = new List<float>();
            int last = header;
            for (int r = header + 1; r < rows.Count; r++)
            {
                if (Ages(rows[r]) != null || (ClosingRow.IsMatch(rows[r].Cells[0].Text.Trim()) && !OpeningRow.IsMatch(TextOf(rows[r])))) break;
                float gap = rows[r - 1].Y - rows[r].Y, usual = pitches.Count > 0 ? pitches.OrderBy(p => p).ElementAt(pitches.Count / 2) : rows[r].FontSize * 2f;
                if (gap > GapPitches * Math.Max(usual, rows[r].FontSize)) break;
                pitches.Add(gap);
                last = r;
            }
            return last;
        }

        private static string TextOf(Row row) => string.Join(" ", row.Cells.Select(c => c.Text));

        private static (int Added, int Unread, Extracted<decimal>? Opening, Extracted<decimal>? Closing, float Bottom) ReadRows(
            List<Row> rows, int header, int page, CultureInfo culture, List<Line> lines, List<string> contradictions)
        {
            var columns = rows[header].Cells;
            var roles = Roles(rows[header])!;
            bool invoices = columns.Where((_, i) => roles[i] == Role.Number).Any(c => Invoice.IsMatch(c.Text));
            int last = LastRow(rows, header), added = 0, unread = 0;
            Extracted<decimal>? opening = null, closing = null;

            for (int r = header + 1; r <= last; r++)
            {
                var row = rows[r];
                string[] texts = Texts(LayOut(row, columns));
                string Cell(Role role) => Array.IndexOf(roles, role) is >= 0 and var i ? texts[i].Trim() : string.Empty;
                Extracted<decimal>? Value(Role role) => Cell(role) is { Length: > 0 } text && ToMoney(text) is { } value ? new(value, text, page + 1, BoxOf(row, columns, Array.IndexOf(roles, role))) : null;
                Extracted<DateOnly>? Day(Role role) => Cell(role) is { Length: > 0 } text && DateTimeHelper.TryParseDate(text, culture, out var day) ? new(day, text, page + 1) : null;

                string words = string.Join(" ", new[] { Cell(Role.Kind), Cell(Role.Number), Cell(Role.Text) }.Where(t => t.Length > 0)), all = TextOf(row);
                Extracted<decimal>? debit = Value(Role.Debit), credit = Value(Role.Credit), amount = Value(Role.Amount), balance = Value(Role.Balance);
                if (OpeningRow.IsMatch(all) && (balance ?? amount ?? debit ?? credit) is { } start)
                {
                    if (balance == null && amount == null && debit == null) start = start with { Value = -Math.Abs(start.Value) };
                    if (opening != null && opening.Value != start.Value) contradictions.Add(Differ("opening", opening.Value, start.Value));
                    opening ??= start;
                    continue;
                }
                if (CarriedRow.IsMatch(all)) continue;
                if (ClosingRow.IsMatch(words) && balance != null)
                {
                    closing = balance;
                    continue;
                }

                var type = CreditNote.IsMatch(words) ? StatementEntryType.CreditNote
                    : Payment.IsMatch(words) ? StatementEntryType.Payment
                    : Invoice.IsMatch(words) ? StatementEntryType.Invoice
                    : Adjustment.IsMatch(words) ? StatementEntryType.Adjustment
                    : credit != null && debit == null ? StatementEntryType.Payment
                    : invoices ? StatementEntryType.Invoice : StatementEntryType.Other;
                Extracted<decimal>? net = null;
                // "Amount" next to "Paid" is what was charged.
                var charge = debit ?? (credit != null ? amount : null);
                if (charge != null || credit != null) net = (charge ?? credit)! with { Value = (charge?.Value ?? 0) - Math.Abs(credit?.Value ?? 0) };
                // One amount column: what reduces the balance may be printed without a sign.
                else if (amount != null) net = type is StatementEntryType.CreditNote or StatementEntryType.Payment ? amount with { Value = -Math.Abs(amount.Value) } : amount;

                bool figures = texts.Where((_, i) => roles[i] is Role.Debit or Role.Credit or Role.Amount or Role.Balance).Any(t => t.Any(char.IsDigit));
                bool amountColumns = roles.Any(x => x is Role.Debit or Role.Credit or Role.Amount);
                if (net == null && (amountColumns || balance == null))
                {
                    // No figures and no date of its own: the text of the entry above, continued.
                    if (!figures && Day(Role.Date) == null && added > 0) lines[^1] = lines[^1] with { Text = ((lines[^1].Text ?? "") + " " + all).Trim() };
                    else if (figures || Day(Role.Date) != null) unread++;
                    continue;
                }
                string number = Cell(Role.Number) is { Length: > 0 } own ? own : Cell(Role.Text);
                lines.Add(new Line(type, DocumentNumber.Match(number) is { Success: true } n ? new(n.Value, number, page + 1) : null,
                    Day(Role.Date), Day(Role.DueDate), net, balance, words.Length > 0 ? words : null));
                added++;
            }
            // A closing balance in the row right under the entries.
            if (closing == null && last + 1 < rows.Count && ClosingRow.IsMatch(rows[last + 1].Cells[0].Text.Trim()) && Array.IndexOf(roles, Role.Balance) is >= 0 and var b
                && Texts(LayOut(rows[last + 1], columns))[b] is { Length: > 0 } end && ToMoney(end) is { } total && !rows[last + 1].Cells[0].Text.Contains("total", StringComparison.OrdinalIgnoreCase))
                closing = new(total, end, page + 1);
            return (added, unread, opening, closing, last > header ? rows[last].Y : rows[header].Y);
        }

        private static Box? BoxOf(Row row, List<Cell> columns, int column) =>
            LayOut(row, columns)[column] is { Count: > 0 } cells ? new Box(cells.Min(c => c.X), row.Y, cells.Max(c => c.Right) - cells.Min(c => c.X), row.Top - row.Y) : null;

        // "1,234.50", "(110.00)", "110.00-", "110.00 CR": the last three are credits.
        private static decimal? ToMoney(string text)
        {
            var match = Money.Match(text.Trim());
            if (!match.Success || !decimal.TryParse(match.Groups["number"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value)) return null;
            bool negative = (match.Groups["open"].Success && match.Groups["close"].Success) || match.Groups["minus"].Success || match.Groups["minus2"].Success || match.Groups["minus3"].Success
                || match.Groups["side"].Value.Equals("CR", StringComparison.OrdinalIgnoreCase);
            return negative ? -value : value;
        }

        // ── Aging ─────────────────────────────────────────────────────────────────────────────────

        // Which bucket each cell of an aging header names: 0 current, 30, 60 or 90 days; -1 for another column ("Total").
        private static int[]? Ages(Row row)
        {
            if (row.Cells.Count < 3) return null;
            var ages = row.Cells.Select(c => Age(c.Text.Trim())).ToArray();
            return ages.Count(a => a >= 0) >= 3 && ages.Any(a => a > 0) ? ages : null;
        }

        private static int Age(string text)
        {
            if (Regex.IsMatch(text, @"^(?:current|not\s+(?:yet\s+)?due)$", RegexOptions.IgnoreCase)) return 0;
            static int Bucket(int lastDay) => lastDay <= 30 ? 30 : lastDay <= 60 ? 60 : 90;
            if (AgeRange.Match(text) is { Success: true } range) return Bucket(int.Parse(range.Groups["to"].Value, CultureInfo.InvariantCulture));
            if (AgeOver.Match(text) is { Success: true } over) return Bucket(int.Parse(over.Groups["from"].Value, CultureInfo.InvariantCulture) + 1);
            if (AgeSingle.Match(text) is { Success: true } single) return Bucket(int.Parse(single.Groups["from"].Value, CultureInfo.InvariantCulture));
            return -1;
        }

        private static AgingSummary? ReadAging(List<Row> rows, int header)
        {
            if (header < 0 || header + 1 >= rows.Count) return null;
            var ages = Ages(rows[header])!;
            string[] texts = Texts(LayOut(rows[header + 1], rows[header].Cells));
            decimal? Sum(int age)
            {
                var values = texts.Where((_, i) => ages[i] == age).Select(ToMoney).ToList();
                return values.Count == 0 || values.Any(v => v == null) ? null : values.Sum();
            }
            var aging = new AgingSummary(Sum(0), Sum(30), Sum(60), Sum(90));
            return aging is { Current: null, Days30: null, Days60: null, Days90Plus: null } ? null : aging;
        }
    }
}
