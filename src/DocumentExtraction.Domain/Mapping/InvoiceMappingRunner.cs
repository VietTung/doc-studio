using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// The single entry point the pipeline uses to map extraction JSON to a domain <see cref="Invoice"/>, gated by
    /// <see cref="MappingOptions"/> (Phase 4 of the mapper wiring). Keeps the greedy <see cref="InvoiceMapper"/> and
    /// the assignment-based <see cref="AssignmentInvoiceMapper"/> independent while giving the caller one flag-driven
    /// seam:
    ///  - <see cref="MappingMode.Legacy"/> → the greedy mapper, unchanged;
    ///  - <see cref="MappingMode.Assigner"/> → the assignment mapper;
    ///  - <see cref="MappingMode.Shadow"/> → both, returning the legacy result (no behaviour change) while writing a
    ///    field-level divergence report into the supplied operation <paramref name="log"/> so it persists in the
    ///    invoice's Memo alongside the rest of the processing log.
    /// </summary>
    public static class InvoiceMappingRunner
    {
        /// <param name="log">
        /// Optional operation log. In <see cref="MappingMode.Shadow"/> the legacy-vs-assigner divergences are written
        /// here (under a scope); ignored in the other modes. Pass the pipeline's per-invoice log so the comparison
        /// lands in the persisted Memo.
        /// </param>
        public static Invoice Map(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, MappingOptions options, LogHelper? log = null)
        {
            switch (options.Mode)
            {
                case MappingMode.Assigner:
                    return AssignmentInvoiceMapper.From(jsonString, supplierFieldMappers, options.EnableFuzzy, culture: options.Culture);

                case MappingMode.Shadow:
                    var mappers = supplierFieldMappers as IReadOnlyList<SupplierFieldMapper> ?? supplierFieldMappers.ToList();
                    Invoice legacy = InvoiceMapper.From(jsonString, mappers, options.Culture);
                    Invoice assigner = AssignmentInvoiceMapper.From(jsonString, mappers, options.EnableFuzzy, culture: options.Culture);
                    if (log != null)
                    {
                        using (log.BeginScope("Mapping shadow comparison (legacy vs assigner)"))
                        {
                            MappingDivergence.Write(log, legacy, assigner);
                        }
                    }
                    return legacy; // shadow returns the legacy result - zero behaviour change

                default:
                    return InvoiceMapper.From(jsonString, supplierFieldMappers, options.Culture);
            }
        }
    }
}
