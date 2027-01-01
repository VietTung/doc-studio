import { create } from "zustand";
import {
  DEFAULT_REGION,
  type AutoDetectDetection,
  type DemoAutoExtractResponse,
  type DemoProcessResponse,
  type DocumentBundle,
  type RegionInspectionState,
  type TaxRegion,
  type TemplateJson,
} from "../types/demo";

export type DemoStage = "pdf" | "extraction" | "reconciliation";

export interface PdfSessionFile {
  dataUri: string;
  name: string;
  sizeBytes: number;
  pages?: number;
}

export interface ScenarioDraft {
  id: string;
  label: string;
  color: string;
  coreLogic: string | null;
  parameters: string | null;
}

const SCENARIO_COLORS = ["blue", "green", "orange", "purple", "magenta", "cyan", "gold", "volcano"];

export interface DocumentsState {
  busy: boolean;
  error: string | null;
  bundle: DocumentBundle | null;
  /** Index into the bundle's results. */
  selected: number;
  /** The country the bundle was made with. */
  country: string | null;
  elapsedMs: number | null;
}

export interface DetectionState {
  busy: boolean;
  error: string | null;
  detection: AutoDetectDetection | null;
  template: TemplateJson | null;
  abns: string[];
  elapsedMs: number | null;
}

export interface ExtractionState {
  busy: boolean;
  error: string | null;
  response: DemoAutoExtractResponse | null;
  json: string;
  elapsedMs: number | null;
}

export interface ReconciliationState {
  mode: "auto" | "scenarios";
  scenarios: ScenarioDraft[];
  busy: boolean;
  error: string | null;
  result: DemoProcessResponse | null;
  resultInput: string | null;
  selectedRun: string | null;
  elapsedMs: number | null;
}

interface DemoStoreState {
  stage: DemoStage;
  /** The chosen country's code; the server takes the rate of the document's date. */
  country: string;
  regions: TaxRegion[];
  pdf: PdfSessionFile | null;
  documents: DocumentsState;
  detection: DetectionState;
  extraction: ExtractionState;
  reconciliation: ReconciliationState;
  regionInspect: RegionInspectionState | null;

  setStage: (stage: DemoStage) => void;
  setCountry: (country: string) => void;
  setRegions: (regions: TaxRegion[]) => void;
  setPdf: (pdf: PdfSessionFile | null) => void;
  setPdfPages: (pages: number) => void;
  patchDocuments: (patch: Partial<DocumentsState>) => void;
  /** Opens another document of the file: what was read from the one before is cleared, the chosen scenarios stay. */
  selectDocument: (index: number) => void;
  patchDetection: (patch: Partial<DetectionState>) => void;
  patchExtraction: (patch: Partial<ExtractionState>) => void;
  patchReconciliation: (patch: Partial<ReconciliationState>) => void;
  setRegionInspect: (state: RegionInspectionState | null) => void;
  addScenario: () => void;
  updateScenario: (id: string, patch: Partial<ScenarioDraft>) => void;
  removeScenario: (id: string) => void;
  reset: () => void;
}

const initialDocuments = (): DocumentsState => ({
  busy: false,
  error: null,
  bundle: null,
  selected: 0,
  country: null,
  elapsedMs: null,
});

const initialDetection = (): DetectionState => ({
  busy: false,
  error: null,
  detection: null,
  template: null,
  abns: [],
  elapsedMs: null,
});

const initialExtraction = (): ExtractionState => ({
  busy: false,
  error: null,
  response: null,
  json: "",
  elapsedMs: null,
});

const initialReconciliation = (): ReconciliationState => ({
  mode: "auto",
  scenarios: [
    { id: "S1", label: "Scenario 1", color: "blue", coreLogic: "TaxExclusive", parameters: null },
  ],
  busy: false,
  error: null,
  result: null,
  resultInput: null,
  selectedRun: null,
  elapsedMs: null,
});

export const useDemoStore = create<DemoStoreState>((set) => ({
  stage: "pdf",
  country: DEFAULT_REGION.code,
  regions: [DEFAULT_REGION],
  pdf: null,
  documents: initialDocuments(),
  detection: initialDetection(),
  extraction: initialExtraction(),
  reconciliation: initialReconciliation(),
  regionInspect: null,

  setStage: (stage) => set({ stage }),
  setCountry: (country) => set({ country }),
  setRegions: (regions) => set({ regions }),

  setPdf: (pdf) =>
    set({
      pdf,
      documents: initialDocuments(),
      detection: initialDetection(),
      extraction: initialExtraction(),
      reconciliation: initialReconciliation(),
      regionInspect: null,
    }),

  setPdfPages: (pages) =>
    set((s) => (s.pdf ? { pdf: { ...s.pdf, pages } } : s)),

  patchDocuments: (patch) =>
    set((s) => ({ documents: { ...s.documents, ...patch } })),

  selectDocument: (selected) =>
    set((s) => ({
      documents: { ...s.documents, selected },
      detection: initialDetection(),
      extraction: initialExtraction(),
      reconciliation: { ...initialReconciliation(), mode: s.reconciliation.mode, scenarios: s.reconciliation.scenarios },
      regionInspect: null,
    })),

  patchDetection: (patch) =>
    set((s) => ({ detection: { ...s.detection, ...patch } })),

  patchExtraction: (patch) =>
    set((s) => ({ extraction: { ...s.extraction, ...patch } })),

  patchReconciliation: (patch) =>
    set((s) => ({ reconciliation: { ...s.reconciliation, ...patch } })),

  setRegionInspect: (regionInspect) => set({ regionInspect }),

  addScenario: () =>
    set((s) => {
      const next = s.reconciliation.scenarios.length + 1;
      const id = `S${Date.now().toString(36).slice(-3)}${next}`;
      const color = SCENARIO_COLORS[(next - 1) % SCENARIO_COLORS.length];
      return {
        reconciliation: {
          ...s.reconciliation,
          scenarios: [
            ...s.reconciliation.scenarios,
            { id, label: `Scenario ${next}`, color, coreLogic: "TaxInclusive", parameters: null },
          ],
        },
      };
    }),

  updateScenario: (id, patch) =>
    set((s) => ({
      reconciliation: {
        ...s.reconciliation,
        scenarios: s.reconciliation.scenarios.map((sc) => (sc.id === id ? { ...sc, ...patch } : sc)),
      },
    })),

  removeScenario: (id) =>
    set((s) => ({
      reconciliation: {
        ...s.reconciliation,
        scenarios: s.reconciliation.scenarios.filter((sc) => sc.id !== id),
      },
    })),

  reset: () =>
    set({
      stage: "pdf",
      pdf: null,
      documents: initialDocuments(),
      detection: initialDetection(),
      extraction: initialExtraction(),
      reconciliation: initialReconciliation(),
      regionInspect: null,
    }),
}));
