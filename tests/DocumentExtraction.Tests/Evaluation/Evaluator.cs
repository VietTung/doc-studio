using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Tests.Golden;

namespace DocumentExtraction.Tests.Evaluation
{
    /// <summary>One case after a run.</summary>
    /// <param name="FailedChecks">The acceptance checks that did not pass; empty means accepted.</param>
    /// <param name="WrongFields">Where the result differs from the right answer.</param>
    /// <param name="Fields">Each compared field, over all documents of the file, and whether it is right.</param>
    public sealed record EvaluationResult(EvaluationCase Case, IReadOnlyList<string> FailedChecks, IReadOnlyList<string> WrongFields, IReadOnlyList<(string Field, bool Right)> Fields)
    {
        public bool Accepted => FailedChecks.Count == 0;
        /// <summary>The one mistake that costs money: nobody would look at this file.</summary>
        public bool FalseAccept => Accepted && (!Case.ShouldAccept || WrongFields.Count > 0);
        public bool StraightThrough => Accepted && !FalseAccept;
    }

    /// <summary>Runs files through the API as the UI does, decides like the planned acceptance gate, and compares with the right answers.</summary>
    public sealed class Evaluator
    {
        private const double MaxRounding = 1.00, MinConfidence = 0.80, Tolerance = 0.02;
        private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
        private readonly HttpClient _client;

        public Evaluator(HttpClient client) => _client = client;

        public async Task<EvaluationResult> RunAsync(EvaluationCase item)
        {
            try
            {
                return await RunFileAsync(item);
            }
            catch (HttpRequestException error) when (error.StatusCode == System.Net.HttpStatusCode.InternalServerError)
            {
                // A crash is a result too: it must not hide the rest of the report.
                TestContext.Progress.WriteLine($"{item.Name}: {error.Message}");
                var fields = Compare(item, new List<InvoiceDTO?>());
                return new EvaluationResult(item, new[] { "ServerError" }, new[] { "all" }, fields.Select(f => (f.Field, false)).ToList());
            }
        }

        private async Task<EvaluationResult> RunFileAsync(EvaluationCase item)
        {
            var extracted = await PostAsync<DemoAutoExtractResponse>("/api/demo/auto-extract",
                new DemoAutoExtractRequest { File = Convert.ToBase64String(item.Pdf), FileName = item.Name + ".pdf", Country = item.Country, TaxRate = item.TaxRate });
            var runs = new List<DemoRunResult>();
            if (extracted.ExtractionJson != null)
            {
                var processed = await PostAsync<DemoProcessResponse>("/api/demo/process",
                    new DemoProcessRequest { InvoiceJson = extracted.ExtractionJson, Country = item.Country, TaxRate = item.TaxRate });
                runs = processed.Invoices.Select(i => i.Runs.Single()).ToList();
            }
            var failed = Gate(extracted, runs, PrintedKind(item.Pdf));
            var fields = Compare(item, runs.Select(r => r.Invoice).ToList());
            return new EvaluationResult(item, failed, fields.Where(f => !f.Right).Select(f => f.Detail).Distinct().ToList(), fields.Select(f => (f.Field, f.Right)).ToList());
        }

        /// <summary>
        /// The five criteria of the plan's section 7.2. Phase 1 moves them into DocumentExtraction.Pipeline; this copy goes then.
        /// </summary>
        private static List<string> Gate(DemoAutoExtractResponse extracted, List<DemoRunResult> runs, PdfDocumentType printedKind)
        {
            if (runs.Count == 0) return new List<string> { "NothingExtracted" };
            var failed = new List<string>();
            void Check(string name, bool passed) { if (!passed) failed.Add(name); }

            var invoices = runs.Select(r => r.Invoice).ToList();
            Check("Reconciled", runs.All(r => r.SelectedCoreLogic != null && r.Invoice != null && Math.Abs(r.Invoice.RoundingAmount) < MaxRounding));
            Check("Confidence", invoices.All(i => i != null && i.Confidence >= MinConfidence));
            Check("PageTotal", extracted.Page.Total is not { } printed || invoices.Any(i => i != null && Near(i.TotalAmount, printed)));
            Check("LineCount", invoices.Sum(i => i?.LineItems.Count() ?? 0) >= extracted.DetectorLineCount);
            Check("KnownKind", printedKind != PdfDocumentType.UNKNOWN);
            // A statement needs its own balance check, which does not exist yet.
            Check("StatementBalance", invoices.All(i => i?.DocType != DocumentType.Type.Statement));
            return failed;
        }

        // The API does not return the printed kind: without a title the file is processed as an invoice.
        private static PdfDocumentType PrintedKind(byte[] pdf)
        {
            var reader = PdfReaders.Open(pdf, AutoExtraction.ReaderOptions);
            try { return AutoExtraction.Detect(reader, 0, "INVOICE").Kind; }
            finally { (reader as IDisposable)?.Dispose(); }
        }

        private static List<(string Field, bool Right, string Detail)> Compare(EvaluationCase item, List<InvoiceDTO?> actual)
        {
            var fields = new List<(string, bool, string)>();
            // Detail: what was read and, in brackets, what is right.
            void Add(string field, bool right, object? got, object expected) =>
                fields.Add((field, right, FormattableString.Invariant($"{field} {got ?? "none"} ({expected})")));

            Add("documents", actual.Count == item.Documents.Count, actual.Count, item.Documents.Count);
            for (int i = 0; i < item.Documents.Count; i++)
            {
                var truth = item.Documents[i];
                var result = i < actual.Count ? actual[i] : null;
                Add("kind", result?.DocType.ToString() == truth.Kind, result?.DocType, truth.Kind);
                Add("number", result?.InvoiceNumber == truth.Number, result?.InvoiceNumber, truth.Number);
                Add("date", result?.InvoiceDate == truth.Date, result?.InvoiceDate.ToString("yyyy-MM-dd"), truth.Date.ToString("yyyy-MM-dd"));
                Add("tax", result != null && Near(result.TotalTax, (double)truth.Tax), Rounded(result?.TotalTax), truth.Tax);
                Add("total", result != null && Near(result.TotalAmount, (double)truth.Total), Rounded(result?.TotalAmount), truth.Total);
                Add("lines", result != null && SameLines(truth, result), result?.LineItems.Count(), truth.Lines.Count);
            }
            return fields;
        }

        private static double? Rounded(double? value) => value is { } v ? Math.Round(v, 2) : null;

        private static bool SameLines(TrueDocument truth, InvoiceDTO result)
        {
            var lines = result.LineItems.ToList();
            return lines.Count == truth.Lines.Count && lines.Zip(truth.Lines).All(pair =>
            {
                var (line, printed) = pair;
                double total = (truth.TaxInclusive ? line.LineTotalTaxInclusive : line.LineTotalTaxExclusive) * (1 - line.Discount / 100);
                return Near(line.Quantity, (double)printed.Quantity) && Near(total, (double)printed.Total);
            });
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;

        private async Task<T> PostAsync<T>(string url, object body)
        {
            // The API allows a number of calls per minute, which a large corpus passes.
            for (int attempt = 0; ; attempt++)
            {
                var response = await _client.PostAsJsonAsync(url, body);
                if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 7)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10));
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                {
                    string detail = await response.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"{url} returned {(int)response.StatusCode}: {detail[..Math.Min(detail.Length, 600)]}", null, response.StatusCode);
                }
                return (await response.Content.ReadFromJsonAsync<T>(JsonOpts))!;
            }
        }

        /// <summary>
        /// The figures of the plan's section 10. AI rescue rate and cost per document join them in Phase 4, with the AI.
        /// </summary>
        public static JsonObject Report(IReadOnlyList<EvaluationResult> results)
        {
            static JsonNode Share(int part, int whole) => $"{part}/{whole}";
            static JsonNode Right(IEnumerable<EvaluationResult> group)
            {
                var fields = group.SelectMany(r => r.Fields).ToList();
                return Share(fields.Count(f => f.Right), fields.Count);
            }
            static JsonObject By(IEnumerable<EvaluationResult> results, Func<EvaluationResult, string> key) =>
                new(results.GroupBy(key).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)Right(g))));
            static JsonArray List(IEnumerable<string> names) => new(names.Select(n => (JsonNode)n).ToArray());

            return new JsonObject
            {
                ["falseAccepts"] = Share(results.Count(r => r.FalseAccept), results.Count(r => r.Accepted)),
                ["straightThrough"] = Share(results.Count(r => r.StraightThrough), results.Count(r => r.Case.ShouldAccept)),
                ["fieldsRight"] = new JsonObject
                {
                    ["all"] = Right(results),
                    ["byField"] = new JsonObject(results.SelectMany(r => r.Fields).GroupBy(f => f.Field).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => KeyValuePair.Create(g.Key, (JsonNode?)Share(g.Count(f => f.Right), g.Count())))),
                    ["byCountry"] = By(results, r => r.Case.Country),
                    ["byLayout"] = By(results, r => r.Case.Layout),
                },
                ["cases"] = new JsonObject(results.Select(r => KeyValuePair.Create(r.Case.Name, (JsonNode?)new JsonObject
                {
                    ["outcome"] = r.FalseAccept ? "FALSE ACCEPT" : r.Accepted ? "accepted" : r.Case.ShouldAccept ? "review" : "review (right)",
                    ["failedChecks"] = List(r.FailedChecks),
                    ["wrongFields"] = List(r.WrongFields),
                }))),
            };
        }
    }
}
