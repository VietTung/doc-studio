using System.Globalization;
using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Processing.Pipeline
{
    /// <summary>Who is processing, which decides what the run may do.</summary>
    public enum ProcessingRun
    {
        /// <summary>The processing queue: an invoice from the mailbox.</summary>
        Production,

        /// <summary>
        /// A batch test from the playground (plan W5, on the test queues): the production flow, with statuses and the
        /// invoice saved; its effects decline export and the other production side effects (the processing function's
        /// <c>TestRunEffects</c>).
        /// </summary>
        TestRun,

        /// <summary>
        /// The single-PDF test. Carries on without an ABN and never saves, exports or queues
        /// anything, so it can be run on any invoice at any time.
        /// </summary>
        Playground,
    }

    /// <summary>Settings for an <see cref="InvoiceProcessor"/>.</summary>
    public sealed class ProcessingOptions
    {
        public ProcessingRun Run { get; init; } = ProcessingRun.Production;

        /// <summary>
        /// Production and test runs only: save the invoice at the end, and export it or mark it for a person to check.
        /// Until 2026-10-16 this was <c>#if !DEBUG</c>: on in Release builds, off in Debug builds.
        /// </summary>
        public bool RouteAndPersist { get; init; }

        /// <summary>Use <see cref="InvoiceProcessor.DefaultProcessors"/> when a supplier has none saved (EnableAllCoreProcessors).</summary>
        public bool UseDefaultProcessors { get; init; }

        /// <summary>Retry with the raw extraction when the structured one rounds badly or fails (IsUsingRawData).</summary>
        public bool RetryWithRawData { get; init; } = true;

        /// <summary>The mapping mode: Legacy, Shadow or Assigner (InvoiceMappingMode).</summary>
        public string? MappingMode { get; init; }

        /// <summary>The document's region: how dates in extraction JSON from another tool are read. Null: the invariant culture, month first.</summary>
        public CultureInfo? Culture { get; init; }

        /// <summary>
        /// The confidence an auto-processed invoice (a default core processor, none saved for the supplier) needs to be
        /// exported to CTB without a person checking it (AcceptedConfidence, 0 to 1). Below it the balanced invoice is
        /// saved and marked RequiredIntervention. 1.0, the default, exports only a fully confident one. Invoices
        /// processed by the supplier's saved processors are exported as before.
        /// </summary>
        public double AcceptedConfidence { get; init; } = 1.0;

        internal bool InPipeline => Run != ProcessingRun.Playground;
    }

    /// <summary>One invoice JSON to process, and which core processors to run on it.</summary>
    public sealed class ProcessingRequest
    {
        /// <summary>The extraction file name; its name without extension is the attachment id.</summary>
        public string FileName { get; init; } = string.Empty;

        /// <summary>One invoice's extraction JSON (split a multi-invoice file first: <see cref="InvoiceProcessor.SplitInvoiceJsons"/>).</summary>
        public string Json { get; init; } = string.Empty;

        /// <summary>Reprocessing: the saved invoice to update.</summary>
        public int? InvoiceId { get; init; }

        /// <summary>
        /// The Invoice rows the attachment already has, shared by every invoice of the run: the save updates one of them
        /// rather than inserting (<see cref="ExistingInvoiceRows"/>). Null: no lookup, the save uses <see cref="InvoiceId"/>.
        /// </summary>
        public ExistingInvoiceRows? ExistingRows { get; init; }

        /// <summary>
        /// The core processors to run, in order, in place of the supplier's saved ones. Null: the supplier's saved
        /// processors (production). Processors given here are never saved for the supplier.
        /// </summary>
        public IReadOnlyList<CoreProcessor>? Processors { get; init; }

        /// <summary>Parameters (a JSON object) for requested processors that have none of their own.</summary>
        public string? Parameters { get; init; }

        /// <summary>
        /// Run every processor and report each one. The one chosen doesn't change: still the first that rounds under 1,
        /// otherwise the one that rounds best.
        /// </summary>
        public bool TryAll { get; init; }
    }

    /// <summary>Why a run ended before an invoice was processed.</summary>
    public enum ProcessingStop
    {
        None,
        /// <summary>No ABN in the extraction (production and test runs).</summary>
        NoAbn,
        /// <summary>The extraction JSON couldn't be mapped to an invoice.</summary>
        NotMapped,
    }

    /// <summary>One core processor's run over one copy of the invoice.</summary>
    public sealed class CoreProcessorAttempt
    {
        /// <summary>"structured" or "raw": which extraction the invoice was mapped from.</summary>
        public string Source { get; init; } = string.Empty;
        public string ClassName { get; init; } = string.Empty;
        public int ProcessorId { get; init; }
        public bool IsDefaultProcessor { get; init; }
        /// <summary>True when the processor returned an invoice with line items and rounding under 1.</summary>
        public bool Succeeded { get; init; }
        public decimal RoundingAmount { get; init; }
        public int LineItemCount { get; init; }
        public double Confidence { get; init; }
        public Invoice.ProcessStatusType ProcessStatus { get; init; }
        /// <summary>This attempt's part of the processing log.</summary>
        public string Log { get; init; } = string.Empty;
        /// <summary>The invoice as this processor left it; null when it returned nothing.</summary>
        public Invoice? Invoice { get; init; }
        /// <summary>True for the attempt whose invoice the run returned.</summary>
        public bool Selected { get; set; }
    }

    /// <summary>The result of processing one invoice JSON.</summary>
    public sealed class ProcessingOutcome
    {
        public ProcessingStop Stop { get; init; }
        /// <summary>The processed invoice; null when the run stopped (<see cref="Stop"/>).</summary>
        public Invoice? Invoice { get; init; }
        /// <summary>Every core processor run, structured then raw, in order.</summary>
        public IReadOnlyList<CoreProcessorAttempt> Attempts { get; init; } = Array.Empty<CoreProcessorAttempt>();
        /// <summary>The whole processing log (also the invoice's Memo).</summary>
        public string Log { get; init; } = string.Empty;

        /// <summary>
        /// Balanced and auto-processed, but under <see cref="ProcessingOptions.AcceptedConfidence"/>: held for a person
        /// instead of exported (in the playground: would be held).
        /// </summary>
        public bool HeldForReview { get; init; }
    }

    /// <summary>One processing scenario of a playground request: a core logic and its parameters.</summary>
    public sealed class ProcessingScenario
    {
        /// <summary>The caller's id for the scenario, returned with its outcome.</summary>
        public string Id { get; init; } = string.Empty;
        public string? Label { get; init; }
        public string CoreLogic { get; init; } = string.Empty;
        /// <summary>The core logic's parameters, a JSON object.</summary>
        public string? Parameters { get; init; }
    }

    public sealed class ScenarioOutcome
    {
        public string ScenarioId { get; init; } = string.Empty;
        public string? Label { get; init; }
        public string CoreLogic { get; init; } = string.Empty;
        public ProcessingOutcome Outcome { get; init; } = new();
    }
}
