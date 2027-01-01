using System.Drawing;
using static DocumentExtraction.Pdf.AutoDetect.LineItemTableDetector;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>
    /// Finds a line-items table printed on its side: the field names down the left, one column per item (or a single item
    /// as a list of labels and values). The grid is turned and mapped exactly as a horizontal table is.
    /// Only a table whose own arithmetic confirms it is returned: labels with values beside them are everywhere on an
    /// invoice, and quantity x price = total is what tells an item from the rest.
    /// </summary>
    internal static class TransposedTableDetector
    {
        private const int MinFields = 3;
        // Labels start at the same place, within a few points.
        private const float LabelAlignment = 5f;
        // The next label is at most this many font heights below.
        private const float LabelSpacing = 3.5f;

        public static DetectedTable? Detect(List<Row> rows, int pageIndex)
        {
            DetectedTable? best = null;
            for (int start = 0; start < rows.Count; start++)
            {
                var block = BlockFrom(rows, start);
                if (block.Count < MinFields) continue;
                var table = Turn(block, pageIndex);
                if (table != null && (best == null || table.PassedRows > best.PassedRows)) best = table;
                start += block.Count - 1;
            }
            return best;
        }

        private static List<Row> BlockFrom(List<Row> rows, int start)
        {
            var block = new List<Row>();
            bool hasTotal = false;
            for (int r = start; r < rows.Count; r++)
            {
                var cells = rows[r].Cells;
                if (cells.Count < 2 || !NamesAField(cells[0].Text)) break;
                if (block.Count > 0 && (Math.Abs(cells[0].X - block[0].Cells[0].X) > LabelAlignment || block[^1].Y - rows[r].Y > LabelSpacing * rows[r].FontSize)) break;
                // A second total is the invoice's, printed right under the items.
                bool total = NamesALineTotal(cells[0].Text);
                if (total && hasTotal) break;
                hasTotal |= total;
                block.Add(rows[r]);
            }
            return block;
        }

        private static DetectedTable? Turn(List<Row> block, int pageIndex)
        {
            var labels = block.Select(r => r.Cells[0].Text).ToList();
            // The fullest row shows where the items stand.
            var columns = block.OrderByDescending(r => r.Cells.Count).First().Cells.Skip(1).ToList();
            var items = columns.Select(_ => Enumerable.Repeat(string.Empty, block.Count).ToArray()).ToList();
            for (int r = 0; r < block.Count; r++)
                foreach (var cell in block[r].Cells.Skip(1))
                {
                    var item = items[NearestColumn(columns, cell)];
                    item[r] = (item[r] + " " + cell.Text).Trim();
                }

            if (MapGrid(labels, items) is not { } map || map.Passed == 0 || map.Passed < 0.8 * items.Count) return null;

            float left = block.Min(r => r.Cells[0].X), labelRight = block.Max(r => r.Cells[0].Right), right = block.Max(r => r.Cells[^1].Right);
            float top = block[0].Top, bottom = block[^1].Y - 1f;
            float valuesLeft = Math.Max(labelRight, block.Min(r => r.Cells[1].X) - 1f);
            return new DetectedTable(pageIndex,
                RectangleF.FromLTRB(left - 1f, bottom, labelRight + 1f, top),
                RectangleF.FromLTRB(valuesLeft, bottom, right + 1f, top),
                labels.Select((label, i) => new DetectedColumn(i, label.Trim().TrimEnd(':'), map.Fields[i], map.Scores[i], valuesLeft, right, map.Contested[i], items.Any(t => t[i].Length > 0))).ToList(),
                items, map.Checkable, map.Passed, map.StrongPassed,
                map.StrongPassed > 0 ? DetectionConfidence.High : DetectionConfidence.Medium, "transposed",
                new[] { "The field names stand down the side of this table, so it cannot be kept as a template." })
            { Layout = TableLayout.Transposed };
        }
    }
}
