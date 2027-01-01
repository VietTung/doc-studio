using System.Drawing;
using DocumentExtraction.Pdf.Template;

namespace DocumentExtraction.Pdf.AutoDetect
{
    /// <summary>One template section filled by auto-detection.</summary>
    /// <param name="SectionType">The template section class name, e.g. <c>SectionInvoiceDetailsQuantity</c>.</param>
    /// <param name="Field">The catalog field it came from, e.g. <c>Quantity</c>.</param>
    /// <param name="Source">What was printed on the page: the column header, or the label of a header field.</param>
    /// <param name="Region">PDF points, bottom-left origin, Y = bottom edge.</param>
    public sealed record MappedSection(string SectionType, string Field, string Source, RectangleF Region, double Score);

    /// <summary>A generated template, plus what was and wasn't put into it.</summary>
    /// <param name="Mapped">Sections that received a region.</param>
    /// <param name="NotRepresentable">Detected columns whose field has no section in the template model, so they were left out.</param>
    public sealed record AutoTemplateResult(
        InvoicePageTemplate Template,
        IReadOnlyList<MappedSection> Mapped,
        IReadOnlyList<string> NotRepresentable);

    /// <summary>
    /// Turns a detected line-items table into an <see cref="InvoicePageTemplate"/>.
    ///
    /// <para>It starts from <see cref="InvoicePageTemplate.BuildDefaultTemplate"/>, so the template has every section
    /// the engine expects, and stamps <see cref="RegionCoordinates.BottomLeft"/> because the detected regions are
    /// already in PDF-native coordinates. Without that stamp the engine and the web editor would each flip them.</para>
    ///
    /// <para>The template is built as an object and serialised by its own <c>ToJson()</c>, so the JSON it produces
    /// has the same shape, including the <c>__type</c> discriminators, as a template saved by the mapping tool.</para>
    /// </summary>
    public static class AutoTemplateBuilder
    {
        // Catalog field -> the template's column section. Fields missing here have no section in the template model.
        private static readonly Dictionary<string, Type> ColumnSections = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ProductCode"] = typeof(SectionInvoiceDetailsItemNumber),
            ["Description"] = typeof(SectionInvoiceDetailsDescription),
            ["Quantity"] = typeof(SectionInvoiceDetailsQuantity),
            ["Measurement"] = typeof(SectionInvoiceDetailsUnit),
            ["WeightOrVolume"] = typeof(SectionInvoiceDetailsWeight),
            ["UnitPrice"] = typeof(SectionInvoiceDetailsUnitPrice),
            ["UnitPriceExcludingGst"] = typeof(SectionInvoiceDetailsUnitPrice),
            ["UnitPriceIncludingGst"] = typeof(SectionInvoiceDetailsTaxInclusiveUnitPrice),
            ["Discount"] = typeof(SectionInvoiceDetailsDiscount),
            ["LineTotal"] = typeof(SectionInvoiceDetailsSubTotal),
            ["LineTotalExcludingGst"] = typeof(SectionInvoiceDetailsSubTotal),
            ["LineItemTax"] = typeof(SectionInvoiceDetailsTaxAmount),
            ["LineItemAdditionalFees"] = typeof(SectionInvoiceDetailsWetAmount),
            ["LineItemSpecialTax"] = typeof(SectionInvoiceDetailsWetAmount),
            ["Brand"] = typeof(SectionInvoiceDetailsBrand),
            ["Category"] = typeof(SectionInvoiceDetailsStockCategory),
        };

        // Invoice-level field -> the template section that holds it.
        private static readonly Dictionary<HeaderField, Type> HeaderSections = new()
        {
            [HeaderField.SupplierAbn] = typeof(SectionSupplierABN),
            [HeaderField.InvoiceNumber] = typeof(SectionInvoiceNumber),
            [HeaderField.InvoiceDate] = typeof(SectionInvoiceDate),
            [HeaderField.DueDate] = typeof(SectionPromisedDate),
            [HeaderField.SubTotal] = typeof(SectionTotalAmountExclGST),
            [HeaderField.TotalTax] = typeof(SectionTotalGST),
            [HeaderField.TotalAmount] = typeof(SectionTotalAmountInclGST),
        };

        /// <summary>
        /// A default template with the line-items section, its columns and the invoice-level fields mapped.
        /// With a null table and no header fields the result is the default template with nothing mapped (still
        /// stamped PDF-native).
        /// </summary>
        public static AutoTemplateResult Build(DetectedTable? table, IReadOnlyList<DetectedHeaderField>? headerFields = null, string docType = "INVOICE")
        {
            var template = InvoicePageTemplate.BuildDefaultTemplate(docType);
            template.Title = "Auto-detected";
            template.CoordinateSystem = RegionCoordinates.BottomLeft;
            FillNullStrings(template.RootSection);

            var mapped = new List<MappedSection>();
            var notRepresentable = new List<string>();

            foreach (var field in headerFields ?? Array.Empty<DetectedHeaderField>())
            {
                // Freight and a discount are applied with the totals (AutoExtraction.FillFreightAndDiscount), only when they prove it.
                if (!HeaderSections.TryGetValue(field.Field, out var type) || template.FindSectionByType(type) is not { } section) continue;
                section.Region = new SectionRegion(field.Region);
                section.Text = field.Value;
                // The region covers the value alone. With keywords set, the engine rejects a region whose text
                // doesn't contain one of them; with none, it reads the value as it stands.
                section.Keywords = string.Empty;
                mapped.Add(new MappedSection(section.GetType().Name, field.Field.ToString(), field.Label, field.Region, 1.0));
            }

            if (table == null || table.Rows.Count == 0) return new AutoTemplateResult(template, Ordered(mapped), notRepresentable);

            var details = template.FindSectionInvoiceDetails();
            details.Region = new SectionRegion(table.TableRegion);
            mapped.Add(new MappedSection(nameof(SectionInvoiceDetails), "InvoiceDetails", "line-items table", table.TableRegion, 1.0));

            var filled = new HashSet<Type>();
            // Strongest columns first, so when two fields share a section (UnitPrice and UnitPriceExcludingGst) the better one gets it.
            foreach (var column in table.Columns.Where(c => c.Field != null).OrderByDescending(c => c.Score).ThenBy(c => c.Index))
            {
                string field = column.Field!.Name;
                // A column with no values has nothing to extract; mapping it would only add an empty region.
                if (!column.HasValues) continue;
                if (!ColumnSections.TryGetValue(field, out var sectionType))
                {
                    notRepresentable.Add($"{field} (column \"{column.Header}\")");
                    continue;
                }
                if (!filled.Add(sectionType))
                {
                    notRepresentable.Add($"{field} (column \"{column.Header}\"): the template's {sectionType.Name} is already taken by a stronger column");
                    continue;
                }

                var section = details.FindChildByType(sectionType);
                if (section == null)
                {
                    // Not in the default template (the tax-inclusive unit price): add it.
                    section = (InvoiceSection)Activator.CreateInstance(sectionType)!;
                    section.Title = field;
                    section.Text = string.Empty;
                    details.AddChild(section);
                }

                var region = new RectangleF(column.X, table.TableRegion.Y, column.Right - column.X, table.TableRegion.Height);
                section.Region = new SectionRegion(region);
                section.Keywords = column.Header;
                section.Text = table.Rows.Select(r => r[column.Index]).FirstOrDefault(t => t.Length > 0) ?? string.Empty;
                mapped.Add(new MappedSection(sectionType.Name, field, column.Header, region, column.Score));
            }

            // The engine reads no rows without a description region. When the only column naming the item was taken
            // as its code, let the description read the same column.
            var descriptionSection = details.FindChildByType(typeof(SectionInvoiceDetailsDescription));
            var codeColumn = table.ColumnFor("ProductCode");
            if (descriptionSection != null && !filled.Contains(typeof(SectionInvoiceDetailsDescription)) && codeColumn is { HasValues: true })
            {
                var region = new RectangleF(codeColumn.X, table.TableRegion.Y, codeColumn.Right - codeColumn.X, table.TableRegion.Height);
                descriptionSection.Region = new SectionRegion(region);
                descriptionSection.Keywords = codeColumn.Header;
                descriptionSection.Text = table.Rows.Select(r => r[codeColumn.Index]).FirstOrDefault(t => t.Length > 0) ?? string.Empty;
                mapped.Add(new MappedSection(nameof(SectionInvoiceDetailsDescription), "Description", codeColumn.Header, region, 0.0));
            }

            return new AutoTemplateResult(template, Ordered(mapped), notRepresentable);
        }

        // Reading order: top to bottom, then left to right.
        private static List<MappedSection> Ordered(List<MappedSection> mapped) =>
            mapped.OrderByDescending(m => m.Region.Y + m.Region.Height).ThenBy(m => m.Region.X).ThenBy(m => m.SectionType, StringComparer.Ordinal).ToList();

        /// <summary>
        /// The default template leaves <c>Text</c> null on its sections, and the engine reads it without a null check
        /// (for example <c>sectionTaxAmount.Text.Trim()</c> in the details extractor). Templates saved by the mapping
        /// tool always carry strings there, so a generated template must too.
        /// </summary>
        private static void FillNullStrings(InvoiceSection section)
        {
            section.Text ??= string.Empty;
            section.Keywords ??= string.Empty;
            if (section.Children == null) return;
            foreach (var child in section.Children) FillNullStrings(child);
        }
    }
}
