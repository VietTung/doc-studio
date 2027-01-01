namespace DocumentExtraction.Pdf.Template
{
    /// <summary>Works a line's quantity out of its total, price and discount, when the page prints none.</summary>
    public static class MissingQuantity
    {
        /// <summary>
        /// The discount may be a percentage, a fraction (0.05 for 5%) or an amount off the line, or be in the price already.
        /// The reading that gives a whole quantity is the one. Failing that, a "%" or "$" in the cell or the header decides.
        /// </summary>
        /// <param name="text">The discount cell as printed.</param>
        /// <param name="header">The discount column's header.</param>
        /// <returns>Null when nothing tells: 180 at 10 with a bare "10.00" is 20 less 10%, or 19 less $10.</returns>
        public static double? Solve(double total, double price, double discount, string? text, string? header)
        {
            if (total == 0 || price == 0) return null;
            double amount = Math.Abs(total), unit = Math.Abs(price), off = Math.Abs(discount), sign = Math.Sign(total) * Math.Sign(price);
            double asPriced = amount / unit;
            if (off == 0) return sign * Math.Round(asPriced, 2);

            text ??= string.Empty;
            header ??= string.Empty;
            bool percentCell = text.Contains('%'), dollarCell = text.Contains('$');
            bool signed = percentCell || dollarCell || header.Contains('%');

            // Each reading's quantity, and what one unit costs by it.
            var readings = new List<(double Quantity, double Net)>();
            void Percentage(double percent)
            {
                double net = unit * (1 - percent / 100);
                if (net > 0) readings.Add((amount / net, net));
            }
            if (!dollarCell) Percentage(off);
            if (!dollarCell && !percentCell && off < 1) Percentage(off * 100);
            if (!percentCell && !header.Contains('%')) readings.Add(((amount + off) / unit, unit));
            if (readings.Count == 0) return sign * Math.Round(asPriced, 2);

            // The total is printed in cents: a whole quantity is within half a cent of it.
            bool Whole(double quantity, double net) => Math.Round(quantity) >= 1 && Math.Abs(quantity - Math.Round(quantity)) * net <= 0.00501;
            var whole = readings.Where(r => Whole(r.Quantity, r.Net)).Select(r => Math.Round(r.Quantity)).Distinct().ToList();
            if (whole.Count == 1) return sign * whole[0];
            if (whole.Count == 0 && Whole(asPriced, unit)) return sign * Math.Round(asPriced);
            return signed ? sign * Math.Round(readings[0].Quantity, 3) : null;
        }
    }
}