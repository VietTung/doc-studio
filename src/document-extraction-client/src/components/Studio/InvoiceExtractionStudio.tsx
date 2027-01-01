import React, { useEffect, useRef, useState } from "react";
import { StyleProvider } from "@ant-design/cssinjs";
import { Badge, ConfigProvider, Segmented, Splitter, theme } from "antd";
import { FilePdfOutlined, TableOutlined } from "@ant-design/icons";
import type { InvoiceExtractionStudioProps } from "../../types/demo";
import { useDemoStore } from "../../stores/useDemoStore";
import DocumentBar from "./DocumentBar";
import DocumentPanel from "./DocumentPanel";
import InsightPanel from "./InsightPanel";
import { isInvoiceLike, selectedDocument } from "./derive";
import PipelineHeader from "./PipelineHeader";
import StageCards from "./StageCards";
import { StudioRuntimeProvider } from "./StudioContext";

type LayoutMode = "desktop" | "tablet" | "mobile";
type MobilePane = "document" | "insights";

const StudioWorkspace: React.FC<{ embedded: boolean }> = ({ embedded }) => {
  const { token } = theme.useToken();
  const containerRef = useRef<HTMLDivElement | null>(null);
  const [layoutMode, setLayoutMode] = useState<LayoutMode>(() => {
    if (typeof window === "undefined") return "desktop";
    if (window.innerWidth < 700) return "mobile";
    if (window.innerWidth < 1024) return "tablet";
    return "desktop";
  });
  const [mobilePane, setMobilePane] = useState<MobilePane>("document");

  const hasInsights = useDemoStore(
    (s) => Boolean(s.documents.bundle || s.detection.detection || s.extraction.response || s.reconciliation.result)
  );
  const reconciliationDone = useDemoStore(
    (s) =>
      Boolean(s.reconciliation.result && !s.reconciliation.busy) ||
      (!s.documents.busy && !isInvoiceLike(selectedDocument(s.documents)))
  );
  const prevReconciledRef = useRef(false);

  // Measure actual container width so layout responds cleanly inside iframes, modals, or standalone pages
  useEffect(() => {
    const el = containerRef.current;
    if (!el || typeof ResizeObserver === "undefined") return;

    const updateMode = (width: number) => {
      if (width < 700) setLayoutMode("mobile");
      else if (width < 1024) setLayoutMode("tablet");
      else setLayoutMode("desktop");
    };

    updateMode(el.clientWidth);
    const ro = new ResizeObserver((entries) => {
      const width = entries[0]?.contentRect.width;
      if (typeof width === "number" && width > 0) updateMode(width);
    });
    ro.observe(el);
    return () => ro.disconnect();
  }, []);

  // On mobile, smoothly jump to Results & Insights when a pipeline run completes
  useEffect(() => {
    if (layoutMode === "mobile" && reconciliationDone && !prevReconciledRef.current) {
      setMobilePane("insights");
    }
    prevReconciledRef.current = reconciliationDone;
  }, [layoutMode, reconciliationDone]);

  const isMobile = layoutMode === "mobile";
  const isTablet = layoutMode === "tablet";

  return (
    <div
      ref={containerRef}
      className="invoice-demo-root flex flex-col w-full h-full min-h-0 gap-2 overflow-hidden"
      style={{
        padding: isMobile ? 6 : embedded ? 8 : 12,
        background: token.colorBgLayout,
        color: token.colorText,
      }}
    >
      <PipelineHeader compact={isMobile} />
      <StageCards compact={isMobile} />
      <DocumentBar />

      {isMobile && (
        <Segmented<MobilePane>
          block
          size="middle"
          value={mobilePane}
          onChange={setMobilePane}
          options={[
            {
              value: "document",
              label: (
                <span className="inline-flex items-center gap-1.5">
                  <FilePdfOutlined /> PDF &amp; Samples
                </span>
              ),
            },
            {
              value: "insights",
              label: (
                <span className="inline-flex items-center gap-1.5">
                  <TableOutlined /> Results &amp; Tables
                  {hasInsights && <Badge status="success" />}
                </span>
              ),
            },
          ]}
        />
      )}

      <div
        className="flex-1 min-h-0 rounded-lg overflow-hidden"
        style={{
          background: token.colorBgContainer,
          border: `1px solid ${token.colorBorderSecondary}`,
        }}
      >
        {isMobile ? (
          <div className="h-full min-h-0 flex flex-col overflow-y-auto">
            {mobilePane === "document" ? <DocumentPanel /> : <InsightPanel />}
          </div>
        ) : isTablet ? (
          <Splitter layout="vertical" className="h-full">
            <Splitter.Panel defaultSize="46%" min="25%" max="72%" collapsible>
              <div className="h-full min-h-0 flex flex-col">
                <DocumentPanel />
              </div>
            </Splitter.Panel>
            <Splitter.Panel>
              <div className="h-full min-h-0 overflow-y-auto">
                <InsightPanel />
              </div>
            </Splitter.Panel>
          </Splitter>
        ) : (
          <Splitter className="h-full">
            <Splitter.Panel defaultSize="38%" min="24%" max="64%" collapsible>
              <div className="h-full min-h-0 flex flex-col">
                <DocumentPanel />
              </div>
            </Splitter.Panel>
            <Splitter.Panel>
              <div className="h-full min-h-0 overflow-y-auto">
                <InsightPanel />
              </div>
            </Splitter.Panel>
          </Splitter>
        )}
      </div>
    </div>
  );
};

/**
 * Self-contained, route-free, theme-aware Invoice Extraction & Mapping Studio.
 * Mounts cleanly standalone or as one tab/drawer inside a larger React / R3F / Astro portfolio.
 */
export const InvoiceExtractionStudio: React.FC<InvoiceExtractionStudioProps> = ({
  apiBaseUrl,
  samplesBaseUrl,
  themeMode = "light",
  embedded = false,
  resetOnUnmount = false,
  onEvent,
}) => {
  useEffect(() => {
    return () => {
      if (resetOnUnmount) {
        useDemoStore.getState().reset();
      }
    };
  }, [resetOnUnmount]);

  return (
    <StyleProvider layer>
      <ConfigProvider
        theme={{
          algorithm: themeMode === "dark" ? theme.darkAlgorithm : theme.defaultAlgorithm,
          token: {
            borderRadius: 6,
          },
        }}
      >
        <StudioRuntimeProvider
          apiBaseUrl={apiBaseUrl}
          samplesBaseUrl={samplesBaseUrl}
          themeMode={themeMode}
          embedded={embedded}
          onEvent={onEvent}
        >
          <StudioWorkspace embedded={embedded} />
        </StudioRuntimeProvider>
      </ConfigProvider>
    </StyleProvider>
  );
};

export default InvoiceExtractionStudio;
