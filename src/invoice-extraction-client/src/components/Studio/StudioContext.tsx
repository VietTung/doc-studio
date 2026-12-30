import React, { createContext, useContext, useMemo } from "react";
import { createDemoApi, resolveDefaultApiBaseUrl, resolveDefaultSamplesBaseUrl, type DemoApiClient } from "../../apis/demo";
import type { DemoEvent } from "../../types/demo";

export interface StudioRuntimeContextValue {
  api: DemoApiClient;
  apiBaseUrl: string;
  samplesBaseUrl: string;
  themeMode: "light" | "dark";
  embedded: boolean;
  emitEvent: (event: DemoEvent) => void;
}

const StudioContext = createContext<StudioRuntimeContextValue | null>(null);

export const StudioRuntimeProvider: React.FC<{
  apiBaseUrl?: string;
  samplesBaseUrl?: string;
  themeMode: "light" | "dark";
  embedded: boolean;
  onEvent?: (event: DemoEvent) => void;
  children: React.ReactNode;
}> = ({ apiBaseUrl, samplesBaseUrl, themeMode, embedded, onEvent, children }) => {
  const resolvedApi = (apiBaseUrl || resolveDefaultApiBaseUrl()).replace(/\/+$/, "");
  const resolvedSamples = (samplesBaseUrl || resolveDefaultSamplesBaseUrl()).replace(/\/+$/, "");

  const value = useMemo<StudioRuntimeContextValue>(
    () => ({
      api: createDemoApi(resolvedApi),
      apiBaseUrl: resolvedApi,
      samplesBaseUrl: resolvedSamples,
      themeMode,
      embedded,
      emitEvent: (ev) => onEvent?.(ev),
    }),
    [resolvedApi, resolvedSamples, themeMode, embedded, onEvent],
  );

  return <StudioContext.Provider value={value}>{children}</StudioContext.Provider>;
};

export function useStudioRuntime(): StudioRuntimeContextValue {
  const ctx = useContext(StudioContext);
  if (!ctx) throw new Error("useStudioRuntime must be used inside StudioRuntimeProvider");
  return ctx;
}
