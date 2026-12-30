import type {
  AutoDetectDetection,
  DemoRunResult,
  Invoice,
  LineItem,
} from "../../types/demo";
import type {
  DemoStage,
  DetectionState,
  ExtractionState,
  PdfSessionFile,
  ReconciliationState,
} from "../../stores/useDemoStore";
import { formatProcessStatus, isJson, money } from "./shared";

export type StageStatus = "wait" | "running" | "done" | "error" | "stale";

export interface StageSummary {
  stage: DemoStage;
  index: number;
  title: string;
  caption: string;
  status: StageStatus;
  metrics: { label: string; value: string; tone?: "good" | "warn" | "bad" }[];
  flowsOn?: string;
  elapsedMs?: number | null;
}

const kb = (bytes: number) =>
  bytes >= 1024 * 1024 ? `${(bytes / 1024 / 1024).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;

export function allRuns(r: ReconciliationState): { key: string; invoiceIndex: number; run: DemoRunResult }[] {
  return (r.result?.invoices ?? []).flatMap((inv) =>
    inv.runs.map((run) => ({ key: `${inv.index}:${run.scenarioId}`, invoiceIndex: inv.index, run })),
  );
}

export function selectedRun(r: ReconciliationState) {
  const runs = allRuns(r);
  return runs.find((x) => x.key === r.selectedRun) ?? runs[0] ?? null;
}

export function stageSummaries(
  pdf: PdfSessionFile | null,
  d: DetectionState,
  x: ExtractionState,
  r: ReconciliationState,
): StageSummary[] {
  const run = selectedRun(r);
  const inv = run?.run.invoice;
  const winner = run?.run.attempts.find((a) => a.selected);
  const stale = !!r.result && r.resultInput !== x.json;
  const jsonReady = x.json.trim().length > 0 && isJson(x.json);
  const det = x.response?.detection ?? d.detection;

  return [
    {
      stage: "pdf",
      index: 1,
      title: "PDF Session",
      caption: "In-browser only (never stored)",
      status: pdf ? "done" : "wait",
      metrics: pdf
        ? [
            { label: "File", value: pdf.name },
            { label: "Size / Pages", value: `${kb(pdf.sizeBytes)} · ${pdf.pages ?? "…"}p` },
            ...(d.abns.length > 0 ? [{ label: "Detected ABN", value: d.abns.join(", ") }] : []),
          ]
        : [{ label: "Input", value: "Upload or pick a sample PDF" }],
      flowsOn: pdf ? "PDF bytes" : undefined,
    },
    {
      stage: "extraction",
      index: 2,
      title: "Auto-Detect & Extract",
      caption: "Boundary detection + column grading",
      status:
        d.busy || x.busy
          ? "running"
          : x.error || d.error
            ? "error"
            : x.response || det || jsonReady
              ? "done"
              : "wait",
      elapsedMs: x.elapsedMs ?? d.elapsedMs,
      metrics: [
        ...(det
          ? [
              {
                label: "Table Confidence",
                value: det.confidence,
                tone: det.confidence === "High" ? ("good" as const) : det.confidence === "Medium" ? ("warn" as const) : ("bad" as const),
              },
              {
                label: "Arithmetic Check",
                value: det.checkableRows > 0 ? `${det.passedRows} / ${det.checkableRows} rows` : `${det.itemRows} row(s)`,
                tone: det.checkableRows > 0 && det.passedRows === det.checkableRows ? ("good" as const) : undefined,
              },
            ]
          : []),
        ...(x.response
          ? [
              {
                label: "Extractor Source",
                value: x.response.source,
                tone: x.response.source === "Engine" ? ("good" as const) : ("warn" as const),
              },
            ]
          : []),
      ],
      flowsOn: jsonReady ? "Extraction JSON" : undefined,
    },
    {
      stage: "reconciliation",
      index: 3,
      title: "Tax Reconciliation",
      caption: r.mode === "auto" ? "Auto: 6 core tax strategies" : `${r.scenarios.length} custom scenario(s)`,
      status: r.busy ? "running" : r.error ? "error" : stale ? "stale" : r.result ? "done" : "wait",
      elapsedMs: r.elapsedMs,
      metrics: inv
        ? [
            { label: "Winning Logic", value: run?.run.selectedCoreLogic ?? "-", tone: "good" },
            {
              label: "Rounding",
              value: money(inv.roundingAmount),
              tone: Math.abs(inv.roundingAmount ?? 0) <= 1 ? "good" : "bad",
            },
            {
              label: "Confidence",
              value: winner ? `${Math.round(winner.confidence * 100)}%` : "-",
              tone: winner && winner.confidence >= 0.9 ? "good" : "warn",
            },
            { label: "Status", value: formatProcessStatus(inv.processStatus) },
          ]
        : [],
    },
  ];
}

export type CheckState = "pass" | "fail" | "partial" | "na";

export interface FieldRow {
  field: string;
  extracted: string;
  processed?: string;
  check: CheckState;
  note: string;
}

const clean = (s?: string | number | null) =>
  s === null || s === undefined ? "" : String(s).replace(/[^A-Za-z0-9]/g, "").toUpperCase();
const num = (s?: string | number | null) => {
  if (typeof s === "number") return s;
  const v = parseFloat(String(s ?? "").replace(/[^0-9.-]/g, ""));
  return Number.isFinite(v) ? v : null;
};
const close = (a: number | null, b: number | null) =>
  a !== null && b !== null && Math.abs(a - b) <= Math.max(0.02, 0.01 * Math.max(Math.abs(a), Math.abs(b)));

export function fieldRows(
  detection: AutoDetectDetection | null | undefined,
  extracted: Invoice | null | undefined,
  processed: Invoice | null | undefined,
): FieldRow[] {
  const header = (name: string) => detection?.headerFields.find((f) => f.field === name)?.value;
  const checkAgainstPage = (name: string, value: string | number | null | undefined, numeric: boolean): [CheckState, string] => {
    const seen = header(name);
    if (seen === undefined) return ["na", "Not detected on page"];
    const ok = numeric ? close(num(value), num(seen)) : clean(value) === clean(seen);
    return [ok ? "pass" : "fail", `Page: ${seen}`];
  };
  const v = (i: Invoice | null | undefined, f: (i: Invoice) => unknown, isMoney = false) =>
    !i ? "" : isMoney ? money(f(i) as number) : String(f(i) ?? "") || "-";

  const rows: FieldRow[] = [];
  const add = (field: string, get: (i: Invoice) => unknown, isMoney: boolean, check: [CheckState, string]) =>
    rows.push({
      field,
      extracted: v(extracted, get, isMoney),
      processed: processed ? v(processed, get, isMoney) : undefined,
      check: check[0],
      note: check[1],
    });

  add("Supplier ABN", (i) => i.supplierABN, false, checkAgainstPage("SupplierAbn", extracted?.supplierABN, false));
  add("Invoice #", (i) => i.invoiceNumber, false, checkAgainstPage("InvoiceNumber", extracted?.invoiceNumber, false));
  add(
    "Invoice Date",
    (i) => (i.invoiceDate ? String(i.invoiceDate).slice(0, 10) : ""),
    false,
    checkAgainstPage("InvoiceDate", extracted?.invoiceDate ? String(extracted.invoiceDate).slice(0, 10) : "", false),
  );
  add(
    "Due Date",
    (i) => (i.dueDate ? String(i.dueDate).slice(0, 10) : ""),
    false,
    checkAgainstPage("DueDate", extracted?.dueDate ? String(extracted.dueDate).slice(0, 10) : "", false),
  );
  add("Sub Total", (i) => i.subTotal, true, checkAgainstPage("SubTotal", extracted?.subTotal, true));
  add("Total Tax", (i) => i.totalTax, true, checkAgainstPage("TotalTax", extracted?.totalTax, true));
  add("Total Amount", (i) => i.totalAmount, true, checkAgainstPage("TotalAmount", extracted?.totalAmount, true));

  rows.push({
    field: "Line Items",
    extracted: extracted ? String(extracted.lineItems?.length ?? 0) : "",
    processed: processed ? String(processed.lineItems?.length ?? 0) : undefined,
    check:
      detection && extracted
        ? (extracted.lineItems?.length ?? 0) >= detection.itemRows
          ? "pass"
          : "partial"
        : "na",
    note: detection ? `Detector rows: ${detection.itemRows}` : "",
  });

  if (processed) {
    rows.push({
      field: "Rounding",
      extracted: "",
      processed: money(processed.roundingAmount),
      check: Math.abs(processed.roundingAmount ?? 0) <= 1 ? "pass" : "fail",
      note: "Within $1.00 reconciles",
    });
  }
  return rows;
}

export interface LineFieldRow {
  field: string;
  keyword: string;
  values: string;
  check: CheckState;
  note: string;
}

const LINE_FIELDS: { label: string; fields: string[]; has: (l: LineItem) => boolean }[] = [
  { label: "Product code", fields: ["ProductCode"], has: (l) => !!l.productCode },
  { label: "Description", fields: ["Description"], has: (l) => !!l.description },
  { label: "Quantity", fields: ["Quantity"], has: (l) => !!l.quantity },
  { label: "Unit of measure", fields: ["Measurement", "UnitPack", "WeightOrVolume"], has: (l) => !!l.unitOfMeasure || !!l.unitPack },
  { label: "Unit price (ex)", fields: ["UnitPrice", "UnitPriceExcludingGst"], has: (l) => !!l.unitPriceTaxExclusive || !!l.unitPrice },
  { label: "Unit price (inc)", fields: ["UnitPriceIncludingGst"], has: (l) => !!l.unitPriceTaxInclusive },
  { label: "Discount", fields: ["Discount"], has: (l) => !!l.discount },
  { label: "Line total (ex)", fields: ["LineTotal", "LineTotalExcludingGst"], has: (l) => !!l.lineTotalTaxExclusive || !!l.lineTotal },
  { label: "Line total (inc)", fields: ["LineTotalIncludingGst"], has: (l) => !!l.lineTotalTaxInclusive },
  { label: "Tax", fields: ["LineItemTax"], has: (l) => !!l.tax || !!l.hasTax },
];

export function lineFieldRows(detection: AutoDetectDetection | null | undefined, extracted: Invoice | null | undefined): LineFieldRow[] {
  const lines = extracted?.lineItems ?? [];
  return LINE_FIELDS.flatMap((f) => {
    const columns = (detection?.columns ?? []).filter((c) => !!c.field && f.fields.includes(c.field));
    const count = lines.filter(f.has).length;
    if (columns.length === 0 && count === 0) return [];
    const values = extracted ? `${count} / ${lines.length}` : "";
    const keyword = columns.map((c) => c.header).join(", ");
    const contested = columns.flatMap((c) => c.contested ?? []);
    let check: CheckState;
    let note: string;
    if (columns.length === 0) {
      check = "na";
      note = "No column mapped";
    } else if (!columns.some((c) => c.hasValues)) {
      check = "partial";
      note = "Column empty on page";
    } else if (extracted && count === 0) {
      check = "fail";
      note = "Mapped column had no extracted values";
    } else if (contested.length > 0) {
      check = "partial";
      note = `Also fits: ${contested.join(", ")}`;
    } else {
      check = "pass";
      note = "Column mapped & extracted";
    }
    return [{ field: f.label, keyword, values, check, note }];
  });
}
