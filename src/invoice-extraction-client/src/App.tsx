import React, { useEffect, useState } from "react";
import {
  INVOICE_DEMO_MESSAGE_SOURCE,
  InvoiceExtractionStudio,
  useDemoStore,
  type DemoEvent,
  type InvoiceDemoHostMessage,
} from "./embed";
import { DemoShell } from "./shell/DemoShell";

/**
 * Supports two host modes automatically:
 * 1. Standalone multi-tool tab shell (default).
 * 2. Bare embeddable studio when `?embed=1` is present (for iframe embedding in an Astro / R3F portfolio),
 *    with optional `?theme=dark|light`, `?api=<url>`, `?samples=<url>`, and a typed postMessage bridge.
 */
const App: React.FC = () => {
  const params = new URLSearchParams(window.location.search);
  const isEmbed = params.get("embed") === "1" || params.get("embed") === "true";
  const initialTheme = params.get("theme") === "light" ? "light" : "dark";
  const apiBaseUrl = params.get("api") || undefined;
  const samplesBaseUrl = params.get("samples") || undefined;

  const [embedTheme, setEmbedTheme] = useState<"light" | "dark">(initialTheme);

  useEffect(() => {
    if (!isEmbed) return;
    window.parent?.postMessage({ source: INVOICE_DEMO_MESSAGE_SOURCE, type: "ready" }, "*");

    const handleMessage = (event: MessageEvent<InvoiceDemoHostMessage>) => {
      const data = event.data;
      if (!data || data.target !== INVOICE_DEMO_MESSAGE_SOURCE) return;
      if (data.themeMode === "light" || data.themeMode === "dark") {
        setEmbedTheme(data.themeMode);
      }
      if (data.action === "reset") {
        useDemoStore.getState().reset();
      }
    };

    window.addEventListener("message", handleMessage);
    return () => window.removeEventListener("message", handleMessage);
  }, [isEmbed]);

  if (isEmbed) {
    const forwardEvent = (ev: DemoEvent) => {
      window.parent?.postMessage(
        { source: INVOICE_DEMO_MESSAGE_SOURCE, type: ev.type, payload: ev.payload },
        "*",
      );
    };
    return (
      <InvoiceExtractionStudio
        apiBaseUrl={apiBaseUrl}
        samplesBaseUrl={samplesBaseUrl}
        themeMode={embedTheme}
        embedded
        onEvent={forwardEvent}
      />
    );
  }

  return <DemoShell />;
};

export default App;
