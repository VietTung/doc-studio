using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Server.Controllers;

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

    /// <summary>Runs files through the API, takes its decision, and compares the figures with the right answers.</summary>
    public sealed class Evaluator
    {
        private const decimal Tolerance = 0.02m;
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
                var fields = Compare(item, new List<DocumentPipelineResult>());
                return new EvaluationResult(item, new[] { "ServerError" }, new[] { "all" }, fields.Select(f => (f.Field, false)).ToList());
            }
        }

        private async Task<EvaluationResult> RunFileAsync(EvaluationCase item)
        {
            var bundle = await PostAsync<DocumentBundle>("/api/v1/documents/extract",
                new ExtractDocumentRequest { File = Convert.ToBase64String(item.Pdf), FileName = item.Name + ".pdf", Country = item.Country, TaxRate = item.TaxRate });
            // The decision counts. A file is accepted when each of its documents is; a letter among them needs nobody.
            var failed = bundle.Results.Where(r => r.Decision is not (GateDecision.Accepted or GateDecision.Ignored))
                .SelectMany(r => r.Failures.Count > 0 ? r.Failures.Select(f => f.Check.ToString()) : new[] { r.Decision.ToString() }).Distinct().ToList();
            var fields = Compare(item, bundle.Results.Where(r => r.Document != null).ToList());
            return new EvaluationResult(item, failed, fields.Where(f => !f.Right).Select(f => f.Detail).Distinct().ToList(), fields.Select(f => (f.Field, f.Right)).ToList());
        }

        private static List<(string Field, bool Right, string Detail)> Compare(EvaluationCase item, List<DocumentPipelineResult> actual)
        {
            var fields = new List<(string, bool, string)>();
            // Detail: what was read and, in brackets, what is right.
            void Add(string field, bool right, object? got, object expected) =>
                fields.Add((field, right, FormattableString.Invariant($"{field} {got ?? "none"} ({expected})")));

            Add("documents", actual.Count == item.Documents.Count, actual.Count, item.Documents.Count);
            for (int i = 0; i < item.Documents.Count; i++)
            {
                var truth = item.Documents[i];
                var document = i < actual.Count ? actual[i].Document : null;
                var result = i < actual.Count ? actual[i].Reconciliation : null;
                var invoice = document as TransactionDocument;
                var statement = document as StatementDocument;
                string? number = invoice?.Number?.Value ?? statement?.AccountNumber;
                DateOnly? date = invoice?.IssueDate?.Value ?? statement?.StatementDate?.Value;
                decimal? total = result?.Totals.GrandTotal ?? statement?.ClosingBalance?.Value;

                Add("kind", document?.Kind.ToString() == truth.Kind, document?.Kind, truth.Kind);
                Add("number", number == truth.Number, number, truth.Number);
                Add("date", date == truth.Date, date?.ToString("yyyy-MM-dd"), truth.Date.ToString("yyyy-MM-dd"));
                // A statement has entries, and no tax of its own.
                if (truth.Kind == "Statement")
                {
                    Add("total", total is { } closing && Near(closing, truth.Total), Rounded(total), truth.Total);
                    Add("lines", statement != null && statement.Entries.Select(x => x.Amount.Value).SequenceEqual(truth.Lines.Select(l => l.Total)), statement?.Entries.Count, truth.Lines.Count);
                    continue;
                }
                Add("tax", result != null && Near(result.Totals.Tax, truth.Tax), Rounded(result?.Totals.Tax), truth.Tax);
                Add("total", total is { } value && Near(value, truth.Total), Rounded(total), truth.Total);
                Add("lines", result != null && SameLines(truth, result), result?.Lines.Count, truth.Lines.Count);
            }
            return fields;
        }

        // As a double, which prints without trailing zeros.
        private static double? Rounded(decimal? value) => value is { } v ? (double)Math.Round(v, 2) : null;

        private static bool SameLines(TrueDocument truth, ReconciliationResult result) =>
            result.Lines.Count == truth.Lines.Count && result.Lines.Zip(truth.Lines).All(pair =>
            {
                var (line, printed) = pair;
                decimal total = (truth.TaxInclusive ? line.TotalTaxInclusive : line.TotalTaxExclusive) * (1 - line.DiscountPercent / 100);
                return Near(line.Quantity, printed.Quantity) && Near(total, printed.Total);
            });

        private static bool Near(decimal a, decimal b) => Math.Abs(a - b) <= Tolerance;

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
                    ["byCountry"] = By(results, r => r.Case.Country ?? "not given"),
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
