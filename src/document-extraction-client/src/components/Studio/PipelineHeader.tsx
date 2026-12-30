import React from "react";
import { Button, Card, Popconfirm, Select, Space, Statistic, Tag, Tooltip, Typography, theme } from "antd";
import { CaretRightOutlined, DownloadOutlined, FilePdfOutlined, ReloadOutlined } from "@ant-design/icons";
import { useDemoStore } from "../../stores/useDemoStore";
import { TAX_PRESETS } from "../../types/demo";
import { exportAllJson, runFullPipeline } from "./actions";
import { selectedRun, stageSummaries } from "./derive";
import { ScoreCell } from "./ScoreBreakdowns";
import { useStudioRuntime } from "./StudioContext";

const overallPill = (statuses: string[]): { color: string; text: string } => {
  if (statuses.includes("running")) return { color: "processing", text: "Running" };
  if (statuses.includes("error")) return { color: "error", text: "Attention" };
  if (statuses.includes("stale")) return { color: "warning", text: "Out of date" };
  if (statuses[2] === "done") return { color: "success", text: "Reconciled" };
  if (statuses[1] === "done") return { color: "cyan", text: "Extracted" };
  if (statuses[0] === "done") return { color: "default", text: "PDF Ready" };
  return { color: "default", text: "Awaiting PDF" };
};

const PipelineHeader: React.FC<{ compact?: boolean }> = ({ compact = false }) => {
  const { token } = theme.useToken();
  const { api, emitEvent } = useStudioRuntime();
  const pdf = useDemoStore((s) => s.pdf);
  const detection = useDemoStore((s) => s.detection);
  const extraction = useDemoStore((s) => s.extraction);
  const reconciliation = useDemoStore((s) => s.reconciliation);
  const taxPresetKey = useDemoStore((s) => s.taxPresetKey);
  const setTaxPresetKey = useDemoStore((s) => s.setTaxPresetKey);
  const reset = useDemoStore((s) => s.reset);

  const stages = stageSummaries(pdf, detection, extraction, reconciliation);
  const state = overallPill(stages.map((s) => s.status));
  const det = extraction.response?.detection ?? detection.detection;
  const score = extraction.response?.extractionScore ?? null;
  const run = selectedRun(reconciliation);
  const winner = run?.run.attempts.find((a) => a.selected);
  const busy = detection.busy || extraction.busy || reconciliation.busy;
  const totalMs = (extraction.elapsedMs ?? detection.elapsedMs ?? 0) + (reconciliation.elapsedMs ?? 0);

  if (compact) {
    return (
      <Card size="small" styles={{ body: { padding: "8px 10px" } }}>
        <div className="flex flex-col gap-2">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-1.5 min-w-0">
              <FilePdfOutlined style={{ fontSize: 15, color: token.colorPrimary, flexShrink: 0 }} />
              <Typography.Text strong ellipsis style={{ fontSize: 13 }}>
                {pdf?.name ?? "No PDF loaded"}
              </Typography.Text>
              <Tag color={state.color} style={{ marginInlineEnd: 0 }}>
                {state.text}
              </Tag>
            </div>
            <Space size={4}>
              <Button
                size="small"
                type="primary"
                icon={<CaretRightOutlined />}
                loading={busy}
                disabled={!pdf}
                onClick={() => runFullPipeline(api, emitEvent)}
              >
                Run
              </Button>
              <Popconfirm
                title="Clear current PDF and session output?"
                onConfirm={() => {
                  reset();
                  emitEvent({ type: "reset" });
                }}
              >
                <Button size="small" icon={<ReloadOutlined />} disabled={!pdf && !extraction.json} />
              </Popconfirm>
            </Space>
          </div>

          <div className="flex items-center justify-between gap-2 flex-wrap">
            <Select
              size="small"
              style={{ flex: 1, minWidth: 140 }}
              value={taxPresetKey}
              onChange={setTaxPresetKey}
              options={TAX_PRESETS.map((p) => ({ value: p.key, label: p.label }))}
            />
            <Button
              size="small"
              icon={<DownloadOutlined />}
              disabled={!pdf && !extraction.json}
              onClick={exportAllJson}
            >
              JSON
            </Button>
          </div>

          {(totalMs > 0 || det || winner) && (
            <div
              className="grid grid-cols-4 gap-1 rounded px-2 py-1 text-center"
              style={{ background: token.colorFillAlter, fontSize: 11 }}
            >
              <div>
                <div style={{ color: token.colorTextSecondary }}>Time</div>
                <strong>{totalMs ? `${(totalMs / 1000).toFixed(2)}s` : "-"}</strong>
              </div>
              <div>
                <div style={{ color: token.colorTextSecondary }}>Bounds</div>
                <strong
                  style={{
                    color:
                      det?.confidence === "High"
                        ? token.colorSuccess
                        : det?.confidence === "Medium"
                          ? token.colorWarning
                          : undefined,
                  }}
                >
                  {det ? det.confidence : "-"}
                </strong>
              </div>
              <div>
                <div style={{ color: token.colorTextSecondary }}>Round</div>
                <strong
                  style={{
                    color: run?.run.invoice
                      ? Math.abs(run.run.invoice.roundingAmount ?? 0) <= 1
                        ? token.colorSuccess
                        : token.colorError
                      : undefined,
                  }}
                >
                  {run?.run.invoice ? (run.run.invoice.roundingAmount ?? 0).toFixed(2) : "-"}
                </strong>
              </div>
              <div>
                <div style={{ color: token.colorTextSecondary }}>Conf</div>
                <strong
                  style={{
                    color: winner ? (winner.confidence >= 0.9 ? token.colorSuccess : token.colorWarning) : undefined,
                  }}
                >
                  {winner ? `${Math.round(winner.confidence * 100)}%` : "-"}
                </strong>
              </div>
            </div>
          )}
        </div>
      </Card>
    );
  }

  return (
    <Card size="small" styles={{ body: { padding: "10px 14px" } }}>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Space align="center" wrap>
          <div
            className="flex items-center justify-center rounded-md"
            style={{ width: 38, height: 38, background: token.colorFillSecondary }}
          >
            <FilePdfOutlined style={{ fontSize: 18, color: token.colorPrimary }} />
          </div>
          <div className="flex flex-col">
            <Space size={6} wrap>
              <Typography.Text strong style={{ fontSize: 15 }}>
                {pdf?.name ?? "No PDF loaded"}
              </Typography.Text>
              <Tag color={state.color}>{state.text}</Tag>
              {pdf?.pages && <Typography.Text type="secondary" style={{ fontSize: 12 }}>{pdf.pages} page(s)</Typography.Text>}
            </Space>
            <Space size={6} wrap style={{ marginTop: 2 }}>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                Ephemeral in-browser session · zero storage
              </Typography.Text>
              {score && <ScoreCell score={score} />}
            </Space>
          </div>
        </Space>

        <Space size="middle" wrap align="center">
          <Statistic
            title="Time"
            value={totalMs ? (totalMs / 1000).toFixed(2) : "-"}
            suffix={totalMs ? "s" : undefined}
            valueStyle={{ fontSize: 16 }}
          />
          <Statistic
            title="Boundaries"
            value={det ? det.confidence : "-"}
            valueStyle={{
              fontSize: 16,
              color:
                det?.confidence === "High"
                  ? token.colorSuccess
                  : det?.confidence === "Medium"
                    ? token.colorWarning
                    : undefined,
            }}
          />
          <Statistic
            title="Rounding"
            value={run?.run.invoice ? (run.run.invoice.roundingAmount ?? 0).toFixed(2) : "-"}
            valueStyle={{
              fontSize: 16,
              color: run?.run.invoice
                ? Math.abs(run.run.invoice.roundingAmount ?? 0) <= 1
                  ? token.colorSuccess
                  : token.colorError
                : undefined,
            }}
          />
          <Statistic
            title="Confidence"
            value={winner ? `${Math.round(winner.confidence * 100)}%` : "-"}
            valueStyle={{
              fontSize: 16,
              color: winner ? (winner.confidence >= 0.9 ? token.colorSuccess : token.colorWarning) : undefined,
            }}
          />
        </Space>

        <Space wrap>
          <Tooltip title="Tax region assumed when reconciling (no supplier DB in demo)">
            <Select
              size="small"
              style={{ width: 178 }}
              value={taxPresetKey}
              onChange={setTaxPresetKey}
              options={TAX_PRESETS.map((p) => ({ value: p.key, label: p.label }))}
            />
          </Tooltip>
          <Button
            size="small"
            type="primary"
            icon={<CaretRightOutlined />}
            loading={busy}
            disabled={!pdf}
            onClick={() => runFullPipeline(api, emitEvent)}
          >
            Run Pipeline
          </Button>
          <Tooltip title="Export detection, generated template, and reconciliation JSON">
            <Button
              size="small"
              icon={<DownloadOutlined />}
              disabled={!pdf && !extraction.json}
              onClick={exportAllJson}
            >
              Export
            </Button>
          </Tooltip>
          <Popconfirm
            title="Clear current PDF and session output?"
            onConfirm={() => {
              reset();
              emitEvent({ type: "reset" });
            }}
          >
            <Button size="small" icon={<ReloadOutlined />} disabled={!pdf && !extraction.json}>
              Reset
            </Button>
          </Popconfirm>
        </Space>
      </div>
    </Card>
  );
};

export default PipelineHeader;
