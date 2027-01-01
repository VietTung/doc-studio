import type { DemoApiClient } from "../../apis/demo";
import { useDemoStore } from "../../stores/useDemoStore";
import type { DemoEvent } from "../../types/demo";
import type { SectionRegionDto } from "../PDFViewer/types";
import { isInvoiceLike, selectedDocument } from "./derive";
import { cleanBase64, errorText, isJson, prettyJson } from "./shared";

const store = () => useDemoStore.getState();


/** The pages of the opened document, once the file has been split. */
const selectedPages = () => selectedDocument(store().documents)?.segment.pages;

const readBlobAsDataUri = (blob: Blob): Promise<string> =>
  new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () =>
      typeof reader.result === "string" ? resolve(reader.result) : reject(new Error("Could not read PDF bytes."));
    reader.onerror = () => reject(reader.error ?? new Error("Could not read PDF bytes."));
    reader.readAsDataURL(blob);
  });

export async function loadSamplePdf(
  samplesBaseUrl: string,
  fileName: string,
  emit?: (ev: DemoEvent) => void,
): Promise<boolean> {
  const res = await fetch(`${samplesBaseUrl}/${fileName}`);
  if (!res.ok) throw new Error(`Sample PDF "${fileName}" could not be loaded (HTTP ${res.status}).`);
  const blob = await res.blob();
  const dataUri = await readBlobAsDataUri(blob);
  store().setPdf({ dataUri, name: fileName, sizeBytes: blob.size });
  store().setStage("extraction");
  emit?.({ type: "pdf_loaded", payload: { name: fileName, sizeBytes: blob.size, sample: true } });
  return true;
}

export async function runAutoDetect(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { pdf, detection, patchDetection } = store();
  if (!pdf || detection.busy) return;
  patchDetection({ busy: true, error: null });
  const started = performance.now();
  try {
    const res = await api.autoDetect(cleanBase64(pdf.dataUri), (selectedPages()?.startPage ?? 1) - 1);
    const elapsedMs = Math.round(performance.now() - started);
    patchDetection({
      detection: res.detection,
      template: res.template,
      abns: res.abns ?? [],
      error: res.isSuccess ? null : res.info ?? "No table found.",
      elapsedMs,
    });
    emit?.({
      type: "detect_complete",
      payload: { confidence: res.detection.confidence, rows: res.detection.itemRows, elapsedMs },
    });
  } catch (err) {
    const msg = errorText(err);
    patchDetection({ error: msg, elapsedMs: null });
    emit?.({ type: "error", payload: { stage: "detect", message: msg } });
  } finally {
    patchDetection({ busy: false });
  }
}

export async function runAutoExtract(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<boolean> {
  const { pdf, extraction, patchDetection, patchExtraction, patchReconciliation } = store();
  if (!pdf || extraction.busy) return false;
  patchExtraction({ busy: true, error: null });
  const started = performance.now();
  try {
    const res = await api.autoExtract({
      ...selectedPages(),
      file: cleanBase64(pdf.dataUri),
      fileName: pdf.name,
      country: store().country,
    });
    const elapsedMs = Math.round(performance.now() - started);
    patchDetection({
      detection: res.detection,
      template: res.template,
      abns: res.abns ?? [],
      error: null,
      elapsedMs,
    });
    patchExtraction({
      response: res,
      json: prettyJson(res.extractionJson),
      elapsedMs,
      error: res.isSuccess ? null : res.info ?? "Extraction returned no data.",
    });
    patchReconciliation({ result: null, resultInput: null, error: null, elapsedMs: null, selectedRun: null });
    emit?.({
      type: "extract_complete",
      payload: {
        source: res.source,
        confidence: res.detection.confidence,
        lineCount: res.invoices[0]?.lineItems?.length ?? 0,
        elapsedMs,
      },
    });
    return !!res.extractionJson;
  } catch (err) {
    const msg = errorText(err);
    patchExtraction({ error: msg, elapsedMs: null });
    emit?.({ type: "error", payload: { stage: "extract", message: msg } });
    return false;
  } finally {
    patchExtraction({ busy: false });
  }
}

export function canReconcile(): boolean {
  const { extraction, reconciliation } = store();
  const valid = extraction.json.trim().length > 0 && isJson(extraction.json);
  return (
    valid &&
    (reconciliation.mode !== "scenarios" ||
      (reconciliation.scenarios.length > 0 && reconciliation.scenarios.every((s) => !!s.coreLogic)))
  );
}

export async function runReconcile(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { pdf, extraction, reconciliation, patchReconciliation } = store();
  if (reconciliation.busy || !canReconcile()) return;
  patchReconciliation({ busy: true, error: null });
  const started = performance.now();
  try {
    const res = await api.processInvoice({
      invoiceJson: extraction.json,
      fileName: pdf?.name,
      mode: reconciliation.mode,
      country: store().country,
      scenarios:
        reconciliation.mode === "scenarios"
          ? reconciliation.scenarios.map((s) => ({
              id: s.id,
              label: s.label,
              coreLogic: s.coreLogic!,
              parameters: s.parameters,
            }))
          : undefined,
    });
    const elapsedMs = Math.round(performance.now() - started);
    patchReconciliation({
      result: res,
      resultInput: extraction.json,
      elapsedMs,
      selectedRun: null,
    });
    const winner = res.invoices[0]?.runs[0];
    emit?.({
      type: "reconcile_complete",
      payload: {
        coreLogic: winner?.selectedCoreLogic,
        rounding: winner?.invoice?.roundingAmount,
        elapsedMs,
      },
    });
  } catch (err) {
    const msg = errorText(err);
    patchReconciliation({ error: msg, elapsedMs: null });
    emit?.({ type: "error", payload: { stage: "reconcile", message: msg } });
  } finally {
    patchReconciliation({ busy: false });
  }
}

/** Splits the file into its documents and decides on each. Opens the document that was open, or the first that matters. */
async function runDocuments(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<boolean> {
  const { pdf, documents, country, patchDocuments, selectDocument } = store();
  if (!pdf || documents.busy) return false;
  patchDocuments({ busy: true, error: null });
  const started = performance.now();
  // Another file may have been loaded while this one was read.
  const current = () => store().pdf?.dataUri === pdf.dataUri;
  try {
    const bundle = await api.extractDocuments({
      file: cleanBase64(pdf.dataUri),
      fileName: pdf.name,
      country: store().country,
    });
    if (!current()) return false;
    const elapsedMs = Math.round(performance.now() - started);
    const first = Math.max(0, bundle.results.findIndex((r) => r.decision !== "Ignored"));
    patchDocuments({ bundle, country, elapsedMs });
    selectDocument(documents.bundle && documents.selected < bundle.results.length ? documents.selected : first);
    emit?.({
      type: "documents_complete",
      payload: { documents: bundle.results.length, decisions: bundle.results.map((r) => r.decision), elapsedMs },
    });
    return true;
  } catch (err) {
    if (!current()) return false;
    const msg = errorText(err);
    patchDocuments({ error: msg, bundle: null, selected: 0, elapsedMs: null });
    emit?.({ type: "error", payload: { stage: "documents", message: msg } });
    return false;
  } finally {
    if (current()) patchDocuments({ busy: false });
  }
}

/** The invoice stages for the opened document. Anything else is complete with the bundle. */
async function runSelectedDocument(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { documents, setStage } = store();
  if (!isInvoiceLike(selectedDocument(documents))) {
    setStage("reconciliation");
    return;
  }
  setStage("extraction");
  const ok = await runAutoExtract(api, emit);
  if (ok) {
    setStage("reconciliation");
    await runReconcile(api, emit);
  }
}

export async function runFullPipeline(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { pdf, setStage } = store();
  if (!pdf) return;
  setStage("extraction");
  if (await runDocuments(api, emit)) await runSelectedDocument(api, emit);
}

export async function openDocument(api: DemoApiClient, index: number, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { documents, detection, extraction, reconciliation, selectDocument } = store();
  if (index === documents.selected || documents.busy || detection.busy || extraction.busy || reconciliation.busy) return;
  selectDocument(index);
  await runSelectedDocument(api, emit);
}
export async function inspectDrawnRegion(
  api: DemoApiClient,
  region: SectionRegionDto,
  pageIndex: number,
  sectionType: string,
  emit?: (ev: DemoEvent) => void,
): Promise<void> {
  const { pdf, setRegionInspect } = store();
  if (!pdf) return;
  setRegionInspect({ region, pageIndex, sectionType, busy: true, result: null, error: null });
  try {
    const res = await api.extractRegion({
      file: cleanBase64(pdf.dataUri),
      pageIndex,
      x: region.x,
      y: region.y,
      width: region.width,
      height: region.height,
      sectionType,
    });
    setRegionInspect({ region, pageIndex, sectionType, busy: false, result: res, error: null });
    emit?.({ type: "region_sliced", payload: { pageIndex, textLength: res.text.length } });
  } catch (err) {
    const msg = errorText(err);
    setRegionInspect({ region, pageIndex, sectionType, busy: false, result: null, error: msg });
    emit?.({ type: "error", payload: { stage: "region", message: msg } });
  }
}

export function downloadJson(fileName: string, value: unknown): void {
  const text = typeof value === "string" ? prettyJson(value) : JSON.stringify(value, null, 2);
  const url = URL.createObjectURL(new Blob([text], { type: "application/json" }));
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}

export function exportAllJson(): void {
  const { pdf, documents, detection, extraction, reconciliation } = store();
  const base = (pdf?.name ?? "invoice-demo").replace(/\.pdf$/i, "");
  downloadJson(`${base}.demo-output.json`, {
    file: pdf ? { name: pdf.name, sizeBytes: pdf.sizeBytes, pages: pdf.pages } : null,
    documents: documents.bundle,
    openedDocument: documents.bundle ? documents.selected : null,
    detection: detection.detection,
    generatedTemplate: detection.template,
    extraction: extraction.response
      ? {
          source: extraction.response.source,
          extractionScore: extraction.response.extractionScore,
          elapsedMs: extraction.elapsedMs,
          extractionJson: isJson(extraction.json) ? JSON.parse(extraction.json) : extraction.json,
        }
      : null,
    reconciliation: reconciliation.result,
  });
}
