using System.Text.Json;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocumentExtraction.Processing.Pipeline
{
    /// <summary>
    /// Processes one invoice's extraction JSON: map it to an invoice, find the supplier and its core processors, run them
    /// and pick the result. Written once and used by every caller: the
    /// processing queue, the batch test run and the playground. What differs between them is passed in, never
    /// branched on a test flag:
    /// <list type="bullet">
    /// <item>what it reads (<see cref="IProcessingDataSource"/>: over HTTP in the function, from services in the API);</item>
    /// <item>what its decisions cause (<see cref="IProcessingEffects"/>: applied in production, nothing in the playground);</item>
    /// <item>which processors run (<see cref="ProcessingRequest.Processors"/>: the supplier's saved ones, or the ones asked for).</item>
    /// </list>
    /// </summary>
    public sealed class InvoiceProcessor
    {
        /// <summary>Key names under which a multi-invoice extraction lists its invoices.</summary>
        private static readonly string[] MultiInvoicesNames = { "invoices" };

        /// <summary>
        /// The core logics auto-processing tries (the user, 2026-10-16): tax exclusive and inclusive, each as stated, with
        /// the quantity recalculated, and with the unit price recalculated. The NoSubtotal variants and
        /// TaxExclusiveForLiquorUsingBasePrice are left out; when the Liquor variant could be chosen automatically is a
        /// separate investigation.
        /// </summary>
        public static readonly IReadOnlyList<string> AutoCoreLogics = new[]
        {
            "TaxExclusive",
            "TaxInclusive",
            "TaxExclusiveCalculateQuantity",
            "TaxInclusiveCalculateQuantity",
            "TaxExclusiveCalculateUnitPrice",
            "TaxInclusiveCalculateUnitPrice",
        };

        private static readonly InvoiceDB.ProcessStatusType[] FailedStatuses =
        {
            InvoiceDB.ProcessStatusType.NoABN, InvoiceDB.ProcessStatusType.NoSupplierFound, InvoiceDB.ProcessStatusType.NoTemplate,
            InvoiceDB.ProcessStatusType.ProcessFailed, InvoiceDB.ProcessStatusType.RoundingError,
        };

        /// <summary>Processing stopped before any core processor ran: the invoice's rounding (0) means nothing.</summary>
        private static readonly InvoiceDB.ProcessStatusType[] NotProcessedStatuses =
        {
            InvoiceDB.ProcessStatusType.NoABN, InvoiceDB.ProcessStatusType.NoSupplierFound, InvoiceDB.ProcessStatusType.NoTemplate,
        };

        private readonly IProcessingDataSource _data;
        private readonly IProcessingEffects _effects;
        private readonly ProcessingOptions _options;
        private readonly ILogger _logger;

        public InvoiceProcessor(IProcessingDataSource data, IProcessingEffects effects, ProcessingOptions options, ILogger? logger = null)
        {
            _data = data;
            // A playground run changes nothing, whatever effects it is given.
            _effects = options.Run == ProcessingRun.Playground ? NoProcessingEffects.Instance : effects;
            _options = options;
            _logger = logger ?? NullLogger.Instance;
        }

        /// <summary>The processors used when a supplier has none saved and <see cref="ProcessingOptions.UseDefaultProcessors"/> is on.</summary>
        public static List<CoreProcessor> DefaultProcessors(string abn) => new List<CoreProcessor>
        {
                new CoreProcessor(0, abn, "TaxExclusive", null),
                new CoreProcessor(1, abn, "TaxInclusive", null),
                //new CoreProcessor(2, abn, "TaxExclusiveCalculateQuantity", null),
                //new CoreProcessor(3, abn, "TaxInclusiveCalculateQuantity", null),
                //new CoreProcessor(4, abn, "TaxExclusiveCalculateUnitPrice", null),
                //new CoreProcessor(5, abn, "TaxInclusiveCalculateUnitPrice", null)
        };

        /// <summary>The <see cref="AutoCoreLogics"/> as processors, for an auto-processing request.</summary>
        /// <summary>
        /// True when the invoice may be exported without a person checking it: anything but an auto-processed invoice
        /// (the supplier's saved processors are trusted as before), or an auto-processed one at or over
        /// <paramref name="acceptedConfidence"/>. Confidence is rounded to 2 decimals, so the comparison allows for that.
        /// </summary>
        public static bool MeetsAcceptedConfidence(Invoice invoice, double acceptedConfidence) =>
            invoice.ProcessStatus != Invoice.ProcessStatusType.AutoProcessed || invoice.Confidence >= acceptedConfidence - 1e-9;

        public static List<CoreProcessor> AutoProcessors() =>
            AutoCoreLogics.Select((name, index) => new CoreProcessor { Id = index, KeyName = "Auto", ClassName = name, AdditionalParams = null }).ToList();

        /// <summary>
        /// The invoice JSONs in one extraction file: one, or one per invoice of its internal extraction, or each entry of
        /// its "invoices" list.
        /// </summary>
        public static IList<string> SplitInvoiceJsons(string json)
        {
            if (TemplateExtractionEnvelope.Split(json) is { } internalInvoices) return internalInvoices;
            JsonElementHelper.IsJsonHasMultipleInvoice(json, MultiInvoicesNames, out var invoiceJsons);
            return invoiceJsons;
        }

        /// <summary>Runs each scenario on its own copy of the invoice and returns one outcome per scenario, in order.</summary>
        public async Task<IReadOnlyList<ScenarioOutcome>> ProcessScenariosAsync(string fileName, string json, IEnumerable<ProcessingScenario> scenarios)
        {
            var outcomes = new List<ScenarioOutcome>();
            foreach (var scenario in scenarios)
            {
                var processors = new List<CoreProcessor> { new CoreProcessor { Id = 0, KeyName = "Test", ClassName = scenario.CoreLogic, AdditionalParams = null } };
                var outcome = await ProcessAsync(new ProcessingRequest { FileName = fileName, Json = json, Processors = processors, Parameters = scenario.Parameters });
                outcomes.Add(new ScenarioOutcome { ScenarioId = scenario.Id, Label = scenario.Label, CoreLogic = scenario.CoreLogic, Outcome = outcome });
            }
            return outcomes;
        }

        public async Task<ProcessingOutcome> ProcessAsync(ProcessingRequest request)
        {
            string fullFileName = request.FileName;
            string json = request.Json;
            int? invoiceId = request.InvoiceId;
            string structuredInvoice = string.Empty;
            string rawInvoice = string.Empty;
            string v1DataInvoice = string.Empty;
            bool isProcessingWithV1Data = false;
            Invoice? structured_invoice = null;
            Invoice? raw_invoice = null;
            var fileNameWithOutExtension = Path.GetFileNameWithoutExtension(fullFileName);
            var attempts = new List<CoreProcessorAttempt>();
            // One log for the whole operation (mapping + core processing) so the persisted Memo is the complete
            // processing record, not just the last core-processor pass.
            var operationLog = new LogHelper();
            string? extractionSource = null;
            bool hasAiResult = false;
            TemplateExtractionEnvelope.Content? internalExtraction = null;

            if (_options.InPipeline)
            {
                //Fetch emailAttachment data to check processing state
                var emailAttachment = await _data.GetAttachmentAsync(fileNameWithOutExtension);
                if (emailAttachment == null)
                {
                    _logger.LogError("Email attachment not found for file {FileName}", fullFileName);
                }
                if (emailAttachment?.ProcessingState == ApplicationConstant.ProcessingStateType.QueuedToV1Extraction)
                {
                    //This task entered the queue after being queued to V1 extraction
                    //-> flag isProcessingWithV1Data to true then continue
                    isProcessingWithV1Data = true;
                }
            }
            using (JsonDocument document = JsonDocument.Parse(json))
            {
                // Internal extraction (saved template / auto-extract) has its own property; the AI and V1 keys are
                // looked up as before, outside it.
                if (TemplateExtractionEnvelope.TryRead(document.RootElement, out var content)) internalExtraction = content;
                var outside = internalExtraction == null ? document.RootElement : WithoutInternal(document.RootElement);
                if (TryFindPropertyRecursive(outside, "V1ExtractionResponse", out var v1DataInvoiceElement))
                {
                    v1DataInvoice = GetElementAsJsonString(v1DataInvoiceElement);
                }
                if (TryFindPropertyRecursive(outside, "structured_invoice", out var structuredInvoiceElement))
                {
                    structuredInvoice = GetElementAsJsonString(structuredInvoiceElement);
                    hasAiResult = true;
                }
                if (TryFindPropertyRecursive(outside, "raw_invoice", out var rawInvoiceJsonElement))
                {
                    var rawText = GetElementAsJsonString(rawInvoiceJsonElement);
                    rawInvoice = string.IsNullOrWhiteSpace(rawText) ? json : rawText;
                    hasAiResult = true;
                }
                else
                {
                    rawInvoice = json; // Fallback to the original JSON if no raw_invoice is found
                }
            }
            // Which result is processed: the V1 response when it came back, else the AI result, else the internal extraction.
            bool useInternal = internalExtraction is { Invoices.Count: > 0 } && string.IsNullOrEmpty(v1DataInvoice) && !hasAiResult;
            if (useInternal)
            {
                extractionSource = internalExtraction!.Source;
                operationLog.AppendInfo($"Extracted by {extractionSource}");
                foreach (var warning in internalExtraction.Warnings)
                {
                    operationLog.AppendWarning(warning);
                }
            }
            IEnumerable<Invoice> v1_raw_invoices = Enumerable.Empty<Invoice>();

            IEnumerable<Invoice> v1_structured_invoices = Enumerable.Empty<Invoice>();
            //Only trying to deserialize V1 data and convert to Invoice object if it exists - Will decide how to use this later
            if (!string.IsNullOrEmpty(v1DataInvoice))
            {
                try
                {
                    var v1Data = JsonSerializer.Deserialize<V1InvoiceWrapper>(v1DataInvoice, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (v1Data?.raw_invoice?.Count() > 0)
                    {
                        v1_raw_invoices = v1Data.raw_invoice.Select(x => new Invoice(x)).ToList();
                    }
                    if (v1Data?.structured_invoice?.Count() > 0)
                    {
                        v1_structured_invoices = v1Data.structured_invoice.Select(x => new Invoice(x)).ToList();
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "An error occurred while deserializing V1ExtractionResponse.");
                    v1DataInvoice = string.Empty; // Reset if deserialization fails
                }
            }
            else
            {
                //if v1DataInvoice is empty but isProcessingWithV1Data is true--> log as error for now
                if (isProcessingWithV1Data)
                {
                    _logger.LogError("V1ExtractionResponse is empty but email attachment {FileName} is marked as QueuedToV1Extraction.", fullFileName);
                }
            }

            var abns = useInternal
                ? internalExtraction!.Invoices.Select(i => new string((i.SupplierABN ?? string.Empty).Where(char.IsLetterOrDigit).ToArray())).Where(a => a.Length > 0).Distinct().ToList()
                : GetAbns(structuredInvoice, rawInvoice);
            if (!abns.Any())
            {
                // The playground carries on without an ABN; the pipeline stops here.
                if (_options.InPipeline)
                {
                    await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.NoABN);
                    return new ProcessingOutcome { Stop = ProcessingStop.NoAbn };
                }
            }
            // V1 is an external system: a test run never routes to it (its effects record what production would do).
            else if (_options.InPipeline && _options.RouteAndPersist && _options.Run != ProcessingRun.TestRun)
            {
                var isProcessThroughV1 = await _data.IsProcessedThroughV1Async(abns);
                if (isProcessThroughV1)
                {
                    await _effects.QueueToV1Async(fullFileName);
                    return new ProcessingOutcome { Stop = ProcessingStop.RoutedToV1 };
                }
            }
            Invoice? processedInvoice = null;
            var structuredFieldMappers = await _data.GetFieldMappersAsync(new List<string>() { "default" });
            // The internal extraction is already in the V3 shape, with its line-item tax flags: no mapping, no raw retry.
            structured_invoice = useInternal ? internalExtraction!.Invoices[0].ToInvoice()
                : GetInvoiceFromExtractResult(v1_structured_invoices, structuredInvoice, structuredFieldMappers, operationLog);
            if (structured_invoice != null)
            {
                structured_invoice.IsProcessedUsingRawExtraction = false;
                processedInvoice = await ProcessExtractedInvoice(fullFileName, structured_invoice, abns, operationLog, request, attempts);
                if (processedInvoice != null)
                {
                    if ((Math.Abs(processedInvoice.RoundingAmount) > 1.0 || FailedStatuses.Contains(processedInvoice.ProcessStatus)) && _options.RetryWithRawData && !useInternal)
                    {
                        var rawFieldMappers = await _data.GetFieldMappersAsync(abns);
                        raw_invoice = GetInvoiceFromExtractResult(v1_raw_invoices, rawInvoice, rawFieldMappers, operationLog);
                        if (raw_invoice != null)
                        {
                            raw_invoice.IsProcessedUsingRawExtraction = true;
                            var processedInvoiceWithRaw = await ProcessExtractedInvoice(fullFileName, raw_invoice, abns, operationLog, request, attempts);
                            //Compare using raw and struct extracted invoice to get most accurate invoice
                            if (processedInvoiceWithRaw != null
                                && processedInvoiceWithRaw.ProcessStatus != InvoiceDB.ProcessStatusType.ProcessFailed
                                // An unprocessed invoice has rounding 0: it never replaces a processed one (2026-10-16).
                                && (!NotProcessedStatuses.Contains(processedInvoiceWithRaw.ProcessStatus) || NotProcessedStatuses.Contains(processedInvoice.ProcessStatus))
                                && Math.Abs(processedInvoiceWithRaw.RoundingAmount) <= Math.Abs(processedInvoice.RoundingAmount))
                            {
                                processedInvoice = processedInvoiceWithRaw;
                                // No manual structured+raw splice: the shared operationLog already holds both passes.
                            }
                        }

                    }

                    // AcceptedConfidence (2026-10-18): a balanced auto-processed invoice under it goes to a person, not to CTB.
                    // Auto-extract never exports, so the gate doesn't apply to it.
                    bool heldForReview = !FailedStatuses.Contains(processedInvoice.ProcessStatus)
                        && Math.Abs(processedInvoice.RoundingAmount) <= 1
                        && extractionSource != TemplateExtractionEnvelope.SourceAutoExtract
                        && !MeetsAcceptedConfidence(processedInvoice, _options.AcceptedConfidence);
                    if (heldForReview)
                    {
                        operationLog.AppendInfo($"Not exported automatically: auto-processed with confidence {processedInvoice.Confidence:0.00}, " +
                            $"under the accepted {_options.AcceptedConfidence:0.00}. Held for review.");
                    }

                    // Persist the whole-operation processing log (mapping + core processing, including any shadow
                    // divergences) as the invoice Memo, so it survives regardless of which pass was selected.
                    processedInvoice.Memo = operationLog.ToString();
                    foreach (var attempt in attempts)
                    {
                        attempt.Selected = ReferenceEquals(attempt.Invoice, processedInvoice);
                    }
                    if (_options.InPipeline && _options.RouteAndPersist)
                    {
                        // Update the attachment's row for this invoice (re-extract carries no InvoiceId; 2026-10-18).
                        if (request.ExistingRows != null)
                            invoiceId = request.ExistingRows.Claim(processedInvoice.InvoiceNumber, invoiceId);
                        invoiceId = await _effects.SaveInvoiceAsync(processedInvoice, invoiceId);
                        // Only a processed invoice is exported (2026-10-16). Before, an invoice that was never processed
                        // (no supplier, no core processor, every core processor failing) had rounding 0 and was exported.
                        bool processed = !FailedStatuses.Contains(processedInvoice.ProcessStatus);
                        if (NotProcessedStatuses.Contains(processedInvoice.ProcessStatus))
                        {
                            // Saved for a person to finish; the attachment keeps the reason.
                            await _effects.SetStatusAsync(fullFileName, NotProcessedState(processedInvoice.ProcessStatus));
                        }
                        else if (extractionSource == TemplateExtractionEnvelope.SourceAutoExtract)
                        {
                            // Auto-extract (beta) reads the PDF without a saved template: a person checks every such
                            // invoice. Balanced means it is ready for that check; unbalanced means the reading failed.
                            await _effects.SetStatusAsync(fullFileName, processed && Math.Abs(processedInvoice.RoundingAmount) <= 1
                                ? ApplicationConstant.ProcessingStateType.RequiredIntervention
                                : ApplicationConstant.ProcessingStateType.ExtractionFailed);
                        }
                        else if (heldForReview)
                        {
                            await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.RequiredIntervention);
                        }
                        else if (processed && Math.Abs(processedInvoice.RoundingAmount) <= 1)
                        {
                            await _effects.ExportAsync(invoiceId.Value);
                            await _effects.SetStatusAsync(fullFileName, (isProcessingWithV1Data ? ApplicationConstant.ProcessingStateType.ProcessedInV1 : ApplicationConstant.ProcessingStateType.Completed));
                        }
                        else
                        {
                            if (isProcessingWithV1Data)
                            {
                                await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.RequiredIntervention);
                            }
                            else
                            {
                                await _effects.QueueToV1Async(fullFileName);
                            }
                        }
                    }

                    return new ProcessingOutcome { Invoice = processedInvoice, Attempts = attempts, Log = operationLog.ToString(), HeldForReview = heldForReview };
                }
            }


            return new ProcessingOutcome { Stop = ProcessingStop.NotMapped, Attempts = attempts, Log = operationLog.ToString() };
        }

        private static ApplicationConstant.ProcessingStateType NotProcessedState(InvoiceDB.ProcessStatusType status) => status switch
        {
            InvoiceDB.ProcessStatusType.NoABN => ApplicationConstant.ProcessingStateType.NoABN,
            InvoiceDB.ProcessStatusType.NoSupplierFound => ApplicationConstant.ProcessingStateType.NoSupplierFound,
            _ => ApplicationConstant.ProcessingStateType.NoCoreProcessor,
        };

        private async Task<Invoice?> ProcessExtractedInvoice(string fileName, Invoice invoice, IEnumerable<string> documentAbns, LogHelper logBuilder, ProcessingRequest request, List<CoreProcessorAttempt> attempts)
        {
            var fileNameWithOutExtension = Path.GetFileNameWithoutExtension(fileName);
            var fullFileName = fileNameWithOutExtension + ".pdf";
            if (invoice.DocType == DocumentType.Type.Statement)
            {
                invoice.ProcessStatus = Invoice.ProcessStatusType.Processed;
                await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.Statement);
                return invoice; // No processing needed for statements
            }
            // Attachment files are named by their attachment id. Until 2026-10-16 a Release build parsed the name
            // (throwing on any other name) and a Debug build always used Guid.Empty.
            var emailAttachmentGuid = Guid.TryParse(fileNameWithOutExtension, out var parsedGuid) ? parsedGuid : Guid.Empty;
            invoice.FileUrl = fullFileName;
            string scope = $"{(_options.InPipeline ? "" : "TESTING: ")}Processing invoice from file {fullFileName} - using {(invoice.IsProcessedUsingRawExtraction ? "raw" : "structured")} data";
            using (logBuilder.BeginScope(scope))
            {
                await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.DataProcessing);
                var supplier = await GetSupplierForInvoice(invoice, documentAbns, logBuilder);
                if (supplier != null)
                {
                    invoice.CountryCode = supplier.Country;
                    invoice.TaxRate = supplier.TaxPercentage;
                    invoice.SupplierABN = supplier.SupplierABN;
                    _logger.LogInformation("Supplier found for invoice {FileName}", fileName);
                    // Processors asked for by the request replace the supplier's saved ones.
                    var coreProcessors = request.Processors ?? await _data.GetCoreProcessorsAsync(invoice.SupplierABN);
                    bool isUsingDefaultProcessors = false;

                    if (coreProcessors == null && _options.UseDefaultProcessors)
                    {
                        isUsingDefaultProcessors = true;
                        coreProcessors = DefaultProcessors(invoice.SupplierABN);
                        logBuilder.AppendInfo("Core processor not found; using default processor list");

                    }

                    if (coreProcessors == null)
                    {
                        await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.NoCoreProcessor);
                        _logger.LogInformation("No core processor found for invoice {FileName} - ABN {ABN}", fileName, invoice.SupplierABN);
                        invoice.ProcessStatus = Invoice.ProcessStatusType.NoTemplate;
                        invoice.LastUpdatedDateTime = DateTime.UtcNow;
                        logBuilder.AppendInfo($"No core processor found for invoice {fileName} - ABN {invoice.SupplierABN}");
                        invoice.Memo = logBuilder.ToString();
                        return invoice;
                    }

                    _logger.LogInformation("Core Processor(s) found for invoice {FileName}", fileName);
                    // Pure computation: run the processors and pick the best result. Any resulting side
                    // effects (persisting a discovered default processor, flagging manual intervention)
                    // are returned and applied here in the shell.
                    var runResult = RunCoreProcessors(invoice, coreProcessors, isUsingDefaultProcessors, emailAttachmentGuid, logBuilder, fileName,
                        request.Parameters, request.TryAll, attempts, _logger);
                    if (runResult.ProcessorToPersist != null)
                    {
                        await _effects.SaveDiscoveredProcessorAsync(runResult.ProcessorToPersist);
                    }
                    if (runResult.RequiresIntervention)
                    {
                        await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.RequiredIntervention);
                    }
                    return runResult.Invoice;
                }
                else
                {
                    _logger.LogInformation("No supplier found for invoice file {FileName}", fullFileName);
                    invoice.ProcessStatus = Invoice.ProcessStatusType.NoSupplierFound;
                    invoice.LastUpdatedDateTime = DateTime.UtcNow;
                    logBuilder.AppendInfo($"No supplier found for invoice file {fullFileName}");
                    invoice.Memo = logBuilder.ToString();
                    await _effects.SetStatusAsync(fullFileName, ApplicationConstant.ProcessingStateType.NoSupplierFound);
                    return invoice;
                }
            }
        }

        /// <summary>
        /// The supplier for an invoice: the one supplier matching its ABNs; among several, the one with its bank account,
        /// else the one with its supplier name, else the first. (Moved from the processing function's SupplierHelper.)
        /// When the invoice's own ABNs match no supplier, its <see cref="InvoiceDB.SupplierABN"/> and the ABNs the document
        /// was read with (<paramref name="documentAbns"/>) are tried: an invoice built from V1-shaped data (V1, a saved
        /// template, auto-extract) has no <see cref="Invoice.Abns"/>, only <c>SupplierABN</c> (fixed 2026-10-16).
        /// </summary>
        private async Task<Supplier?> GetSupplierForInvoice(Invoice invoice, IEnumerable<string> documentAbns, LogHelper logBuilder)
        {
            var supplier = await GetSupplierForAbns(invoice, invoice.Abns);
            if (supplier != null) return supplier;
            var fallbackAbns = new[] { invoice.SupplierABN }.Concat(documentAbns)
                .Where(abn => !string.IsNullOrWhiteSpace(abn)).Except(invoice.Abns).Distinct().ToList();
            if (fallbackAbns.Count == 0)
            {
                // Standalone demo mode: synthesize a default supplier when the uploaded invoice carries no ABN.
                return _options.Run == ProcessingRun.Playground ? await _data.GetSupplierAsync(string.Empty) : null;
            }
            supplier = await GetSupplierForAbns(invoice, fallbackAbns);
            if (supplier != null)
            {
                logBuilder.AppendInfo($"Supplier found by the document's ABN {supplier.SupplierABN}");
            }
            return supplier ?? (_options.Run == ProcessingRun.Playground ? await _data.GetSupplierAsync(string.Empty) : null);
        }

        private async Task<Supplier?> GetSupplierForAbns(Invoice invoice, IEnumerable<string> abns)
        {
            var suppliers = new List<Supplier>();
            foreach (var abn in abns)
            {
                var supplier = await _data.GetSupplierAsync(abn);
                if (supplier != null)
                {
                    suppliers.Add(supplier);
                }
            }
            if (suppliers.Count == 1)
            {
                return suppliers.First();
            }
            else if (suppliers.Count > 1)
            {
                //If bank account presented
                if (!string.IsNullOrWhiteSpace(invoice.BankAccount))
                {
                    return suppliers.FirstOrDefault(s => s.BankAccount == invoice.AccountNumber) ?? suppliers.First();
                }
                //If supplier name presented
                else if (!string.IsNullOrWhiteSpace(invoice.SupplierName))
                {
                    return suppliers.FirstOrDefault(s => s.SupplierName == invoice.SupplierName) ?? suppliers.First();
                }
                else
                {
                    return suppliers.First();
                }
            }
            else
            {
                return null;
            }
        }

        /// <summary>
        /// Result of <see cref="RunCoreProcessors"/>. Carries the selected invoice plus any side effects
        /// the (I/O-owning) caller must apply afterwards, so the run itself stays free of API/DB calls.
        /// </summary>
        public sealed class CoreProcessorRunResult
        {
            public CoreProcessorRunResult(Invoice invoice, CoreProcessor? processorToPersist, bool requiresIntervention)
            {
                Invoice = invoice;
                ProcessorToPersist = processorToPersist;
                RequiresIntervention = requiresIntervention;
            }

            /// <summary>The invoice selected by the run (a successful result, or the nearest-accurate fallback).</summary>
            public Invoice Invoice { get; }

            /// <summary>
            /// Non-null when a default processor succeeded and should be persisted via the core-processor API
            /// so it is reused next time. The caller performs the insert.
            /// </summary>
            public CoreProcessor? ProcessorToPersist { get; }

            /// <summary>
            /// True when the run landed on a rounding-error / failed result, i.e. the attachment should be
            /// flagged as requiring manual intervention. The caller performs the status update.
            /// </summary>
            public bool RequiresIntervention { get; }
        }

        /// <summary>
        /// Pure core-processor evaluation: runs each core processor's Execute/Finalize over a copy of
        /// <paramref name="invoice"/>, and selects among those that balance the one agreeing best with the printed
        /// figures (<see cref="PrintedAgreement"/>; the earlier one when equal). When none balances, the nearest by
        /// rounding variance is returned. Performs NO API/DB I/O — required side effects (persisting a discovered default
        /// processor, flagging manual intervention) are surfaced on the returned
        /// <see cref="CoreProcessorRunResult"/> for the caller to apply. This keeps the calculation path
        /// unit-testable without a live API or SQL: build an <see cref="Invoice"/> from a JSON fixture,
        /// pass the desired processors, and assert on the returned invoice.
        /// </summary>
        /// <param name="invoice">Invoice to process. Expected to already have SupplierABN/CountryCode populated.</param>
        /// <param name="coreProcessors">Processors to try, in order.</param>
        /// <param name="isUsingDefaultProcessors">When true, a successful processor is marked AutoProcessed and returned for persistence.</param>
        /// <param name="emailAttachmentGuid">Guid stamped onto the resulting invoice.</param>
        /// <param name="logBuilder">Log accumulator; written into the returned invoice's Memo.</param>
        /// <param name="fileName">File name, used for logging only.</param>
        /// <param name="requestParameters">JSON params applied to a processor that defines none (requests only; production passes none).</param>
        /// <param name="tryAll">Run every processor, to report them all, instead of stopping at one nothing can beat; the selection is unchanged.</param>
        /// <param name="attempts">When given, receives one entry per processor run.</param>
        public static CoreProcessorRunResult RunCoreProcessors(
            Invoice invoice,
            IEnumerable<CoreProcessor> coreProcessors,
            bool isUsingDefaultProcessors,
            Guid emailAttachmentGuid,
            LogHelper logBuilder,
            string fileName,
            string? requestParameters = null,
            bool tryAll = false,
            List<CoreProcessorAttempt>? attempts = null,
            ILogger? logger = null)
        {
            logger ??= NullLogger.Instance;
            string source = invoice.IsProcessedUsingRawExtraction ? "raw" : "structured";
            invoice.KeepPrintedTotals();
            double minVariance = double.MaxValue;
            Invoice nearestAccurateInvoice = new Invoice(invoice);
            CoreProcessorRunResult? best = null;
            PrintedAgreement bestAgreement = default;
            foreach (var coreProcessor in coreProcessors)
            {
                int logStart = logBuilder.ToString().Length;
                logBuilder.AppendInfo($"Processing invoice with core processor {coreProcessor.ClassName} ({coreProcessor.Id})" + (isUsingDefaultProcessors ? "(default)" : string.Empty) + ":");
                var extractedInvoice = new Invoice(invoice);
                Dictionary<string, string>? dict = null;
                if (!string.IsNullOrEmpty(coreProcessor.AdditionalParams))
                {
                    dict = JsonSerializer.Deserialize<Dictionary<string, string>>(coreProcessor.AdditionalParams);
                }
                if (dict == null && !string.IsNullOrEmpty(requestParameters))
                {
                    var temp = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(requestParameters);
                    if (temp != null)
                    {
                        dict = temp.ToDictionary(
                            kv => kv.Key,
                            kv => kv.Value.ToString()
                        );
                    }
                }

                using (logBuilder.BeginScope("Processing:"))
                {
                    extractedInvoice = ExecuteFile(extractedInvoice, coreProcessor.ClassName, logBuilder, "Core", "Execute", dict);
                }
                using (logBuilder.BeginScope("Finalizing:"))
                {
                    extractedInvoice = ExecuteFile(extractedInvoice, coreProcessor.ClassName, logBuilder, "Core", "Finalize", dict);
                }
                // Reported once this pass is decided; the log slice covers everything the pass wrote.
                void Record(Invoice? result, bool succeeded) => attempts?.Add(new CoreProcessorAttempt
                {
                    Source = source,
                    ClassName = coreProcessor.ClassName,
                    ProcessorId = coreProcessor.Id,
                    IsDefaultProcessor = isUsingDefaultProcessors,
                    Succeeded = succeeded,
                    RoundingAmount = result?.RoundingAmount ?? 0,
                    LineItemCount = result?.LineItems.Count ?? 0,
                    Confidence = result?.Confidence ?? 0,
                    ProcessStatus = result?.ProcessStatus ?? Invoice.ProcessStatusType.ProcessFailed,
                    Log = logBuilder.ToString().Substring(logStart),
                    Invoice = result,
                });
                //Validate extracted results; determine whether to try other core processors if existed
                if (extractedInvoice == null)
                {
                    logger.LogError("Core processor {Processor} failed to process invoice {FileName}", coreProcessor.ClassName, fileName);
                    logBuilder.AppendError($"Core processor {coreProcessor.ClassName} failed to process invoice {fileName}");
                    Record(null, false);
                    continue;
                }
                if (!extractedInvoice.LineItems.Any())
                {
                    logger.LogError("Core processor {Processor} results in no line item", coreProcessor.ClassName);
                    logBuilder.AppendError($"Core processor {coreProcessor.ClassName} results in no line item");
                    extractedInvoice.ProcessStatus = Invoice.ProcessStatusType.ProcessFailed;
                    Record(extractedInvoice, false);
                    if (best != null)
                    {
                        continue;
                    }
                    //If there is nearest accurate invoice, don't override it with extracfailed invoice
                    if (nearestAccurateInvoice.ProcessStatus != Invoice.ProcessStatusType.RoundingError)
                    {
                        nearestAccurateInvoice = extractedInvoice;
                        nearestAccurateInvoice.RoundingAmount = 999999.99;
                    }

                    continue;
                }
                extractedInvoice.CoreProcessorId = coreProcessor.Id;
                if (Math.Abs(extractedInvoice.RoundingAmount) >= 1)
                {
                    logBuilder.AppendInfo($"Rounding {extractedInvoice.RoundingAmount}");
                    Record(extractedInvoice, false);
                    if (best == null && minVariance > Math.Abs(extractedInvoice.RoundingAmount))
                    {
                        //Assign invoice rounding status in this step (to keep nearest accurate invoice + consider extract failed workflow)
                        minVariance = Math.Abs(extractedInvoice.RoundingAmount);
                        nearestAccurateInvoice = extractedInvoice;
                        nearestAccurateInvoice.ProcessStatus = Invoice.ProcessStatusType.RoundingError;
                    }
                }
                else
                {
                    var agreement = PrintedAgreement.Of(extractedInvoice, coreProcessor.ClassName);
                    if (best != null && agreement.CompareTo(bestAgreement) >= 0)
                    {
                        // Reported only: an earlier result agrees with the printed figures at least as well.
                        Record(extractedInvoice, true);
                        continue;
                    }
                    if (best != null)
                    {
                        logBuilder.AppendInfo($"{coreProcessor.ClassName} agrees better with the printed figures than the result selected so far");
                    }
                    extractedInvoice.ProcessStatus = isUsingDefaultProcessors ? Invoice.ProcessStatusType.AutoProcessed : Invoice.ProcessStatusType.Processed;
                    CoreProcessor? processorToPersist = null;
                    if (isUsingDefaultProcessors)
                    {
                        processorToPersist = new CoreProcessor
                        {
                            KeyName = invoice.SupplierABN,
                            ClassName = coreProcessor.ClassName,
                            AdditionalParams = coreProcessor.AdditionalParams,
                            LastRunTime = DateTime.UtcNow
                        };
                    }
                    extractedInvoice.EmailAttachmentId = emailAttachmentGuid;
                    extractedInvoice.Memo = logBuilder.ToString();
                    Record(extractedInvoice, true);
                    best = new CoreProcessorRunResult(extractedInvoice, processorToPersist, requiresIntervention: false);
                    bestAgreement = agreement;
                    if (!tryAll && agreement.IsPerfect)
                    {
                        return best;
                    }
                }
            }
            if (best != null)
            {
                return best;
            }
            //If all core processors failed (due to rounding issue), get the most 'accurate' invoice with memo
            nearestAccurateInvoice.EmailAttachmentId = emailAttachmentGuid;
            //If not extract failed due to the above logic, assign rounding error status for nearest accurate invoice
            if (nearestAccurateInvoice.ProcessStatus != Invoice.ProcessStatusType.ProcessFailed)
            {
                nearestAccurateInvoice.ProcessStatus = Invoice.ProcessStatusType.RoundingError;
            }
            nearestAccurateInvoice.Memo = logBuilder.ToString();
            return new CoreProcessorRunResult(nearestAccurateInvoice, processorToPersist: null, requiresIntervention: true);
        }

        public static Invoice ExecuteFile(Invoice data, string className, LogHelper logBuilder, string logicType = "Core", string methodCall = "Execute", Dictionary<string, string>? additionalParams = null)
        {
            Invoice output = data;

            // Resolution is centralised in LogicClassResolver (the single source of truth for where the logic
            // classes live). logicType is retained for API compatibility; class names are unique across Core/Custom.
            var logic = LogicClassResolver.CreateInstance(className);
            if (logic == null)
            {
                return output;
            }

            object[] parameters = new object[] { data, logBuilder, additionalParams ?? new Dictionary<string, string>() };
            var method = logic.GetType().GetMethod(methodCall);
            if (method != null && method.Invoke(logic, parameters) is Invoice invoice)
            {
                output = invoice;
            }
            return output;
        }

        private Invoice? GetInvoiceFromExtractResult(IEnumerable<Invoice> v1Invoices, string v3InvoiceJson, IEnumerable<SupplierFieldMapper> supplierFieldMappers, LogHelper operationLog)
        {
            var v3Invoice = ConvertJsonToInvoice(v3InvoiceJson, supplierFieldMappers, operationLog);
            return v1Invoices.FirstOrDefault() ?? v3Invoice;
        }

        private Invoice? ConvertJsonToInvoice(string jsonString, IEnumerable<SupplierFieldMapper> supplierFieldMappers, LogHelper operationLog)
        {
            try
            {
                // Gated by config. "Legacy" = the greedy InvoiceMapper (unchanged). "Shadow" runs the
                // assignment mapper alongside and writes the field-level divergences into the operation log (so they
                // persist in Memo) while still returning the legacy result; "Assigner" switches to the assignment mapper.
                var mappingOptions = MappingOptions.FromConfig(_options.MappingMode);
                return InvoiceMappingRunner.Map(jsonString, supplierFieldMappers, mappingOptions, operationLog);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while converting json string to invoice object. {Json}", jsonString);
                operationLog.AppendError($"Failed to map extraction JSON to invoice: {ex.Message}");
                return null;
            }
        }

        /// <summary>The blob without its <c>internal_extraction</c> property, so key searches see only the AI and V1 data.</summary>
        private static JsonElement WithoutInternal(JsonElement root)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(root.GetRawText())!.AsObject();
            node.Remove(TemplateExtractionEnvelope.PropertyKey);
            using var doc = JsonDocument.Parse(node.ToJsonString());
            return doc.RootElement.Clone();
        }

        private static string GetElementAsJsonString(JsonElement element)
        {
            return element.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                ? element.GetRawText()
                : element.ToString();
        }

        private static bool TryFindPropertyRecursive(JsonElement element, string propertyName, out JsonElement found)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                    {
                        found = property.Value;
                        return true;
                    }

                    if (TryFindPropertyRecursive(property.Value, propertyName, out found))
                    {
                        return true;
                    }
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                {
                    if (TryFindPropertyRecursive(item, propertyName, out found))
                    {
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }

        private static IEnumerable<string> GetAbns(string structuredInvoice, string rawInvoice)
        {
            var rawAbnArray = FetchAbnsFromJson(rawInvoice);
            var structuredAbnArray = FetchAbnsFromJson(structuredInvoice);
            return rawAbnArray.Union(structuredAbnArray).Distinct();
        }

        private static IEnumerable<string> FetchAbnsFromJson(string jsonString)
        {
            using var document = JsonDocument.Parse(jsonString);
            var root = document.RootElement;

            // Create a dictionary of lower-cased property names to their JsonElement
            Dictionary<string, JsonElement> lowerCaseProperties = new();
            foreach (var property in root.EnumerateObject())
            {
                lowerCaseProperties[property.Name.ToLowerInvariant()] = property.Value;
            }

            if (lowerCaseProperties.TryGetValue("abn", out var abnElement) && abnElement.ValueKind == JsonValueKind.Array)
            {
                var abnList = new List<string>();
                foreach (var item in abnElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        abnList.Add(new string(item.ToString().Where(c => char.IsLetterOrDigit(c)).ToArray()));

                    }
                }
                return abnList;
            }

            return Array.Empty<string>();
        }
    }
}
