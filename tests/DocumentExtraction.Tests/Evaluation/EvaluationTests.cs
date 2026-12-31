using System.Text.Json;
using DocumentExtraction.Tests.Golden;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocumentExtraction.Tests.Evaluation
{
    /// <summary>
    /// How well whole files are handled, against known right answers. The golden tests say whether a figure changed; this
    /// says how many files come out right, and above all whether a wrong one would be accepted.
    /// </summary>
    [TestFixture]
    public sealed class EvaluationTests
    {
        private WebApplicationFactory<Program> _factory = null!;
        private Evaluator _evaluator = null!;
        private List<EvaluationResult> _results = null!;

        [OneTimeSetUp]
        public async Task Setup()
        {
            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("RateLimit:PermitsPerMinute", "100000"));
            _evaluator = new Evaluator(_factory.CreateClient());
            _results = await RunAsync(SyntheticCorpus.All());
        }

        [OneTimeTearDown]
        public void TearDown() => _factory.Dispose();

        /// <summary>
        /// The safety rule: no file is accepted with a wrong figure, except those a listed finding explains. One that is
        /// fixed has to come off the list.
        /// </summary>
        [Test]
        public void NoUnexplainedFalseAccepts() => Assert.That(
            _results.Where(r => r.FalseAccept).Select(r => r.Case.Name),
            Is.EquivalentTo(SyntheticCorpus.All().Where(c => c.KnownFalseAccept != null).Select(c => c.Name)));

        /// <summary>The whole report against the committed one: an improvement or a loss shows as a difference to review.</summary>
        [Test]
        public void ReportMatchesTheBaseline() => GoldenSnapshot.Verify("evaluation/synthetic", Evaluator.Report(_results));

        /// <summary>
        /// The same report for real documents. They stay outside the repository: set EVALUATION_CORPUS to a folder that
        /// holds each PDF with its right answer in a .json file of the same name (the properties of EvaluationCase except
        /// Name and Pdf), then run: dotnet test --filter "Name=PrivateCorpus" --logger "console;verbosity=detailed".
        /// Nothing is written to disk.
        /// </summary>
        [Test, Explicit("Needs a private folder of real documents.")]
        public async Task PrivateCorpus()
        {
            string? folder = Environment.GetEnvironmentVariable("EVALUATION_CORPUS");
            if (string.IsNullOrWhiteSpace(folder)) Assert.Ignore("EVALUATION_CORPUS is not set.");
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var cases = Directory.GetFiles(folder!, "*.pdf").OrderBy(f => f, StringComparer.Ordinal).Select(pdf =>
            {
                var answer = JsonSerializer.Deserialize<EvaluationCase>(File.ReadAllText(Path.ChangeExtension(pdf, ".json")), options)!;
                return answer with { Name = Path.GetFileNameWithoutExtension(pdf), Pdf = File.ReadAllBytes(pdf) };
            }).ToList();
            Assert.That(cases, Is.Not.Empty, "No PDF in the folder.");

            var report = Evaluator.Report(await RunAsync(cases));
            TestContext.Progress.WriteLine(report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        private async Task<List<EvaluationResult>> RunAsync(IEnumerable<EvaluationCase> cases)
        {
            var results = new List<EvaluationResult>();
            foreach (var item in cases) results.Add(await _evaluator.RunAsync(item));
            return results;
        }
    }
}
