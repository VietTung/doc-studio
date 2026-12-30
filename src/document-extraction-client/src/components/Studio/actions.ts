import type { DemoApiClient } from "../../apis/demo";
import { useDemoStore } from "../../stores/useDemoStore";
import { TAX_PRESETS, type DemoEvent } from "../../types/demo";
import type { SectionRegionDto } from "../PDFViewer/types";
import { cleanBase64, errorText, isJson, prettyJson } from "./shared";

const store = () => useDemoStore.getState();

function currentTaxPreset() {
  const key = store().taxPresetKey;
  return TAX_PRESETS.find((p) => p.key === key) ?? TAX_PRESETS[0];
}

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
    const res = await api.autoDetect(cleanBase64(pdf.dataUri), 0);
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
  const preset = currentTaxPreset();
  patchExtraction({ busy: true, error: null });
  const started = performance.now();
  try {
    const res = await api.autoExtract({
      file: cleanBase64(pdf.dataUri),
      fileName: pdf.name,
      country: preset.country,
      taxRate: preset.taxRate,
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
  const preset = currentTaxPreset();
  patchReconciliation({ busy: true, error: null });
  const started = performance.now();
  try {
    const res = await api.processInvoice({
      invoiceJson: extraction.json,
      fileName: pdf?.name,
      mode: reconciliation.mode,
      country: preset.country,
      taxRate: preset.taxRate,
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

export async function runFullPipeline(api: DemoApiClient, emit?: (ev: DemoEvent) => void): Promise<void> {
  const { pdf, setStage } = store();
  if (!pdf) return;
  setStage("extraction");
  const ok = await runAutoExtract(api, emit);
  if (ok) {
    setStage("reconciliation");
    await runReconcile(api, emit);
  }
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
  const { pdf, detection, extraction, reconciliation } = store();
  const base = (pdf?.name ?? "invoice-demo").replace(/\.pdf$/i, "");
  downloadJson(`${base}.demo-output.json`, {
    file: pdf ? { name: pdf.name, sizeBytes: pdf.sizeBytes, pages: pdf.pages } : null,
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
