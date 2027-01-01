using System.Globalization;
using System.Text;

namespace DocumentExtraction.Tests
{
    /// <summary>
    /// Generates clean, visually styled, 100% synthetic sample invoice PDFs (no real company, product or client)
    /// for offline tests and the portfolio demo's one-click sample loader.
    /// The ABNs pass the ABN checksum, which the detector needs, but their last nine digits are not a valid ACN,
    /// so no company can hold them.
    /// Coordinates are PDF-native (A4: 595 x 842 pts, origin bottom-left).
    /// </summary>
    public static class SampleInvoiceGenerator
    {
        public sealed record TextItem(float X, float Y, float Size, string Text, bool Bold = false);
        public sealed record LineRule(float X1, float Y1, float X2, float Y2, float Gray = 0.78f, float Width = 0.6f);
        public sealed record RectFill(float X, float Y, float W, float H, float R, float G, float B);

        public static byte[] BuildA4Page(
            IEnumerable<TextItem> texts,
            IEnumerable<LineRule>? rules = null,
            IEnumerable<RectFill>? fills = null) =>
            BuildA4Pages(new Page(texts, rules, fills));

        public sealed record Page(IEnumerable<TextItem> Texts, IEnumerable<LineRule>? Rules = null, IEnumerable<RectFill>? Fills = null);

        public static byte[] BuildA4Pages(params Page[] pages)
        {
            // Objects: 1 catalog, 2 page list, 3 first page, 4 and 5 fonts, 6 first content; then page and content in pairs.
            static int PageObject(int i) => i == 0 ? 3 : 5 + 2 * i;
            static int ContentObject(int i) => i == 0 ? 6 : 6 + 2 * i;
            // Japanese text needs a font of its own. Its objects come last, and only then, so other files stay as they were.
            string wide = pages.SelectMany(p => p.Texts).Any(t => IsWide(t.Text)) ? $" /F3 {7 + 2 * (pages.Length - 1)} 0 R" : "";
            string PageDictionary(int i) =>
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R{wide} >> >> /Contents {ContentObject(i)} 0 R >>";

            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                $"<< /Type /Pages /Kids [{string.Join(" ", pages.Select((_, i) => PageObject(i) + " 0 R"))}] /Count {pages.Length} >>",
                PageDictionary(0),
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>",
                ContentStream(pages[0]),
            };
            for (int i = 1; i < pages.Length; i++)
            {
                objects.Add(PageDictionary(i));
                objects.Add(ContentStream(pages[i]));
            }
            if (wide != "") objects.AddRange(WideFont(objects.Count + 1, pages.SelectMany(p => p.Texts).Where(t => IsWide(t.Text)).SelectMany(t => t.Text)));
            return BuildRawPdf(objects.ToArray());
        }

        private static bool IsWide(string text) => text.Any(c => c > 0xFF);

        // No font file: every character's code is its Unicode number, which is all a text reader needs. A viewer substitutes a font.
        private static IEnumerable<string> WideFont(int first, IEnumerable<char> used)
        {
            var blocks = used.Distinct().Order().Select(c => $"<{(int)c:X4}> <{(int)c:X4}>").Chunk(100).Select(b => $"{b.Length} beginbfchar\n{string.Join("\n", b)}\nendbfchar\n");
            string map = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Same def /CMapType 2 def\n1 begincodespacerange <0000> <FFFF> endcodespacerange\n"
                + string.Concat(blocks) + "endcmap end end\n";
            yield return $"<< /Type /Font /Subtype /Type0 /BaseFont /SampleGothic /Encoding /Identity-H /DescendantFonts [{first + 1} 0 R] /ToUnicode {first + 3} 0 R >>";
            yield return $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /SampleGothic /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {first + 2} 0 R /DW 1000 /W [32 255 500] >>";
            yield return "<< /Type /FontDescriptor /FontName /SampleGothic /Flags 4 /FontBBox [0 -200 1000 900] /ItalicAngle 0 /Ascent 880 /Descent -120 /CapHeight 700 /StemV 80 >>";
            yield return $"<< /Length {map.Length} >>\nstream\n{map}endstream";
        }

        private static string ContentStream(Page page)
        {
            var (texts, rules, fills) = page;
            var content = new StringBuilder();

            if (fills != null)
            {
                foreach (var f in fills)
                {
                    content.Append(CultureInfo.InvariantCulture, $"{f.R:0.###} {f.G:0.###} {f.B:0.###} rg {f.X:0.##} {f.Y:0.##} {f.W:0.##} {f.H:0.##} re f\n");
                }
            }

            if (rules != null)
            {
                foreach (var r in rules)
                {
                    content.Append(CultureInfo.InvariantCulture, $"{r.Gray:0.###} G {r.Width:0.##} w {r.X1:0.##} {r.Y1:0.##} m {r.X2:0.##} {r.Y2:0.##} l S\n");
                }
            }

            content.Append("0 0 0 rg\n");
            foreach (var t in texts)
            {
                if (IsWide(t.Text))
                {
                    content.Append(CultureInfo.InvariantCulture, $"BT /F3 {t.Size:0.##} Tf {t.X:0.##} {t.Y:0.##} Td <{string.Concat(t.Text.Select(c => ((int)c).ToString("X4")))}> Tj ET\n");
                    continue;
                }
                string font = t.Bold ? "/F2" : "/F1";
                string escaped = t.Text.Replace(@"\", @"\\").Replace("(", @"\(").Replace(")", @"\)");
                content.Append(CultureInfo.InvariantCulture, $"BT {font} {t.Size:0.##} Tf {t.X:0.##} {t.Y:0.##} Td ({escaped}) Tj ET\n");
            }

            return $"<< /Length {content.Length} >>\nstream\n{content}endstream";
        }

        private static byte[] BuildRawPdf(params string[] objects)
        {
            var pdf = new StringBuilder("%PDF-1.7\n");
            var offsets = new List<int>(objects.Length);
            for (int i = 0; i < objects.Length; i++)
            {
                offsets.Add(pdf.Length);
                pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
            }
            int xref = pdf.Length;
            pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
            foreach (int o in offsets) pdf.Append(o.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n")
               .Append(xref).Append("\n%%EOF\n");
            return Encoding.Latin1.GetBytes(pdf.ToString()); // for the pound sign; one byte per character, as the offsets assume
        }

        /// <summary>Sample 1: Standard Tax-Exclusive wholesale invoice (10% GST added at footer).</summary>
        public static byte[] TaxExclusiveSample()
        {
            var fills = new List<RectFill>
            {
                new(40, 742, 515, 62, 0.95f, 0.97f, 1.0f),
                new(40, 578, 515, 22, 0.93f, 0.94f, 0.96f),
            };
            var rules = new List<LineRule>
            {
                new(40, 742, 555, 742, 0.70f, 1.0f),
                new(40, 600, 555, 600, 0.45f, 0.9f),
                new(40, 578, 555, 578, 0.45f, 0.9f),
                new(40, 480, 555, 480, 0.70f, 0.8f),
                new(355, 412, 555, 412, 0.40f, 1.0f),
            };

            var texts = new List<TextItem>
            {
                new(52, 780, 16, "SAMPLE SUPPLIER A PTY LTD", true),
                new(52, 762, 9, "1 Example Street, Sampletown NSW 2000"),
                new(52, 749, 9, "ABN: 80 000 000 001"),
                new(415, 778, 18, "TAX INVOICE", true),

                new(52, 712, 9, "Bill To:", true),
                new(52, 698, 9, "Sample Customer A"),
                new(52, 685, 9, "10 Example Road, Sampletown VIC 3000"),

                new(355, 712, 9, "Invoice Number:", true), new(455, 712, 9, "SAMPLE-0001"),
                new(355, 696, 9, "Invoice Date:", true),   new(455, 696, 9, "14/10/2026"),
                new(355, 680, 9, "Due Date:", true),       new(455, 680, 9, "28/10/2026"),
                new(355, 664, 9, "Order Ref:", true),      new(455, 664, 9, "PO-0001"),

                // Table header
                new(48, 585, 9, "Code", true),
                new(112, 585, 9, "Description", true),
                new(310, 585, 9, "Unit", true),
                new(358, 585, 9, "Qty", true),
                new(408, 585, 9, "Unit Price", true),
                new(492, 585, 9, "Amount", true),

                // Line items (ex GST: 120 + 68 + 90 + 36 = 314.00; GST 10% = 31.40; Total = 345.40)
                new(48, 558, 9, "SMP-A1"), new(112, 558, 9, "Sample Product A1 (bag)"), new(310, 558, 9, "BAG"), new(362, 558, 9, "5"),  new(412, 558, 9, "24.00"), new(495, 558, 9, "120.00"),
                new(48, 538, 9, "SMP-A2"),  new(112, 538, 9, "Sample Product A2 (carton)"),  new(310, 538, 9, "CTN"), new(362, 538, 9, "2"),  new(412, 538, 9, "34.00"), new(495, 538, 9, "68.00"),
                new(48, 518, 9, "SMP-A3"), new(112, 518, 9, "Sample Product A3 (box)"),   new(310, 518, 9, "BOX"), new(362, 518, 9, "3"),  new(412, 518, 9, "30.00"), new(495, 518, 9, "90.00"),
                new(48, 498, 9, "SMP-A4"), new(112, 498, 9, "Sample Product A4 (bottle)"), new(310, 498, 9, "BTL"), new(362, 498, 9, "4"),  new(412, 498, 9, "9.00"),  new(495, 498, 9, "36.00"),

                // Summary totals
                new(365, 456, 9, "Sub Total:", true),      new(492, 456, 9, "$314.00"),
                new(365, 436, 9, "GST (10%):", true),      new(492, 436, 9, "$31.40"),
                new(365, 418, 10, "Total Amount:", true),  new(490, 418, 10, "$345.40", true),

                new(52, 360, 8, "Payment Terms: 14 days net. All line amounts are exclusive of GST."),
            };

            return BuildA4Page(texts, rules, fills);
        }

        /// <summary>
        /// A small one-page document for the document-kind tests (not a demo sample): two lines ex GST, 100 + 50, GST 15,
        /// total 165, with the given title and header fields.
        /// </summary>
        public static byte[] TitledDocument(string title, bool negative, params (string Label, string Value)[] header)
        {
            string sign = negative ? "-" : "";
            var texts = new List<TextItem>
            {
                new(52, 780, 14, "SAMPLE SUPPLIER A PTY LTD", true),
                new(52, 749, 9, "ABN: 80 000 000 001"),
                new(395, 778, 18, title, true),

                new(48, 585, 9, "Code", true), new(112, 585, 9, "Description", true), new(358, 585, 9, "Qty", true),
                new(408, 585, 9, "Unit Price", true), new(492, 585, 9, "Amount", true),
                new(48, 558, 9, "SMP-A1"), new(112, 558, 9, "Sample Product A1"), new(362, 558, 9, sign + "10"), new(412, 558, 9, "10.00"), new(495, 558, 9, sign + "100.00"),
                new(48, 538, 9, "SMP-A2"), new(112, 538, 9, "Sample Product A2"), new(362, 538, 9, sign + "2"), new(412, 538, 9, "25.00"), new(495, 538, 9, sign + "50.00"),

                new(365, 456, 9, "Sub Total:", true), new(492, 456, 9, sign + "$150.00"),
                new(365, 436, 9, "GST (10%):", true), new(492, 436, 9, sign + "$15.00"),
                new(365, 418, 10, "Total Amount:", true), new(490, 418, 10, sign + "$165.00", true),
            };
            float y = 712;
            foreach (var (label, value) in header)
            {
                texts.Add(new(340, y, 9, label, true));
                texts.Add(new(455, y, 9, value));
                y -= 16;
            }
            return BuildA4Page(texts, new List<LineRule> { new(40, 600, 555, 600, 0.45f, 0.9f), new(40, 578, 555, 578, 0.45f, 0.9f), new(40, 480, 555, 480, 0.70f, 0.8f) });
        }

        /// <summary>Sample 2: Tax-Inclusive invoice (unit prices and line totals already include 10% GST).</summary>
        public static byte[] TaxInclusiveSample()
        {
            var fills = new List<RectFill>
            {
                new(40, 742, 515, 62, 0.96f, 0.99f, 0.96f),
                new(40, 578, 515, 22, 0.92f, 0.95f, 0.93f),
            };
            var rules = new List<LineRule>
            {
                new(40, 742, 555, 742, 0.65f, 1.0f),
                new(40, 600, 555, 600, 0.45f, 0.9f),
                new(40, 578, 555, 578, 0.45f, 0.9f),
                new(40, 480, 555, 480, 0.70f, 0.8f),
                new(355, 412, 555, 412, 0.40f, 1.0f),
            };

            var texts = new List<TextItem>
            {
                new(52, 780, 16, "SAMPLE SUPPLIER B PTY LTD", true),
                new(52, 762, 9, "2 Example Street, Sampletown QLD 4000"),
                new(52, 749, 9, "ABN: 61 000 000 002"),
                new(415, 778, 18, "TAX INVOICE", true),

                new(52, 712, 9, "Customer:", true),
                new(52, 698, 9, "Sample Customer B"),
                new(52, 685, 9, "20 Example Road, Sampletown SA 5000"),

                new(355, 712, 9, "Invoice No:", true),     new(455, 712, 9, "SAMPLE-0002"),
                new(355, 696, 9, "Invoice Date:", true),   new(455, 696, 9, "21/10/2026"),
                new(355, 680, 9, "Due Date:", true),       new(455, 680, 9, "04/11/2026"),

                // Table header
                new(48, 585, 9, "Item Code", true),
                new(112, 585, 9, "Description", true),
                new(295, 585, 9, "Qty", true),
                new(335, 585, 9, "Unit Price", true),
                new(415, 585, 9, "GST", true),
                new(472, 585, 9, "Total (Inc)", true),

                // Tax-inclusive rows: 3*22=66 (GST 6), 2*55=110 (GST 10), 4*16.50=66 (GST 6), 5*11=55 (GST 5)
                // Total Inc GST = 297.00, SubTotal Ex = 270.00, GST = 27.00
                new(48, 558, 9, "SMP-B1"), new(112, 558, 9, "Sample Product B1"), new(300, 558, 9, "3"), new(342, 558, 9, "22.00"), new(418, 558, 9, "6.00"),  new(482, 558, 9, "66.00"),
                new(48, 538, 9, "SMP-B2"), new(112, 538, 9, "Sample Product B2"),    new(300, 538, 9, "2"), new(342, 538, 9, "55.00"), new(418, 538, 9, "10.00"), new(482, 538, 9, "110.00"),
                new(48, 518, 9, "SMP-B3"), new(112, 518, 9, "Sample Product B3"),     new(300, 518, 9, "4"), new(342, 518, 9, "16.50"), new(418, 518, 9, "6.00"),  new(482, 518, 9, "66.00"),
                new(48, 498, 9, "SMP-B4"), new(112, 498, 9, "Sample Product B4"),     new(300, 498, 9, "5"), new(342, 498, 9, "11.00"), new(418, 498, 9, "5.00"),  new(482, 498, 9, "55.00"),

                // Summary totals
                new(360, 456, 9, "Sub Total:", true),       new(480, 456, 9, "$270.00"),
                new(360, 436, 9, "GST (10%):", true),       new(480, 436, 9, "$27.00"),
                new(360, 418, 10, "Total Amount:", true),   new(478, 418, 10, "$297.00", true),

                new(52, 360, 8, "All unit prices and line totals shown above are inclusive of 10% GST."),
            };

            return BuildA4Page(texts, rules, fills);
        }

        /// <summary>Sample 3: Multi-column wholesale invoice with line discounts and mixed GST/GST-free items.</summary>
        public static byte[] DiscountAndMixedTaxSample()
        {
            var fills = new List<RectFill>
            {
                new(40, 742, 515, 62, 0.99f, 0.97f, 0.94f),
                new(40, 578, 515, 22, 0.96f, 0.93f, 0.89f),
            };
            var rules = new List<LineRule>
            {
                new(40, 742, 555, 742, 0.68f, 1.0f),
                new(40, 600, 555, 600, 0.45f, 0.9f),
                new(40, 578, 555, 578, 0.45f, 0.9f),
                new(40, 462, 555, 462, 0.70f, 0.8f),
                new(355, 394, 555, 394, 0.40f, 1.0f),
            };

            var texts = new List<TextItem>
            {
                new(52, 780, 16, "SAMPLE SUPPLIER C PTY LTD", true),
                new(52, 762, 9, "3 Example Street, Sampletown WA 6000"),
                new(52, 749, 9, "ABN: 42 000 000 003"),
                new(415, 778, 18, "TAX INVOICE", true),

                new(52, 712, 9, "Deliver To:", true),
                new(52, 698, 9, "Sample Customer C"),
                new(52, 685, 9, "30 Example Road, Sampletown WA 6160"),

                new(355, 712, 9, "Invoice Number:", true), new(455, 712, 9, "SAMPLE-0003"),
                new(355, 696, 9, "Invoice Date:", true),   new(455, 696, 9, "25/10/2026"),
                new(355, 680, 9, "Due Date:", true),       new(455, 680, 9, "24/11/2026"),

                // Table header
                new(46, 585, 9, "SKU", true),
                new(105, 585, 9, "Product", true),
                new(285, 585, 9, "Qty", true),
                new(326, 585, 9, "Unit Price", true),
                new(395, 585, 9, "Disc %", true),
                new(445, 585, 9, "GST", true),
                new(492, 585, 9, "Ext Price", true),

                // Rows (ex GST with 10% discount on row 1, GST-free fresh produce on row 3):
                // Row 1: 10 * 15.00 * 0.90 = 135.00 (GST 13.50)
                // Row 2:  4 * 25.00        = 100.00 (GST 10.00)
                // Row 3:  6 * 12.00        =  72.00 (GST  0.00 - fresh produce)
                // Row 4:  2 * 40.00        =  80.00 (GST  8.00)
                // SubTotal = 387.00, GST = 31.50, Total = 418.50
                new(46, 558, 9, "SMP-C1"), new(105, 558, 9, "Sample Product C1"),   new(288, 558, 9, "10"), new(332, 558, 9, "15.00"), new(400, 558, 9, "10%"), new(447, 558, 9, "13.50"), new(496, 558, 9, "135.00"),
                new(46, 538, 9, "SMP-C2"), new(105, 538, 9, "Sample Product C2"),new(288, 538, 9, "4"),  new(332, 538, 9, "25.00"), new(400, 538, 9, "0%"),  new(447, 538, 9, "10.00"), new(496, 538, 9, "100.00"),
                new(46, 518, 9, "SMP-C3"), new(105, 518, 9, "Sample Fresh Product C3"), new(288, 518, 9, "6"),  new(332, 518, 9, "12.00"), new(400, 518, 9, "0%"),  new(447, 518, 9, "0.00"),  new(496, 518, 9, "72.00"),
                new(46, 498, 9, "SMP-C4"), new(105, 498, 9, "Sample Product C4"),   new(288, 498, 9, "2"),  new(332, 498, 9, "40.00"), new(400, 498, 9, "0%"),  new(447, 498, 9, "8.00"),  new(496, 498, 9, "80.00"),

                // Summary totals
                new(365, 438, 9, "Sub Total:", true),      new(494, 438, 9, "$387.00"),
                new(365, 418, 9, "GST:", true),            new(494, 418, 9, "$31.50"),
                new(365, 400, 10, "Invoice Total:", true), new(492, 400, 10, "$418.50", true),

                new(52, 342, 8, "Mixed GST supply: the fresh product is GST-free; the other products carry 10% GST."),
            };

            return BuildA4Page(texts, rules, fills);
        }
    }
}
