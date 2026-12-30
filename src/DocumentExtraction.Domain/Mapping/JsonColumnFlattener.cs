using System.Text.Json;
using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// The structural result of flattening an extraction JSON document into the column space the column→field
    /// assignment consumes (see docs/mapping-layer-separation.md).
    /// </summary>
    public sealed class FlattenedJson
    {
        /// <summary>
        /// Scalar leaf columns (normalised header → raw value string) — the direct input to
        /// <see cref="ColumnAssigner.Assign"/>. Recursed through detail sub-objects so nested totals land here too.
        /// A null value marks a JSON null (present but empty); validation rejects it, so it never scores.
        /// </summary>
        public IReadOnlyDictionary<string, string?> Columns { get; }

        /// <summary>
        /// Array-valued properties (normalised header → the array element, cloned so it outlives the parsed document).
        /// These are the accumulating / multi-valued shapes (ABN lists, per-fee and per-tax object arrays) that the
        /// one-to-one assigner cannot model; the apply step resolves them in a pre-pass. Structural only — no
        /// abn-vs-fee-vs-tax classification happens here; that decision belongs to the field-aware apply step.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, JsonElement>> ArrayColumns { get; }

        internal FlattenedJson(Dictionary<string, string?> columns, List<KeyValuePair<string, JsonElement>> arrayColumns)
        {
            Columns = columns;
            ArrayColumns = arrayColumns;
        }
    }

    /// <summary>
    /// Turns an extraction JSON document into a flat column dictionary for <see cref="ColumnAssigner"/>, replacing the
    /// property-first walk in <see cref="InvoiceMapper.MapInvoice"/> with a pure structural flatten. It mirrors that
    /// walk's traversal shape exactly:
    ///  - scalar leaves (string / number / bool / null) become columns, keyed by the normalised header;
    ///  - object-valued properties are descended into only when their header is a configured detail-container keyword
    ///    (invoice / supplier / payment details), so nested summary fields join the flat space; every other object is
    ///    ignored, as the greedy walk ignored them;
    ///  - array-valued properties are set aside in <see cref="FlattenedJson.ArrayColumns"/> for the apply-step pre-pass.
    ///
    /// Line-item objects are flat (no detail nesting, no arrays), so <see cref="Flatten"/> with an empty
    /// <c>detailKeywords</c> set produces a line item's column dictionary directly.
    /// </summary>
    public static class JsonColumnFlattener
    {
        /// <summary>The default detail-container keywords: the invoice / supplier / payment "details" object headers.</summary>
        public static readonly IReadOnlyCollection<string> DefaultDetailKeywords = BuildDefaultDetailKeywords();

        /// <summary>An empty detail set — for flattening flat objects (line items) where no recursion is wanted.</summary>
        public static readonly IReadOnlyCollection<string> NoDetailKeywords = Array.Empty<string>();

        /// <summary>
        /// Flattens <paramref name="jsonString"/>. <paramref name="detailKeywords"/> selects which object-valued
        /// properties are descended into (default: the summary detail containers); pass <see cref="NoDetailKeywords"/>
        /// for flat objects such as line items.
        /// </summary>
        public static FlattenedJson Flatten(string jsonString, IReadOnlyCollection<string>? detailKeywords = null)
        {
            var columns = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            var arrayColumns = new List<KeyValuePair<string, JsonElement>>();
            var details = detailKeywords ?? DefaultDetailKeywords;

            using JsonDocument document = JsonDocument.Parse(jsonString);
            Walk(document.RootElement, columns, arrayColumns, details);
            return new FlattenedJson(columns, arrayColumns);
        }

        private static void Walk(
            JsonElement element,
            Dictionary<string, string?> columns,
            List<KeyValuePair<string, JsonElement>> arrayColumns,
            IReadOnlyCollection<string> detailKeywords)
        {
            if (element.ValueKind != JsonValueKind.Object) return;

            foreach (JsonProperty property in element.EnumerateObject())
            {
                string name = JsonElementHelper.NewLineAndSpaceToUnderscore(property.Name);
                JsonElement value = property.Value;
                switch (value.ValueKind)
                {
                    case JsonValueKind.Array:
                        // Cloned so it stays valid once the JsonDocument is disposed and the pre-pass reads it.
                        arrayColumns.Add(new KeyValuePair<string, JsonElement>(name, value.Clone()));
                        break;
                    case JsonValueKind.Object:
                        if (detailKeywords.Contains(name))
                        {
                            Walk(value, columns, arrayColumns, detailKeywords);
                        }
                        break;
                    case JsonValueKind.Null:
                        columns[name] = null;
                        break;
                    default: // String / Number / True / False — ToString() yields the string value or raw JSON text.
                        columns[name] = value.ToString();
                        break;
                }
            }
        }

        private static HashSet<string> BuildDefaultDetailKeywords()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var keyword in FieldSpecCatalog.Summary.InvoiceDetails.Keywords) set.Add(keyword);
            foreach (var keyword in FieldSpecCatalog.Summary.SupplierDetails.Keywords) set.Add(keyword);
            foreach (var keyword in FieldSpecCatalog.Summary.PaymentDetails.Keywords) set.Add(keyword);
            return set;
        }
    }
}
