export { InvoiceExtractionStudio } from "./components/Studio/InvoiceExtractionStudio";
export { useDemoStore } from "./stores/useDemoStore";
export type {
  DemoEvent,
  DemoEventType,
  InvoiceExtractionStudioProps,
  AutoDetectDetection,
  DemoAutoExtractResponse,
  DocumentBundle,
  DocumentPipelineResult,
  StatementDocument,
  DemoProcessResponse,
  ExtractionScore,
  ConfidenceBreakdown,
  Invoice,
  LineItem,
} from "./types/demo";

export const INVOICE_DEMO_MESSAGE_SOURCE = "invoice-extraction-demo";

export interface InvoiceDemoHostMessage {
  target: typeof INVOICE_DEMO_MESSAGE_SOURCE;
  themeMode?: "light" | "dark";
  action?: "reset";
}

export interface InvoiceDemoChildMessage {
  source: typeof INVOICE_DEMO_MESSAGE_SOURCE;
  type: string;
  payload?: Record<string, unknown>;
}
