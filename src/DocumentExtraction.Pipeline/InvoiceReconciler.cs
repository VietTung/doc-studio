using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Processing.Pipeline;
using Microsoft.Extensions.Logging;

namespace DocumentExtraction.Pipeline
{
    /// <summary>Reconciles extracted invoices against a made-up supplier held in memory: no database, any document.</summary>
    public sealed class InvoiceReconciler
    {
        public const double AcceptedConfidence = 1.0;
        private readonly ILogger<InvoiceReconciler> _logger;

        public InvoiceReconciler(ILogger<InvoiceReconciler> logger) => _logger = logger;

        /// <summary>Runs all six strategies over one invoice's extraction JSON and keeps the one that agrees best.</summary>
        public Task<ProcessingOutcome> ReconcileAsync(string invoiceJson, ProcessingRegion region, string fileName) =>
            Processor(region).ProcessAsync(new ProcessingRequest
            {
                FileName = fileName,
                Json = invoiceJson,
                Processors = InvoiceProcessor.AutoProcessors(),
                TryAll = true,
            });

        /// <summary>Runs the strategies the caller names, each with its own parameters.</summary>
        public Task<IReadOnlyList<ScenarioOutcome>> RunScenariosAsync(string invoiceJson, ProcessingRegion region, string fileName,
            IEnumerable<ProcessingScenario> scenarios) => Processor(region).ProcessScenariosAsync(fileName, invoiceJson, scenarios);

        private InvoiceProcessor Processor(ProcessingRegion region) => new(
            new InMemorySupplier(region.CountryCode, region.TaxRate),
            NoProcessingEffects.Instance,
            new ProcessingOptions
            {
                Run = ProcessingRun.Playground,
                UseDefaultProcessors = true,
                RetryWithRawData = true,
                MappingMode = "Assigner",
                AcceptedConfidence = AcceptedConfidence,
            },
            _logger);

        private sealed class InMemorySupplier : IProcessingDataSource
        {
            private readonly string _country;
            private readonly int _taxRate;

            public InMemorySupplier(string country, int taxRate)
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
