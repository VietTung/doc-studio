import axios, { type AxiosInstance } from "axios";
import type {
  DemoAutoDetectResponse,
  DemoAutoExtractResponse,
  DemoExtractRegionResponse,
  DemoParameterDescriptor,
  DemoProcessResponse,
} from "../types/demo";

export interface DemoApiClient {
  autoDetect: (file: string, pageIndex?: number) => Promise<DemoAutoDetectResponse>;
  autoExtract: (params: { file: string; fileName?: string; country?: string; taxRate?: number }) => Promise<DemoAutoExtractResponse>;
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
    autoExtract: async (params) =>
      (await http.post<DemoAutoExtractResponse>("/demo/auto-extract", params)).data,
    extractRegion: async (params) =>
      (await http.post<DemoExtractRegionResponse>("/demo/extract-region", params)).data,
    processInvoice: async (params) =>
      (await http.post<DemoProcessResponse>("/demo/process", params)).data,
    getCoreLogics: async () =>
      (await http.get<string[]>("/demo/core-logics")).data,
    getCoreLogicParameters: async (className) =>
      (await http.get<DemoParameterDescriptor[]>(`/demo/core-logics/${encodeURIComponent(className)}/parameters`)).data,
  };
}
