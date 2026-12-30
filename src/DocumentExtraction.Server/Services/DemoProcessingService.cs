using DocumentExtraction.Server.Models;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Domain.Reference;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Server.Services
{
    /// <summary>
    /// Stateless tax-reconciliation and confidence-scoring service for the demo.
    /// Uses a synthetic in-memory supplier so arbitrary uploaded PDFs reconcile across all 6 core
    /// tax strategies without requiring SQL Server or company supplier records.
    /// </summary>
    public sealed class DemoProcessingService
    {
        private readonly ILogger<DemoProcessingService> _logger;

        public DemoProcessingService(ILogger<DemoProcessingService> logger)
        {
            _logger = logger;
        }

        public async Task<DemoProcessResponse> ProcessAsync(DemoProcessRequest request)
        {
            string countryCode = NormalizeCountryCode(request.Country);
            int taxRate = request.TaxRate ?? DefaultTaxForCountry(countryCode);
            var dataSource = new DemoProcessingDataSource(countryCode, taxRate);

            var processor = new InvoiceProcessor(
                dataSource,
                NoProcessingEffects.Instance,
                new ProcessingOptions
                {
                    Run = ProcessingRun.Playground,
                    UseDefaultProcessors = true,
                    RetryWithRawData = true,
                    MappingMode = "Assigner",
                    AcceptedConfidence = 1.0,
                },
                _logger);

            string fileName = string.IsNullOrWhiteSpace(request.FileName) ? "demo-invoice.json" : request.FileName;
            string mode = request.Scenarios is { Count: > 0 } ? "scenarios" : "auto";

            var response = new DemoProcessResponse
            {
                Mode = mode,
                AcceptedConfidence = 1.0,
            };

            var invoiceJsons = InvoiceProcessor.SplitInvoiceJsons(request.InvoiceJson);
            for (int index = 0; index < invoiceJsons.Count; index++)
            {
                var invoiceResult = new DemoInvoiceProcessResult { Index = index };
                if (mode == "scenarios")
                {
                    var scenarios = request.Scenarios!.Select((s, i) => new ProcessingScenario
                    {
                        Id = string.IsNullOrWhiteSpace(s.Id) ? $"S{i + 1}" : s.Id,
                        Label = s.Label,
                        CoreLogic = s.CoreLogic,
                        Parameters = string.IsNullOrWhiteSpace(s.Parameters) ? null : s.Parameters,
                    });

                    foreach (var scenario in await processor.ProcessScenariosAsync(fileName, invoiceJsons[index], scenarios))
                        invoiceResult.Runs.Add(ToRun(scenario.ScenarioId, scenario.Label, scenario.CoreLogic, scenario.Outcome, fileName));
                }
                else
                {
                    var outcome = await processor.ProcessAsync(new ProcessingRequest
                    {
                        FileName = fileName,
                        Json = invoiceJsons[index],
                        Processors = InvoiceProcessor.AutoProcessors(),
                        TryAll = true,
                    });
                    invoiceResult.Runs.Add(ToRun("auto", "Auto (6 core strategies)", null, outcome, fileName));
                }

                response.Invoices.Add(invoiceResult);
            }

            return response;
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

        private static string NormalizeCountryCode(string? country)
        {
            string code = (country ?? string.Empty).Trim().ToUpperInvariant();
            return code switch
            {
                "" or "AU" or "AUS" => ApplicationConstant.COUNTRY_CODES.AUSTRALIA,
                "NZ" or "NZL" => ApplicationConstant.COUNTRY_CODES.NEWZEALAND,
                "DE" or "DEU" => ApplicationConstant.COUNTRY_CODES.GERMANY,
                "VN" or "VNM" => ApplicationConstant.COUNTRY_CODES.VIETNAM,
                "NO" or "NB" => ApplicationConstant.COUNTRY_CODES.NORWAY,
                "JP" or "JPN" => ApplicationConstant.COUNTRY_CODES.JAPAN,
                _ => ApplicationConstant.COUNTRY_CODES.AUSTRALIA,
            };
        }

        private static int DefaultTaxForCountry(string countryCode) => countryCode switch
        {
            ApplicationConstant.COUNTRY_CODES.NEWZEALAND => ApplicationConstant.DEFAULT_TAX_RATE.NZL,
            ApplicationConstant.COUNTRY_CODES.GERMANY => (int)ApplicationConstant.DEFAULT_TAX_RATE.DEU,
            ApplicationConstant.COUNTRY_CODES.NORWAY => ApplicationConstant.DEFAULT_TAX_RATE.NORWAY_NORMAL_RATE,
            _ => ApplicationConstant.DEFAULT_TAX_RATE.AUS,
        };

        /// <summary>In-memory data source that never hits SQL and synthesizes a generic supplier profile.</summary>
        private sealed class DemoProcessingDataSource : IProcessingDataSource
        {
            private readonly string _country;
            private readonly int _taxRate;

            public DemoProcessingDataSource(string country, int taxRate)
            {
                _country = country;
                _taxRate = taxRate;
            }

            public Task<EmailAttachment?> GetAttachmentAsync(string attachmentId) => Task.FromResult<EmailAttachment?>(null);
            public Task<bool> IsProcessedThroughV1Async(IEnumerable<string> abns) => Task.FromResult(false);
            public Task<IEnumerable<SupplierFieldMapper>> GetFieldMappersAsync(IEnumerable<string> keys) =>
                Task.FromResult<IEnumerable<SupplierFieldMapper>>(Array.Empty<SupplierFieldMapper>());

            public Task<Supplier?> GetSupplierAsync(string abn) =>
                Task.FromResult<Supplier?>(new Supplier(
                    supplierId: 0,
                    supplierName: "Demo Session Supplier",
                    supplierABN: string.IsNullOrWhiteSpace(abn) ? "DEMO" : abn,
                    sendEmail: string.Empty,
                    bankAccount: string.Empty,
                    memo: string.Empty,
                    isActive: true,
                    createdTime: DateTime.UtcNow,
                    updateTime: DateTime.UtcNow,
                    isCheckBeforeSending: false,
                    keyWord: string.Empty,
                    taxPercentage: _taxRate,
                    country: _country,
                    address: string.Empty,
                    state: string.Empty,
                    contactName: string.Empty,
                    contactNumber: string.Empty,
                    contactEmail: string.Empty,
                    lastSearchTime: DateTime.UtcNow,
                    readAbnFromImage: false,
                    isProcessThroughV1: false));

            public Task<IEnumerable<CoreProcessor>?> GetCoreProcessorsAsync(string keyName) =>
                Task.FromResult<IEnumerable<CoreProcessor>?>(null);
        }
    }
}
