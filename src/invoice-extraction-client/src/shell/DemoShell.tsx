import React, { useState } from "react";
import { StyleProvider } from "@ant-design/cssinjs";
import { Button, ConfigProvider, Descriptions, Drawer, Empty, Segmented, Space, Tabs, Tag, Typography, theme } from "antd";
import { BulbOutlined, FileSearchOutlined, InfoCircleOutlined, ToolOutlined } from "@ant-design/icons";
import { InvoiceExtractionStudio } from "../components/Studio/InvoiceExtractionStudio";
import type { DemoEvent } from "../types/demo";

interface DemoToolEntry {
  key: string;
  label: React.ReactNode;
  render: (themeMode: "light" | "dark", onEvent?: (ev: DemoEvent) => void) => React.ReactNode;
}

const TOOL_REGISTRY: DemoToolEntry[] = [
  {
    key: "invoice-extraction",
    label: (
      <Space size={6}>
        <FileSearchOutlined />
        <span>Invoice Extraction Studio</span>
      </Space>
    ),
    render: (themeMode, onEvent) => (
      <InvoiceExtractionStudio themeMode={themeMode} embedded={false} onEvent={onEvent} />
    ),
  },
  {
    key: "portfolio-tools",
    label: (
      <Space size={6}>
        <ToolOutlined />
        <span>More Tools</span>
      </Space>
    ),
    render: () => (
      <div className="flex items-center justify-center h-full p-8">
        <Empty
          description={
            <div className="flex flex-col gap-1 max-w-md">
              <Typography.Text strong>Multi-Tool Portfolio Slot</Typography.Text>
              <Typography.Text type="secondary">
                This workspace is structured so Invoice Extraction runs cleanly as a single tab alongside additional
                portfolio demos, or embeds directly into a React + Three.js (R3F) + Rapier portfolio via{" "}
                <code>src/embed.ts</code> or <code>?embed=1&amp;theme=dark</code>.
              </Typography.Text>
            </div>
          }
        />
      </div>
    ),
  },
];

const ShellInner: React.FC<{
  themeMode: "light" | "dark";
  setThemeMode: (mode: "light" | "dark") => void;
}> = ({ themeMode, setThemeMode }) => {
  const { token } = theme.useToken();
  const [activeTab, setActiveTab] = useState<string>(TOOL_REGISTRY[0].key);
  const [aboutOpen, setAboutOpen] = useState(false);

  return (
    <div
      className="flex flex-col w-full h-full overflow-hidden"
      style={{ background: token.colorBgLayout, color: token.colorText }}
    >
      <div
        className="flex items-center justify-between px-4"
        style={{
          background: token.colorBgContainer,
          borderBottom: `1px solid ${token.colorBorderSecondary}`,
          minHeight: 48,
        }}
      >
        <div className="flex items-center gap-4 min-w-0">
          <Space size={8}>
            <Typography.Text strong style={{ fontSize: 15 }}>
              Interactive Demos
            </Typography.Text>
            <Tag color="blue">Stateless</Tag>
          </Space>
          <Tabs
            activeKey={activeTab}
            onChange={setActiveTab}
            size="small"
            tabBarStyle={{ marginBottom: 0 }}
            items={TOOL_REGISTRY.map((t) => ({ key: t.key, label: t.label }))}
          />
        </div>
        <Space size={8}>
          <Segmented<"light" | "dark">
            size="small"
            value={themeMode}
            onChange={setThemeMode}
            options={[
              { value: "light", label: "Light" },
              { value: "dark", label: <span><BulbOutlined /> Dark</span> },
            ]}
          />
          <Button size="small" icon={<InfoCircleOutlined />} onClick={() => setAboutOpen(true)}>
            Architecture
          </Button>
        </Space>
      </div>

      <div className="flex-1 min-h-0 overflow-hidden">
        {TOOL_REGISTRY.find((t) => t.key === activeTab)?.render(themeMode)}
      </div>

      <Drawer
        title="Standalone Demo & Portfolio Integration"
        open={aboutOpen}
        onClose={() => setAboutOpen(false)}
        width={480}
      >
        <div className="flex flex-col gap-4">
          <Typography.Paragraph>
            This miniature demo extracts the core geometric table detector, column-to-field grader, PDF boundary overlay
            engine, and 6-strategy tax reconciler from a larger multi-service invoice pipeline into a single stateless
            experience.
          </Typography.Paragraph>
          <Descriptions
            size="small"
            bordered
            column={1}
            items={[
              { key: "storage", label: "Data Retention", children: "None — PDFs live only in browser memory and a 5-min bounded server cache." },
              { key: "templates", label: "Saved Templates", children: "Excluded — 100% zero-shot auto-detection & mapping with confidence breakdowns." },
              { key: "pdf", label: "PDF Engine", children: "PdfOxide native reader (plug-in boundary) + PDF.js v6 bottom-left viewport overlay." },
              { key: "embed", label: "Embed Mode", children: "Append ?embed=1&theme=dark for iframe embedding, or lazy-import <InvoiceExtractionStudio /> from src/embed.ts." },
            ]}
          />
        </div>
      </Drawer>
    </div>
  );
};

export const DemoShell: React.FC = () => {
  const [themeMode, setThemeMode] = useState<"light" | "dark">("dark");
  return (
    <StyleProvider layer>
      <ConfigProvider
        theme={{
          algorithm: themeMode === "dark" ? theme.darkAlgorithm : theme.defaultAlgorithm,
          token: { borderRadius: 6 },
        }}
      >
        <ShellInner themeMode={themeMode} setThemeMode={setThemeMode} />
      </ConfigProvider>
    </StyleProvider>
  );
};

export default DemoShell;
