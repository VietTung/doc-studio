import type { SectionRegionDto } from "../components/PDFViewer/types";

export type TemplateJson = Record<string, unknown>;

export interface AutoDetectRegion {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface AutoDetectColumn {
  header: string;
  field?: string | null;
  sectionType?: string | null;
  score: number;
  region: AutoDetectRegion;
  contested: string[];
  hasValues: boolean;
}

export interface AutoDetectHeaderField {
  field: string;
  sectionType?: string | null;
  label: string;
  value: string;
  region: AutoDetectRegion;
}

export interface AutoDetectOverlay {
  kind: "table" | "column" | "header";
  label: string;
  sectionType: string;
  pageIndex: number;
  region: AutoDetectRegion;
}

export type AutoDetectConfidence = "None" | "Low" | "Medium" | "High";

export interface AutoDetectDetection {
  pageIndex: number;
  foundTable: boolean;
  confidence: AutoDetectConfidence;
  itemRows: number;
  checkableRows: number;
  passedRows: number;
  headerRegion?: AutoDetectRegion | null;
  tableRegion?: AutoDetectRegion | null;
  columns: AutoDetectColumn[];
  headerFields: AutoDetectHeaderField[];
  overlays: AutoDetectOverlay[];
  sampleRows: string[][];
  warnings: string[];
}

export interface LineItem {
  lineItemId?: number;
  productCode?: string | null;
  description?: string | null;
  brandName?: string | null;
  category?: string | null;
  unitOfMeasure?: string | null;
  unitPack?: string | null;
  quantity?: number | null;
  unitPrice?: number | null;
  unitPriceTaxExclusive?: number | null;
  unitPriceTaxInclusive?: number | null;
  lineTotal?: number | null;
  lineTotalTaxExclusive?: number | null;
  lineTotalTaxInclusive?: number | null;
  tax?: number | null;
  specialTaxAmount?: number | null;
  additionalFees?: number | null;
  freight?: number | null;
  discount?: number | null;
  hasTax?: boolean | null;
  hasSpecialTax?: boolean | null;
}

export interface Invoice {
  invoiceId?: number;
  invoiceNumber?: string | null;
  supplierABN?: string | null;
  supplierName?: string | null;
  invoiceDate?: string | null;
  dueDate?: string | null;
  subTotal?: number | null;
  totalTax?: number | null;
  totalDiscount?: number | null;
  freight?: number | null;
  taxExclusiveFreight?: number | null;
  taxInclusiveFreight?: number | null;
  additionalFees?: number | null;
  roundingAmount?: number | null;
  totalAmount?: number | null;
  confidence?: number | null;
  processStatus?: number | string | null;
  memo?: string | null;
  lineItems?: LineItem[];
}

export interface ScoreCheck {
  check: string;
  value: number;
  weight: number;
  contribution: number;
  detail: string;
}

export interface ExtractionScore {
  score: number;
  usable: boolean;
  lines: number;
  detectorLines: number;
  lineCount: number;
  pageTotal: number;
  invoiceNumber: number;
  sums: number;
  abnMatches: boolean;
  rowArithmetic: number;
  headerFields: number;
  notes: string[];
  checks?: ScoreCheck[];
}

export interface PageEvidence {
  detectorLines: number;
  total?: number | null;
  invoiceNumber?: string | null;
  tax?: number | null;
}

export interface ConfidencePart {
  part: string;
  value: number;
  weight: number;
  points: number;
  detail: string;
}

export interface ConfidenceBreakdown {
  confidence: number;
  parts: ConfidencePart[];
  formula: string;
}

export interface DemoAutoDetectResponse {
  isSuccess: boolean;
  info?: string | null;
  template: TemplateJson | null;
  detection: AutoDetectDetection;
  abns: string[];
}

export type AutoExtractSource = "None" | "Engine" | "Detector";

export interface DemoAutoExtractResponse {
  isSuccess: boolean;
  info?: string | null;
  source: AutoExtractSource;
  engineLineCount: number;
  detectorLineCount: number;
  invoices: Invoice[];
  detection: AutoDetectDetection;
  template: TemplateJson | null;
  page: PageEvidence;
  extractionScore?: ExtractionScore | null;
  abns: string[];
  extractionJson?: string | null;
}

export interface DemoExtractRegionResponse {
  text: string;
  keywords: string;
  value: string;
}

export interface DemoAttempt {
  source: string;
  coreLogic: string;
  isDefaultProcessor: boolean;
  succeeded: boolean;
  selected: boolean;
  roundingAmount: number;
  lineItemCount: number;
  confidence: number;
  confidenceBreakdown?: ConfidenceBreakdown | null;
  processStatus: string;
  log: string;
}

export interface DemoRunResult {
  scenarioId: string;
  label?: string | null;
  coreLogic?: string | null;
  stop: string;
  invoice?: Invoice | null;
  selectedCoreLogic?: string | null;
  log: string;
  heldForReview?: boolean;
  attempts: DemoAttempt[];
}

export interface DemoProcessResponse {
  mode: "auto" | "scenarios";
  acceptedConfidence: number;
  invoices: { index: number; runs: DemoRunResult[] }[];
}

export interface DemoParameterDescriptor {
  parameterName: string;
  dataType: string;
  defaultValue?: string | null;
  description?: string | null;
  nested: DemoParameterDescriptor[];
}

export interface RegionInspectionState {
  region: SectionRegionDto;
  pageIndex: number;
  sectionType: string;
  busy: boolean;
  result: DemoExtractRegionResponse | null;
  error: string | null;
}

export interface TaxRegionPreset {
  key: string;
  label: string;
  country: string;
  taxRate: number;
}

export const TAX_PRESETS: TaxRegionPreset[] = [
  { key: "AUS-10", label: "Australia (10% GST)", country: "AUS", taxRate: 10 },
  { key: "NZL-15", label: "New Zealand (15% GST)", country: "NZL", taxRate: 15 },
  { key: "UK-20", label: "United Kingdom (20% VAT)", country: "UK", taxRate: 20 },
  { key: "US-0", label: "United States (0% Tax)", country: "US", taxRate: 0 },
];

export interface SamplePdfPreset {
  id: string;
  fileName: string;
  label: string;
  description: string;
  tag: string;
}

export const SAMPLE_PDFS: SamplePdfPreset[] = [
  {
    id: "tax-ex",
    fileName: "sample-tax-exclusive.pdf",
    label: "Sample Supplier A (Tax Excl.)",
    description: "4 lines, 10% GST added in footer ($345.40)",
    tag: "Tax Exclusive",
  },
  {
    id: "tax-inc",
    fileName: "sample-tax-inclusive.pdf",
    label: "Sample Supplier B (Tax Incl.)",
    description: "GST-inclusive unit prices & line GST column ($297.00)",
    tag: "Tax Inclusive",
  },
  {
    id: "discount-mixed",
    fileName: "sample-discount-mixed-tax.pdf",
    label: "Sample Supplier C (Disc + Mixed GST)",
    description: "Line discount % + mixed GST & GST-free rows ($418.50)",
    tag: "Discount / Mixed",
  },
];

export type DemoEventType =
  | "pdf_loaded"
  | "detect_complete"
  | "extract_complete"
  | "region_sliced"
  | "reconcile_complete"
  | "error"
  | "reset";

export interface DemoEvent {
  type: DemoEventType;
  payload?: Record<string, unknown>;
}

export interface InvoiceExtractionStudioProps {
  /** Base URL of the .NET demo API (defaults to VITE_API_BASE_URL || "/api"). */
  apiBaseUrl?: string;
  /** Base URL for bundled synthetic sample PDFs (defaults to VITE_SAMPLES_BASE_URL || "/samples"). */
  samplesBaseUrl?: string;
  /** Matches the host portfolio's visual mode ("dark" recommended for 3D R3F portfolios). */
  themeMode?: "light" | "dark";
  /** True when mounted inside a parent tab/panel/modal: removes standalone page chrome and fills 100% height. */
  embedded?: boolean;
  /** Clears in-memory PDF bytes when unmounted (frees RAM on tab switch). Default: false. */
  resetOnUnmount?: boolean;
  /** Fires on key pipeline milestones for Web Audio / Howler.js SFX or 3D scene synchronization. */
  onEvent?: (event: DemoEvent) => void;
}
