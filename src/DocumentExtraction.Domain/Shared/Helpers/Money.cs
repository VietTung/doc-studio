using System.Globalization;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    /// <summary>
    /// The boundary between extraction, which reads figures as <c>double</c>, and processing, which calculates in
    /// <c>decimal</c> so that a cent is a cent.
    /// </summary>
    public static class Money
    {
        // Far above any invoice, and low enough that quantity x price x tax stays inside decimal's range.
        private const double Largest = 1e13;

        /// <summary>A figure that was read, as a decimal. One no invoice can hold (not a number, or 10^13 and up) is 0: not read.</summary>
        public static decimal FromDouble(double value) => FromDouble((double?)value) ?? 0m;

        /// <summary>As above, with null for a figure that was not read.</summary>
        public static decimal? FromDouble(double? value) =>
            value is double v && double.IsFinite(v) && Math.Abs(v) < Largest ? (decimal)v : null;

        /// <summary>
        /// As above, for comparing with the page: a figure no invoice can hold was printed, so it stays too large to agree
        /// with anything instead of passing for one that was not read.
        /// </summary>
        public static decimal? Printed(double? value) => value is null ? null : FromDouble(value) ?? (decimal)Largest;

        /// <summary>One unit at the given number of decimals: 2 is 0.01, 0 is 1, -1 is 10.</summary>
        public static decimal Unit(int decimals) => (decimal)Math.Pow(10, -decimals);

        /// <summary>A plain number as <c>double.TryParse</c> reads it, in the current culture; false also for one no invoice can hold.</summary>
        public static bool TryParse(string? text, out decimal value)
        {
            decimal? read = double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out double number) ? FromDouble((double?)number) : null;
            value = read ?? 0m;
            return read != null;
        }
    }
}
