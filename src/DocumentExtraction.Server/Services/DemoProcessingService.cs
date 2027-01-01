using System.Text.Json;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Reference;

namespace DocumentExtraction.Server.Services
{
    /// <summary>The studio's view of <see cref="InvoiceReconciler"/>: every strategy's attempt, or the scenarios the user set up.</summary>
    public sealed class DemoProcessingService
    {
        private readonly InvoiceReconciler _reconciler;

        public DemoProcessingService(InvoiceReconciler reconciler)
        {
            _reconciler = reconciler;
        }

        public async Task<DemoProcessResponse> ProcessAsync(DemoProcessRequest request)
        {
            var requested = ProcessingRegion.Resolve(request.Country, request.TaxRate);
            string fileName = string.IsNullOrWhiteSpace(request.FileName) ? "demo-invoice.json" : request.FileName;
            string mode = request.Scenarios is { Count: > 0 } ? "scenarios" : "auto";

            var response = new DemoProcessResponse
            {
                Mode = mode,
                AcceptedConfidence = InvoiceReconciler.AcceptedConfidence,
            };

            var invoiceJsons = InvoiceProcessor.SplitInvoiceJsons(request.InvoiceJson);
            for (int index = 0; index < invoiceJsons.Count; index++)
            {
                var invoiceResult = new DemoInvoiceProcessResult { Index = index };
                var region = requested.On(DateOf(invoiceJsons[index]));
                if (mode == "scenarios")
                {
                    var scenarios = request.Scenarios!.Select((s, i) => new ProcessingScenario
                    {
                        Id = string.IsNullOrWhiteSpace(s.Id) ? $"S{i + 1}" : s.Id,
                        Label = s.Label,
                        CoreLogic = s.CoreLogic,
                        Parameters = string.IsNullOrWhiteSpace(s.Parameters) ? null : s.Parameters,
                    });

                    foreach (var scenario in await _reconciler.RunScenariosAsync(invoiceJsons[index], region, fileName, scenarios))
                        invoiceResult.Runs.Add(ToRun(scenario.ScenarioId, scenario.Label, scenario.CoreLogic, scenario.Outcome, fileName));
                }
                else
                {
                    var outcome = await _reconciler.ReconcileAsync(invoiceJsons[index], region, fileName);
                    invoiceResult.Runs.Add(ToRun("auto", $"Auto ({region.Pack.StrategyIds.Count} core strategies)", null, outcome, fileName));
                }

                response.Invoices.Add(invoiceResult);
            }

            return response;
        }

        // The invoice's own date, which the rate depends on.
        private static DateOnly? DateOf(string invoiceJson)
        {
            try
            {
                using var json = JsonDocument.Parse(invoiceJson);
                return TemplateExtractionEnvelope.TryRead(json.RootElement, out var content) && content.Invoices.Count > 0 && content.Invoices[0].InvoiceDate is var date && date != default ? date : null;
            }
            // Edited by hand in the studio: processing reports what is wrong with it.
            catch (JsonException) { return null; }
        }

        public IReadOnlyList<string> GetCoreLogicClasses()
        {
            var preferred = InvoiceProcessor.AutoCoreLogics.ToList();
            var rest = LogicClassResolver.AvailableCoreClasses
                .Where(c => !preferred.Contains(c, StringComparer.Ordinal))
                .OrderBy(c => c, StringComparer.Ordinal);
            return preferred.Where(LogicClassResolver.IsKnown).Concat(rest).ToList();
        }

        public IReadOnlyList<DemoParameterDescriptor>? GetCoreLogicParameters(string className)
        {
            var accepted = LogicClassResolver.GetAcceptedParameters(className);
            if (accepted == null) return null;

            return AdditionalParameterCatalog.Describe(accepted.Keys)
                .Select(ToDto)
                .ToList();
        }

        private static DemoParameterDescriptor ToDto(AdditionalParameterDescriptor d) => new()
        {
            ParameterName = d.ParameterName,
            DataType = d.ResolvedDataType,
            DefaultValue = AdditionalParameterCatalog.ComposeDefaultValue(d),
            Description = d.Description,
            Nested = d.Nested.Select(ToDto).ToList(),
        };

        private static DemoRunResult ToRun(string id, string? label, string? coreLogic, ProcessingOutcome outcome, string fileName) => new()
        {
            ScenarioId = id,
            Label = label,
            CoreLogic = coreLogic,
            Stop = outcome.Stop.ToString(),
            Invoice = outcome.Invoice == null ? null : new InvoiceDTO(outcome.Invoice, fileName: fileName),
            SelectedCoreLogic = outcome.Attempts.FirstOrDefault(a => a.Selected)?.ClassName,
            Log = outcome.Log,
            HeldForReview = outcome.HeldForReview,
            Attempts = outcome.Attempts.Select(a => new DemoAttemptResult
            {
                Source = a.Source,
                CoreLogic = a.ClassName,
                IsDefaultProcessor = a.IsDefaultProcessor,
                Succeeded = a.Succeeded,
                Selected = a.Selected,
                RoundingAmount = a.RoundingAmount,
                LineItemCount = a.LineItemCount,
                Confidence = a.Confidence,
                ConfidenceBreakdown = a.Invoice == null ? null : InvoiceConfidence.Explain(a.Invoice),
                ProcessStatus = a.ProcessStatus.ToString(),
                Log = a.Log,
            }).ToList(),
        };
    }
}
