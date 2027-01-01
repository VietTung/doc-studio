import React, { useState } from "react";
import { Alert, Button, Card, Descriptions, Empty, Segmented, Space, Spin, Table, Tabs, Tag, Typography, theme } from "antd";
import type { TableProps } from "antd";
import {
  CheckCircleTwoTone,
  CloseCircleTwoTone,
  ExclamationCircleTwoTone,
  MinusCircleOutlined,
} from "@ant-design/icons";
import { useDemoStore } from "../../stores/useDemoStore";
import AutoDetectionPanel from "../AutoDetect/AutoDetectionPanel";
import { runAutoDetect, runAutoExtract } from "./actions";
import { fieldRows, isInvoiceLike, lineFieldRows, selectedDocument, selectedRun, type CheckState, type FieldRow, type LineFieldRow } from "./derive";
import { DecisionPanel, StatementPanel } from "./DocumentDetails";
import ReconciliationPanel from "./ReconciliationPanel";
import { ScoreCell } from "./ScoreBreakdowns";
import { InvoiceResult, prettyJson } from "./shared";
import { useStudioRuntime } from "./StudioContext";

const CHECK_ICON: Record<CheckState, React.ReactNode> = {
  pass: <CheckCircleTwoTone twoToneColor="#52c41a" />,
  fail: <CloseCircleTwoTone twoToneColor="#ff4d4f" />,
  partial: <ExclamationCircleTwoTone twoToneColor="#faad14" />,
  na: <MinusCircleOutlined style={{ color: "#8c8c8c" }} />,
};

const fieldColumns = (withProcessed: boolean): TableProps<FieldRow>["columns"] => [
  { title: "Field", dataIndex: "field", key: "field", width: 120 },
  { title: "Extracted", dataIndex: "extracted", key: "extracted" },
  ...(withProcessed ? [{ title: "Reconciled", dataIndex: "processed", key: "processed" }] : []),
  {
    title: "Check",
    key: "check",
    width: 230,
    render: (_: unknown, r: FieldRow) => (
      <Space size={6}>
        {CHECK_ICON[r.check]}
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {r.note}
        </Typography.Text>
      </Space>
    ),
  },
];

const lineFieldColumns: TableProps<LineFieldRow>["columns"] = [
  { title: "Line-Item Field", dataIndex: "field", key: "field", width: 140 },
  { title: "PDF Header", dataIndex: "keyword", key: "keyword", render: (v: string) => v || "-" },
  { title: "Coverage", dataIndex: "values", key: "values", width: 85 },
  {
    title: "Status",
    key: "check",
    width: 220,
    render: (_: unknown, r: LineFieldRow) => (
      <Space size={6}>
        {CHECK_ICON[r.check]}
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {r.note}
        </Typography.Text>
      </Space>
    ),
  },
];

const RegionSliceCard: React.FC = () => {
  const regionInspect = useDemoStore((s) => s.regionInspect);
  if (!regionInspect) return null;
  const { region, pageIndex, sectionType, busy, result, error } = regionInspect;
  return (
    <Card size="small" title={`Live Drawn Region · Page ${pageIndex + 1} (${sectionType.replace(/^Section/, "")})`}>
      <Spin spinning={busy}>
        {error ? (
          <Alert type="error" showIcon message={error} />
        ) : (
          <Descriptions
            size="small"
            bordered
            column={{ xs: 1, sm: 2 }}
            items={[
              {
                key: "coords",
                label: "PDF Points (bottom-left)",
                span: 2,
                children: `x=${region.x.toFixed(1)}, y=${region.y.toFixed(1)}, w=${region.width.toFixed(1)}, h=${region.height.toFixed(1)}`,
              },
              { key: "kw", label: "Sliced Keyword", children: result?.keywords || <Typography.Text type="secondary">-</Typography.Text> },
              { key: "val", label: "Sliced Value", children: result?.value ? <Tag color="blue">{result.value}</Tag> : "-" },
              { key: "raw", label: "Raw Region Text", span: 2, children: result?.text || "-" },
            ]}
          />
        )}
      </Spin>
    </Card>
  );
};

const JsonTab: React.FC = () => {
  const { token } = theme.useToken();
  const d = useDemoStore((s) => s.detection);
  const x = useDemoStore((s) => s.extraction);
  const r = useDemoStore((s) => s.reconciliation);
  const documents = useDemoStore((s) => s.documents);
  const doc = selectedDocument(documents);

  const options = [
    ...(d.detection ? [{ value: "detection", label: "Detection", json: JSON.stringify(d.detection) }] : []),
    ...(d.template ? [{ value: "template", label: "Generated Template", json: JSON.stringify(d.template) }] : []),
    ...(x.json.trim() ? [{ value: "extraction", label: "Extraction Envelope", json: x.json }] : []),
    ...(r.result ? [{ value: "reconciliation", label: "Reconciliation", json: JSON.stringify(r.result) }] : []),
    ...(doc ? [{ value: "document", label: "Document", json: JSON.stringify(doc.result) }] : []),
    ...(documents.bundle ? [{ value: "bundle", label: "Whole File", json: JSON.stringify(documents.bundle) }] : []),
  ];

  const [which, setWhich] = useState(options[0]?.value ?? "detection");
  const shown = options.find((o) => o.value === which) ?? options[0];

  if (!shown) return <Empty className="p-6" description="Run detection or extraction to inspect raw JSON outputs" />;
  return (
    <div className="flex flex-col gap-2">
      <Segmented
        size="small"
        value={shown.value}
        onChange={(v) => setWhich(String(v))}
        options={options.map((o) => ({ value: o.value, label: o.label }))}
      />
      <pre
        className="invoice-demo-code text-xs p-3 rounded overflow-auto m-0"
        style={{ maxHeight: "56vh", background: token.colorFillAlter, color: token.colorText }}
      >
        {prettyJson(shown.json)}
      </pre>
    </div>
  );
};

const InsightPanel: React.FC = () => {
  const { api, emitEvent } = useStudioRuntime();
  const pdf = useDemoStore((s) => s.pdf);
  const stage = useDemoStore((s) => s.stage);
  const d = useDemoStore((s) => s.detection);
  const x = useDemoStore((s) => s.extraction);
  const r = useDemoStore((s) => s.reconciliation);
  const doc = selectedDocument(useDemoStore((s) => s.documents));

  const [manualTab, setManualTab] = useState<{ stage: string; tab: string }>({ stage, tab: "boundaries" });
  const defaultTabForStage = stage === "reconciliation" ? "reconcile" : "boundaries";
  const activeTab = manualTab.stage === stage ? manualTab.tab : defaultTabForStage;
  const setTab = (tab: string) => setManualTab({ stage, tab });

  const activeDetection = x.response?.detection ?? d.detection;
  const run = selectedRun(r);
  const extractedInvoice = x.response?.invoices?.[0] ?? null;
  const processedInvoice = run?.run.invoice ?? null;

  const summaryRows = fieldRows(activeDetection, extractedInvoice, processedInvoice);
  const columnRows = lineFieldRows(activeDetection, extractedInvoice);

  const decisionTab = doc && { key: "decision", label: "Decision", children: <DecisionPanel doc={doc} /> };
  const jsonTab = {
    key: "json",
    label: "JSON",
    children: (
      <div className="pb-4">
        <JsonTab />
      </div>
    ),
  };

  // A statement, a scan or other pages: nothing to map or to tax.
  if (doc && !isInvoiceLike(doc)) {
    const document = doc.result.document;
    const items = [
      ...(document?.type === "statement"
        ? [{ key: "statement", label: "Statement", children: <StatementPanel statement={document} check={doc.result.statement} /> }]
        : []),
      decisionTab!,
      jsonTab,
    ];
    return (
      <Tabs
        className="px-3 h-full"
        activeKey={items.some((i) => i.key === activeTab) ? activeTab : items[0].key}
        onChange={setTab}
        items={items}
      />
    );
  }

  return (
    <Tabs
      className="px-3 h-full"
      activeKey={activeTab === "statement" || (activeTab === "decision" && !doc) ? defaultTabForStage : activeTab}
      onChange={setTab}
      items={[
        {
          key: "boundaries",
          label: "Mapping & Boundaries",
          children: (
            <div className="flex flex-col gap-3 pb-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <Space wrap>
                  <Button
                    size="small"
                    disabled={!pdf || d.busy || x.busy}
                    loading={d.busy}
                    onClick={() => runAutoDetect(api, emitEvent)}
                  >
                    Auto-Detect Only
                  </Button>
                  <Button
                    size="small"
                    type="primary"
                    disabled={!pdf || d.busy || x.busy}
                    loading={x.busy}
                    onClick={() => runAutoExtract(api, emitEvent)}
                  >
                    Auto-Extract
                  </Button>
                  {x.response?.extractionScore && (
                    <Space size={4}>
                      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                        Score:
                      </Typography.Text>
                      <ScoreCell score={x.response.extractionScore} />
                    </Space>
                  )}
                </Space>
              </div>

              {x.error && <Alert type="error" showIcon message="Extraction error" description={x.error} />}
              <RegionSliceCard />

              <Spin spinning={d.busy || x.busy}>
                <AutoDetectionPanel
                  detection={activeDetection}
                  source={x.response?.source}
                  info={x.response?.info}
                  engineLineCount={x.response?.engineLineCount}
                  detectorLineCount={x.response?.detectorLineCount}
                />
              </Spin>

              {extractedInvoice && (
                <Card size="small" title="Extracted Invoice Preview (Pre-Reconciliation)">
                  <InvoiceResult invoice={extractedInvoice} />
                </Card>
              )}
            </div>
          ),
        },
        {
          key: "reconcile",
          label: "Tax Reconciliation",
          children: (
            <div className="pb-4">
              <ReconciliationPanel />
            </div>
          ),
        },
        {
          key: "checks",
          label: "Fields & Checks",
          children:
            extractedInvoice || processedInvoice ? (
              <div className="flex flex-col gap-3 pb-4">
                <Table<FieldRow>
                  size="small"
                  bordered
                  rowKey="field"
                  pagination={false}
                  scroll={{ x: "max-content" }}
                  columns={fieldColumns(!!processedInvoice)}
                  dataSource={summaryRows}
                />
                {columnRows.length > 0 && (
                  <>
                    <Typography.Text strong>Line-Item Column Coverage</Typography.Text>
                    <Table<LineFieldRow>
                      size="small"
                      bordered
                      rowKey="field"
                      pagination={false}
                      scroll={{ x: "max-content" }}
                      columns={lineFieldColumns}
                      dataSource={columnRows}
                    />
                  </>
                )}
              </div>
            ) : (
              <Empty className="p-6" description="Extract an invoice first to compare detected vs reconciled fields" />
            ),
        },
        ...(decisionTab ? [decisionTab] : []),
        jsonTab,
      ]}
    />
  );
};

export default InsightPanel;
