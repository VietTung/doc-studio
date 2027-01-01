import axios, { type AxiosInstance } from "axios";
import type {
  DemoAutoDetectResponse,
  DemoAutoExtractResponse,
  DemoExtractRegionResponse,
  DemoParameterDescriptor,
  DemoProcessResponse,
  DocumentBundle,
  TaxRegion,
} from "../types/demo";

export interface DemoApiClient {
  autoDetect: (file: string, pageIndex?: number) => Promise<DemoAutoDetectResponse>;
  /** Finds the documents in a file, then reads, checks and decides on each. */
  extractDocuments: (params: { file: string; fileName?: string; country?: string; taxRate?: number }) => Promise<DocumentBundle>;
  /** The pages are 1-based; without them the first invoice or statement in the file is read. */
  autoExtract: (params: { file: string; fileName?: string; country?: string; taxRate?: number; startPage?: number; endPage?: number }) => Promise<DemoAutoExtractResponse>;
  extractRegion: (params: {
    file: string;
    pageIndex: number;
    x: number;
    y: number;
    width: number;
    height: number;
    sectionType?: string | null;
  }) => Promise<DemoExtractRegionResponse>;
  processInvoice: (params: {
    invoiceJson: string;
    fileName?: string;
    mode?: "auto" | "scenarios";
    country?: string;
    taxRate?: number;
    scenarios?: { id: string; label?: string; coreLogic: string; parameters?: string | null }[];
  }) => Promise<DemoProcessResponse>;
  /** The countries to choose from. */
  getRegions: () => Promise<TaxRegion[]>;
  getCoreLogics: () => Promise<string[]>;
  getCoreLogicParameters: (className: string) => Promise<DemoParameterDescriptor[]>;
}

export function resolveDefaultApiBaseUrl(): string {
  const fromEnv = import.meta.env.VITE_API_BASE_URL as string | undefined;
  return (fromEnv && fromEnv.trim().length > 0 ? fromEnv : "/api").replace(/\/+$/, "");
}

export function resolveDefaultSamplesBaseUrl(): string {
  const fromEnv = import.meta.env.VITE_SAMPLES_BASE_URL as string | undefined;
  return (fromEnv && fromEnv.trim().length > 0 ? fromEnv : "/samples").replace(/\/+$/, "");
}

export function createDemoApi(baseUrl: string = resolveDefaultApiBaseUrl()): DemoApiClient {
  const http: AxiosInstance = axios.create({
    baseURL: baseUrl.replace(/\/+$/, ""),
    headers: { "Content-Type": "application/json" },
    timeout: 60_000,
  });

  return {
    autoDetect: async (file, pageIndex = 0) =>
      (await http.post<DemoAutoDetectResponse>("/demo/auto-detect", { file, pageIndex })).data,
    extractDocuments: async (params) =>
      (await http.post<DocumentBundle>("/v1/documents/extract", params)).data,
    autoExtract: async (params) =>
      (await http.post<DemoAutoExtractResponse>("/demo/auto-extract", params)).data,
    extractRegion: async (params) =>
      (await http.post<DemoExtractRegionResponse>("/demo/extract-region", params)).data,
    processInvoice: async (params) =>
      (await http.post<DemoProcessResponse>("/demo/process", params)).data,
    getRegions: async () =>
      (await http.get<TaxRegion[]>("/demo/regions")).data,
    getCoreLogics: async () =>
      (await http.get<string[]>("/demo/core-logics")).data,
    getCoreLogicParameters: async (className) =>
      (await http.get<DemoParameterDescriptor[]>(`/demo/core-logics/${encodeURIComponent(className)}/parameters`)).data,
  };
}
