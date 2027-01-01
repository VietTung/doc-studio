using System.Globalization;
using DocumentExtraction.Domain.Documents;

namespace DocumentExtraction.Processing
{
    /// <summary>
    /// Checks a statement of account against itself. Its confidence, out of 100 points:
    /// <list type="bullet">
    /// <item>Entries, 40: the share of rows that were read completely (an amount, and a date or a document number).</item>
    /// <item>Balance, 40: the opening balance and the entries give the printed closing balance, or they don't.</item>
    /// <item>Running balance and aging, 20: the share of printed balances that follow from the one before, and an aging that
    /// adds up to the closing balance. Half marks when the statement prints neither: nothing is wrong, nothing is confirmed.</item>
    /// </list>
    /// </summary>
    public static class StatementReconciler
    {
        public const string Formula = "0.4 × entries read + 0.4 × opening to closing balance + 0.2 × running balance and aging, rounded to 2 decimals";
        private const decimal Tolerance = 0.02m;

        /// <param name="unreadRows">Rows among the entries that could not be read.</param>
        /// <param name="contradictions">Figures the statement prints twice with different values.</param>
        /// <returns>Null for a statement without entries: there is nothing to check.</returns>
        public static StatementReconciliation? Reconcile(StatementDocument statement, int unreadRows, IReadOnlyList<string> contradictions)
        {
            var entries = statement.Entries;
            if (entries.Count == 0) return null;

            decimal opening = statement.OpeningBalance?.Value ?? 0, sum = entries.Sum(e => e.Amount.Value), calculated = opening + sum;
            decimal? printed = statement.ClosingBalance?.Value, difference = calculated - printed;
            bool balanced = difference is { } off && Math.Abs(off) <= Tolerance;

            // From the printed balance before it, not the calculated one, so one wrong row is one row.
            var wrong = new List<int>();
            int running = 0;
            decimal? before = opening;
            for (int i = 0; i < entries.Count; i++)
            {
                var balance = entries[i].RunningBalance?.Value;
                if (balance != null && before != null)
                {
                    running++;
                    if (Math.Abs(before.Value + entries[i].Amount.Value - balance.Value) > Tolerance) wrong.Add(i);
                }
                before = balance ?? before + entries[i].Amount.Value;
            }

            decimal? aging = statement.Aging is { } a ? (a.Current ?? 0) + (a.Days30 ?? 0) + (a.Days60 ?? 0) + (a.Days90Plus ?? 0) : null;
            bool agingRight = aging != null && Math.Abs(aging.Value - (printed ?? calculated)) <= Tolerance;

            var problems = new List<string>(contradictions);
            if (unreadRows > 0) problems.Add($"{unreadRows} row(s) among the entries could not be read.");
            if (printed == null) problems.Add("No closing balance was read on the page.");
            else if (!balanced)
                problems.Add(Text($"{(statement.OpeningBalance == null ? "No opening balance was read; the entries" : Text($"Opening balance {opening:0.00} and the entries"))} give {calculated:0.00}, but the printed closing balance is {printed:0.00}."));
            if (wrong.Count > 0) problems.Add($"The balance printed on these rows does not follow from the one before: {string.Join(", ", wrong.Select(i => entries[i].DocNumber?.Value ?? (i + 1).ToString(CultureInfo.InvariantCulture)))}.");
            if (aging != null && !agingRight) problems.Add(Text($"The aging adds up to {aging:0.00}, not to the balance of {printed ?? calculated:0.00}."));

            int complete = entries.Count(e => e.Date != null || e.DocNumber != null), rows = entries.Count + unreadRows;
            double entriesValue = (double)complete / rows, balanceValue = balanced ? 1 : 0;
            var shares = new List<double>();
            if (running > 0) shares.Add((double)(running - wrong.Count) / running);
            if (aging != null) shares.Add(agingRight ? 1 : 0);
            double checksValue = shares.Count > 0 ? shares.Average() : 0.5;

            var parts = new List<ConfidencePart>
            {
                new("Entries", entriesValue, 0.4, entriesValue * 0.4, $"{complete} of {rows} row(s) read with an amount and a date or a number."),
                new("Balance", balanceValue, 0.4, balanceValue * 0.4, printed == null ? "No closing balance was read."
                    : Text($"{opening:0.00} + {sum:0.00} = {calculated:0.00}; the printed closing balance is {printed:0.00}.")),
                new("Running balance and aging", checksValue, 0.2, checksValue * 0.2, shares.Count == 0 ? "Neither is printed: half marks."
                    : string.Join(" ", new[]
                    {
                        running > 0 ? $"{running - wrong.Count} of {running} running balance(s) follow." : "No running balance is printed.",
                        aging != null ? Text($"The aging adds up to {aging:0.00}.") : "No aging is printed.",
                    })),
            };
            return new StatementReconciliation(opening, sum, calculated, printed, difference, running, wrong, aging, problems,
                new ConfidenceBreakdown(Math.Round(parts.Sum(p => p.Points), 2), parts, Formula));
        }

        private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
