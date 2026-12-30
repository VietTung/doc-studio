using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.DataTransfer
{
    /// <summary>
    /// The extraction blob's <c>internal_extraction</c> property: what this project's own extraction (a saved template
    /// or auto-extract, from <c>DocumentExtraction.Pdf</c>) read.
    /// <code>
    /// { "internal_extraction": { "source": "template" | "auto_extract", "warnings": [...], "selection": {...},
    ///                            "invoices": [ ExtractedInvoice, ... ] } }
    /// </code>
    /// The blob has other writers, whose keys this never uses: the AI writes <c>raw_invoice</c> / <c>structured_invoice</c>,
    /// and the V1 service adds <c>V1ExtractionResponse</c> when an attachment came back from V1. Processing takes, in
    /// order: V1's response, then the AI's result, then this (see <c>InvoiceProcessor</c>).
    /// <para>Until 2026-10-17 the internal result was written in the V1 shape, nested under its own
    /// <c>V1ExtractionResponse</c>, which lost the line-item tax flags and special tax and collided with V1's key.</para>
    /// </summary>
    public static class TemplateExtractionEnvelope
    {
        public const string PropertyKey = "internal_extraction";

        public const string SourceTemplate = "template";
        public const string SourceAutoExtract = "auto_extract";

        public static readonly JsonSerializerOptions Options = new()
        {
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>What an <c>internal_extraction</c> property holds.</summary>
        public sealed record Content(string Source, IReadOnlyList<string> Warnings, IReadOnlyList<ExtractedInvoice> Invoices);

        /// <param name="selection">What chose the template (ABN, mutant, score, ...), for the record; may be null.</param>
        public static string Build(IReadOnlyList<ExtractedInvoice> invoices, string source, IReadOnlyList<string> warnings, object? selection = null) =>
            Node(invoices, source, warnings, selection is JsonNode n ? n : selection == null ? null : JsonSerializer.SerializeToNode(selection, Options))
                .ToJsonString(Options);

        private static JsonObject Node(IEnumerable<ExtractedInvoice> invoices, string source, IEnumerable<string> warnings, JsonNode? selection)
        {
            var warningList = new JsonArray();
            foreach (var w in warnings) warningList.Add(w);
            var list = new JsonArray();
            foreach (var invoice in invoices) list.Add(JsonSerializer.SerializeToNode(invoice, Options));
            return new JsonObject
            {
                [PropertyKey] = new JsonObject
                {
                    ["source"] = source,
                    ["warnings"] = warningList,
                    ["selection"] = selection?.DeepClone(),
                    ["invoices"] = list,
                },
            };
        }

        /// <summary>The blob's <c>internal_extraction</c> (top level only), when it has one.</summary>
        public static bool TryRead(JsonElement root, out Content content)
        {
            content = new Content(string.Empty, Array.Empty<string>(), Array.Empty<ExtractedInvoice>());
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(PropertyKey, out var e) || e.ValueKind != JsonValueKind.Object) return false;
            string source = e.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()! : string.Empty;
            var warnings = e.TryGetProperty("warnings", out var w) && w.ValueKind == JsonValueKind.Array
                ? w.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                : new List<string>();
            var invoices = e.TryGetProperty("invoices", out var i) && i.ValueKind == JsonValueKind.Array
                ? i.Deserialize<List<ExtractedInvoice>>(Options) ?? new List<ExtractedInvoice>()
                : new List<ExtractedInvoice>();
            content = new Content(source, warnings, invoices);
            return true;
        }

        /// <summary>The source and warnings of a blob's internal extraction; (null, none) without one.</summary>
        public static (string? Source, IReadOnlyList<string> Warnings) Read(JsonElement root) =>
            TryRead(root, out var c) ? (c.Source, c.Warnings) : (null, Array.Empty<string>());

        /// <summary>
        /// One blob per invoice: a blob whose internal extraction holds several invoices becomes one blob each, every
        /// other property kept. Null when there is nothing to split.
        /// </summary>
        public static IList<string>? Split(string json)
        {
            JsonNode? root;
            try { root = JsonNode.Parse(json); }
            catch (JsonException) { return null; }
            if (root is not JsonObject obj || obj[PropertyKey]?["invoices"] is not JsonArray invoices || invoices.Count < 2) return null;
            var result = new List<string>();
            foreach (var invoice in invoices)
            {
                var copy = (JsonObject)obj.DeepClone();
                copy[PropertyKey]!["invoices"] = new JsonArray(invoice!.DeepClone());
                result.Add(copy.ToJsonString(Options));
            }
            return result;
        }
    }
}
