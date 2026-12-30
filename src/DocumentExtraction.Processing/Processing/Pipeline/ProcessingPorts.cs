using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Processing.Pipeline
{
    /// <summary>
    /// The data <see cref="InvoiceProcessor"/> reads. The processing function reads it over the API (HTTP); the API reads
    /// it from its own services. Reads only: nothing here changes state.
    /// </summary>
    public interface IProcessingDataSource
    {
        /// <summary>The attachment row, for its processing state; null when there is none.</summary>
        Task<EmailAttachment?> GetAttachmentAsync(string attachmentId);

        /// <summary>True when any of these ABNs is set up to be processed by the V1 system.</summary>
        Task<bool> IsProcessedThroughV1Async(IEnumerable<string> abns);

        /// <summary>The field mappers stored under these keys ("default", or supplier ABNs).</summary>
        Task<IEnumerable<SupplierFieldMapper>> GetFieldMappersAsync(IEnumerable<string> keys);

        /// <summary>The supplier with this ABN; null when there is none.</summary>
        Task<Supplier?> GetSupplierAsync(string abn);

        /// <summary>The core processors saved for this supplier key; null when there are none.</summary>
        Task<IEnumerable<CoreProcessor>?> GetCoreProcessorsAsync(string keyName);
    }

    /// <summary>
    /// What happens because of a processing decision. Production changes the attachment's state, saves and exports the
    /// invoice and hands work to V1; the playground does none of it (<see cref="NoProcessingEffects"/>); a batch test
    /// run records what would have happened. <see cref="InvoiceProcessor"/> calls these in the order production
    /// always has.
    /// </summary>
    public interface IProcessingEffects
    {
        Task SetStatusAsync(string fileName, ApplicationConstant.ProcessingStateType state);

        /// <summary>Hands the attachment to the V1 extraction pipeline.</summary>
        Task QueueToV1Async(string fileName);

        /// <summary>Saves a default core processor that worked, so the supplier uses it next time.</summary>
        Task SaveDiscoveredProcessorAsync(CoreProcessor processor);

        /// <summary>Saves the processed invoice and returns its id.</summary>
        Task<int> SaveInvoiceAsync(Invoice invoice, int? invoiceId);

        /// <summary>Queues the saved invoice for export.</summary>
        Task ExportAsync(int invoiceId);
    }

    /// <summary>Effects for the playground: none. The outcome is the result.</summary>
    public sealed class NoProcessingEffects : IProcessingEffects
    {
        public static readonly NoProcessingEffects Instance = new();

        public Task SetStatusAsync(string fileName, ApplicationConstant.ProcessingStateType state) => Task.CompletedTask;
        public Task QueueToV1Async(string fileName) => Task.CompletedTask;
        public Task SaveDiscoveredProcessorAsync(CoreProcessor processor) => Task.CompletedTask;
        public Task<int> SaveInvoiceAsync(Invoice invoice, int? invoiceId) => Task.FromResult(0);
        public Task ExportAsync(int invoiceId) => Task.CompletedTask;
    }
}
