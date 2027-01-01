import React, { useState } from "react";
import { Alert, Button, Card, Descriptions, Empty, Modal, Space, Tag, Tooltip, Typography, theme } from "antd";
import { DownloadOutlined, ExpandOutlined, RedoOutlined } from "@ant-design/icons";
import { useDemoStore, type DemoStage } from "../../stores/useDemoStore";
import { canReconcile, downloadJson, runAutoExtract, runFullPipeline, runReconcile } from "./actions";
import { isInvoiceLike, selectedDocument, stageSummaries, type StageStatus, type StageSummary } from "./derive";
import { prettyJson } from "./shared";
import { useStudioRuntime } from "./StudioContext";

const STATUS_TAG: Record<StageStatus, { color: string; text: string }> = {
  wait: { color: "default", text: "Idle" },
  running: { color: "processing", text: "Running" },
  done: { color: "success", text: "Done" },
  error: { color: "error", text: "Failed" },
  stale: { color: "warning", text: "Stale" },
};

const useStageOutput = (stage: DemoStage): { json: string | null; fileSuffix: string } => {
  const pdf = useDemoStore((s) => s.pdf);
  const d = useDemoStore((s) => s.detection);
  const x = useDemoStore((s) => s.extraction);
  const r = useDemoStore((s) => s.reconciliation);
  const doc = selectedDocument(useDemoStore((s) => s.documents));
  if (stage === "pdf") {
    return {
      json: pdf ? JSON.stringify({ name: pdf.name, sizeBytes: pdf.sizeBytes, pages: pdf.pages, abns: d.abns }) : null,
      fileSuffix: "pdf",
    };
  }
  if (doc && !isInvoiceLike(doc)) {
    return stage === "extraction"
      ? { json: doc.result.document ? JSON.stringify(doc.result.document) : null, fileSuffix: "extraction" }
      : { json: doc.result.statement ? JSON.stringify(doc.result.statement) : null, fileSuffix: "balance-check" };
  }
  if (stage === "extraction") {
    return {
      json: x.json.trim() ? x.json : d.detection ? JSON.stringify(d.detection) : null,
      fileSuffix: "extraction",
    };
  }
  return {
    json: r.result ? JSON.stringify(r.result) : null,
    fileSuffix: "reconciliation",
  };
};

const StageInspector: React.FC<{ summary: StageSummary | null; compact?: boolean; onClose: () => void }> = ({
  summary,
  compact = false,
  onClose,
}) => {
  const { token } = theme.useToken();
  const { api, emitEvent } = useStudioRuntime();
  const stage = summary?.stage ?? "pdf";
  const output = useStageOutput(stage);
  const pdf = useDemoStore((s) => s.pdf);
  const x = useDemoStore((s) => s.extraction);
  const r = useDemoStore((s) => s.reconciliation);
  const documents = useDemoStore((s) => s.documents);
  const fromBundle = !isInvoiceLike(selectedDocument(documents));

  const rerun =
    fromBundle && stage !== "pdf"
      ? () => runFullPipeline(api, emitEvent)
      : stage === "extraction"
      ? () => runAutoExtract(api, emitEvent)
      : stage === "reconciliation"
        ? () => runReconcile(api, emitEvent)
        : null;
  const rerunDisabled =
    documents.busy || (fromBundle ? !pdf : stage === "extraction" ? !pdf || x.busy : stage === "reconciliation" ? !canReconcile() || r.busy : true);
  const error = stage === "extraction" ? x.error : stage === "reconciliation" ? r.error : null;

  return (
    <Modal
      open={summary !== null}
      onCancel={onClose}
      width={compact ? "96vw" : "70vw"}
      destroyOnHidden
      title={summary ? `Stage 0${summary.index} · ${summary.title}` : ""}
      footer={
        <Space>
          {rerun && (
            <Button
              icon={<RedoOutlined />}
              onClick={rerun}
              loading={documents.busy || (stage === "extraction" ? x.busy : r.busy)}
              disabled={rerunDisabled}
            >
              Rerun
            </Button>
          )}
          <Button
            icon={<DownloadOutlined />}
            disabled={!output.json}
            onClick={() =>
              downloadJson(`${(pdf?.name ?? "demo").replace(/\.pdf$/i, "")}.${output.fileSuffix}.json`, output.json!)
            }
          >
            Download JSON
          </Button>
        </Space>
      }
    >
      {summary && (
        <div className="flex flex-col gap-3">
          <Typography.Text type="secondary">{summary.caption}</Typography.Text>
          {error && <Alert type="error" showIcon message={error} />}
          <Descriptions
            size="small"
            bordered
            column={2}
            items={[
              {
                key: "status",
                label: "Status",
                children: <Tag color={STATUS_TAG[summary.status].color}>{STATUS_TAG[summary.status].text}</Tag>,
              },
              {
                key: "time",
                label: "Elapsed",
                children: summary.elapsedMs ? `${summary.elapsedMs} ms` : "-",
              },
              ...summary.metrics.map((m, i) => ({ key: `m${i}`, label: m.label, children: m.value || "-" })),
            ]}
          />
          {output.json ? (
            <pre
              className="invoice-demo-code text-xs p-3 rounded overflow-auto"
              style={{ maxHeight: "48vh", background: token.colorFillAlter, color: token.colorText }}
            >
              {prettyJson(output.json)}
            </pre>
          ) : (
            <Empty description="No stage output yet" />
          )}
        </div>
      )}
    </Modal>
  );
};

const StageCards: React.FC<{ compact?: boolean }> = ({ compact = false }) => {
  const { token } = theme.useToken();
  const pdf = useDemoStore((s) => s.pdf);
  const d = useDemoStore((s) => s.detection);
  const x = useDemoStore((s) => s.extraction);
  const r = useDemoStore((s) => s.reconciliation);
  const stage = useDemoStore((s) => s.stage);
  const setStage = useDemoStore((s) => s.setStage);
  const [inspectStage, setInspectStage] = useState<DemoStage | null>(null);

  const documents = useDemoStore((s) => s.documents);
  const summaries = stageSummaries(pdf, d, x, r, documents);
  const toneColor = (tone?: string) =>
    tone === "good" ? token.colorSuccess : tone === "warn" ? token.colorWarning : tone === "bad" ? token.colorError : undefined;

  if (compact) {
    return (
      <>
        <div className="grid grid-cols-3 gap-1.5">
          {summaries.map((summary) => {
            const selected = stage === summary.stage;
            const tag = STATUS_TAG[summary.status];
            return (
              <button
                key={summary.stage}
                type="button"
                onClick={() => setStage(summary.stage)}
                className="flex flex-col items-start gap-0.5 rounded-md px-2 py-1.5 text-left cursor-pointer"
                style={{
                  background: token.colorBgContainer,
                  border: `1px solid ${selected ? token.colorPrimary : token.colorBorderSecondary}`,
                }}
              >
                <div className="flex w-full items-center justify-between gap-1">
                  <Typography.Text strong style={{ fontSize: 11 }}>
                    0{summary.index} {summary.stage === "pdf" ? "PDF" : summary.stage === "extraction" ? "Extract" : "Tax"}
                  </Typography.Text>
                  <Tag color={tag.color} style={{ marginInlineEnd: 0, fontSize: 10, lineHeight: "16px", padding: "0 4px" }}>
                    {tag.text}
                  </Tag>
                </div>
                <Typography.Text type="secondary" ellipsis style={{ fontSize: 10, maxWidth: "100%" }}>
                  {summary.elapsedMs ? `${summary.elapsedMs} ms` : summary.metrics[0]?.value ?? "Ready"}
                </Typography.Text>
              </button>
            );
          })}
        </div>
        <StageInspector
          compact
          summary={inspectStage ? summaries.find((s) => s.stage === inspectStage) ?? null : null}
          onClose={() => setInspectStage(null)}
        />
      </>
    );
  }

  return (
    <>
      <div className="flex flex-col md:flex-row items-stretch gap-2">
        {summaries.map((summary, i) => {
          const selected = stage === summary.stage;
          const tag = STATUS_TAG[summary.status];
          return (
            <React.Fragment key={summary.stage}>
              <div className="flex-1 min-w-0">
                <Card
                  size="small"
                  hoverable
                  onClick={() => setStage(summary.stage)}
                  className="h-full"
                  styles={{ body: { padding: "8px 12px" } }}
                  style={{
                    borderColor: selected ? token.colorPrimary : undefined,
                    boxShadow: selected ? `0 0 0 1px ${token.colorPrimary}` : undefined,
                  }}
                  title={
                    <Space size={6}>
                      <Typography.Text type="secondary" style={{ fontSize: 11 }}>
                        0{summary.index}
                      </Typography.Text>
                      <Typography.Text strong style={{ fontSize: 13 }}>
                        {summary.title}
                      </Typography.Text>
                    </Space>
                  }
                  extra={
                    <Space size={4}>
                      {summary.elapsedMs ? <Tag color="green">{summary.elapsedMs} ms</Tag> : null}
                      <Tag color={tag.color}>{tag.text}</Tag>
                      <Tooltip title="Inspect stage JSON">
                        <Button
                          size="small"
                          type="text"
                          icon={<ExpandOutlined />}
                          onClick={(e) => {
                            e.stopPropagation();
                            setInspectStage(summary.stage);
                          }}
                        />
                      </Tooltip>
                    </Space>
                  }
                >
                  <div className="flex flex-col gap-1">
                    {summary.metrics.length === 0 && (
                      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                        {summary.caption}
                      </Typography.Text>
                    )}
                    {summary.metrics.map((m, idx) => (
                      <div key={idx} className="flex justify-between gap-2" style={{ fontSize: 12 }}>
                        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                          {m.label}
                        </Typography.Text>
                        <Typography.Text
                          ellipsis
                          strong
                          style={{ fontSize: 12, maxWidth: "62%", color: toneColor(m.tone) }}
                          title={m.value}
                        >
                          {m.value}
                        </Typography.Text>
                      </div>
                    ))}
                  </div>
                </Card>
              </div>
              {i < summaries.length - 1 && (
                <div className="hidden md:flex flex-col items-center justify-center" style={{ width: 22 }}>
                  <div
                    className="rounded-full"
                    style={{
                      width: 8,
                      height: 8,
                      background: summary.status === "done" ? token.colorPrimary : token.colorBorder,
                    }}
                  />
                </div>
              )}
            </React.Fragment>
          );
        })}
      </div>
      <StageInspector
        summary={inspectStage ? summaries.find((s) => s.stage === inspectStage) ?? null : null}
        onClose={() => setInspectStage(null)}
      />
    </>
  );
};

export default StageCards;
