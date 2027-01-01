import React, { useEffect, useState } from "react";
import { Alert, Button, Card, Collapse, Empty, Input, Segmented, Select, Space, Spin, Switch, Table, Tabs, Tag, Typography, theme } from "antd";
import type { TableProps } from "antd";
import { DeleteOutlined, PlusOutlined } from "@ant-design/icons";
import { useDemoStore, type ScenarioDraft } from "../../stores/useDemoStore";
import type { DemoAttempt, DemoParameterDescriptor, DemoRunResult } from "../../types/demo";
import { canReconcile, runReconcile } from "./actions";
import { ConfidenceCell } from "./ScoreBreakdowns";
import { InvoiceResult, StatusTag } from "./shared";
import { useStudioRuntime } from "./StudioContext";

const AUTO_CORE_LOGICS = [
  "TaxExclusive",
  "TaxInclusive",
  "TaxExclusiveCalculateQuantity",
  "TaxInclusiveCalculateQuantity",
  "TaxExclusiveCalculateUnitPrice",
  "TaxInclusiveCalculateUnitPrice",
];

const SCENARIO_HEX: Record<string, string> = {
  blue: "#1677ff",
  green: "#52c41a",
  orange: "#fa8c16",
  purple: "#722ed1",
  magenta: "#eb2f96",
  cyan: "#13c2c2",
  gold: "#faad14",
  volcano: "#fa541c",
};

const attemptColumns: TableProps<DemoAttempt>["columns"] = [
  { title: "", key: "sel", width: 68, render: (_, a) => (a.selected ? <Tag color="green">winner</Tag> : null) },
  { title: "Core Strategy", dataIndex: "coreLogic", key: "core" },
  {
    title: "Balanced",
    key: "ok",
    width: 110,
    render: (_, a) => <Tag color={a.succeeded ? "green" : "red"}>{a.succeeded ? "≤ $1.00" : "No"}</Tag>,
  },
  {
    title: "Rounding",
    dataIndex: "roundingAmount",
    key: "round",
    width: 85,
    render: (v: number) => (Math.abs(v) >= 999999 ? "-" : v.toFixed(2)),
  },
  { title: "Lines", dataIndex: "lineItemCount", key: "lines", width: 60 },
  {
    title: "Confidence",
    dataIndex: "confidence",
    key: "conf",
    width: 105,
    render: (v: number, a) => <ConfidenceCell value={v} breakdown={a.confidenceBreakdown} />,
  },
  {
    title: "Status",
    dataIndex: "processStatus",
    key: "status",
    render: (v: string) => <StatusTag status={v} />,
  },
];

const ScenarioCard: React.FC<{ scenario: ScenarioDraft; logics: string[] }> = ({ scenario, logics }) => {
  const { api } = useStudioRuntime();
  const update = useDemoStore((s) => s.updateScenario);
  const remove = useDemoStore((s) => s.removeScenario);
  const [params, setParams] = useState<DemoParameterDescriptor[]>([]);
  const [values, setValues] = useState<Record<string, unknown>>({});

  useEffect(() => {
    setParams([]);
    setValues({});
    if (!scenario.coreLogic) return;
    let cancelled = false;
    api
      .getCoreLogicParameters(scenario.coreLogic)
      .then((list) => {
        if (!cancelled) setParams(list.filter((p) => p.nested.length === 0).slice(0, 10));
      })
      .catch(() => {
        if (!cancelled) setParams([]);
      });
    return () => {
      cancelled = true;
    };
  }, [api, scenario.coreLogic]);

  const setParamValue = (name: string, val: unknown) => {
    const next = { ...values };
    if (val === "" || val === null || val === undefined) delete next[name];
    else next[name] = val;
    setValues(next);
    update(scenario.id, { parameters: Object.keys(next).length > 0 ? JSON.stringify(next) : null });
  };

  return (
    <Card
      size="small"
      style={{ borderLeft: `4px solid ${SCENARIO_HEX[scenario.color] ?? "#1677ff"}` }}
      title={
        <Space>
          <Tag color={scenario.color}>{scenario.label}</Tag>
          <Input
            size="small"
            style={{ width: 170 }}
            value={scenario.label}
            onChange={(e) => update(scenario.id, { label: e.target.value })}
          />
        </Space>
      }
      extra={<Button size="small" type="text" danger icon={<DeleteOutlined />} onClick={() => remove(scenario.id)} />}
    >
      <Select
        className="w-full"
        size="small"
        placeholder="Select core reconciliation strategy"
        showSearch
        value={scenario.coreLogic ?? undefined}
        options={logics.map((l) => ({ value: l, label: l }))}
        onChange={(coreLogic) => update(scenario.id, { coreLogic, parameters: null })}
      />
      {params.length > 0 && (
        <Collapse
          size="small"
          className="mt-2"
          items={[
            {
              key: "params",
              label: `Optional overrides (${Object.keys(values).length} active)`,
              children: (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                  {params.map((p) => {
                    const isBool = p.dataType.toLowerCase() === "bool" || p.dataType.toLowerCase() === "boolean";
                    return (
                      <div key={p.parameterName} className="flex flex-col gap-0.5">
                        <Typography.Text style={{ fontSize: 11 }} title={p.description ?? undefined}>
                          {p.parameterName}
                        </Typography.Text>
                        {isBool ? (
                          <Switch
                            size="small"
                            style={{ width: 32 }}
                            checked={Boolean(values[p.parameterName])}
                            onChange={(checked) => setParamValue(p.parameterName, checked ? "TRUE" : undefined)}
                          />
                        ) : (
                          <Input
                            size="small"
                            placeholder={p.defaultValue ?? ""}
                            value={String(values[p.parameterName] ?? "")}
                            onChange={(e) => setParamValue(p.parameterName, e.target.value)}
                          />
                        )}
                      </div>
                    );
                  })}
                </div>
              ),
            },
          ]}
        />
      )}
    </Card>
  );
};

const RunResult: React.FC<{ run: DemoRunResult }> = ({ run }) => {
  const { token } = theme.useToken();
  const chosen = run.attempts.find((a) => a.selected);
  return (
    <div className="flex flex-col gap-3">
      {run.stop !== "None" && <Alert type="warning" showIcon message={`Stopped: ${run.stop}`} />}
      {run.selectedCoreLogic && (
        <Space wrap>
          <Typography.Text>
            Selected strategy: <Tag color="green">{run.selectedCoreLogic}</Tag>
          </Typography.Text>
          {chosen && (
            <Typography.Text>
              Confidence: <ConfidenceCell value={chosen.confidence} breakdown={chosen.confidenceBreakdown} />
            </Typography.Text>
          )}
        </Space>
      )}
      <InvoiceResult invoice={run.invoice} />
      <Table<DemoAttempt>
        size="small"
        bordered
        scroll={{ x: "max-content" }}
        rowKey={(a, i) => `${a.source}-${a.coreLogic}-${i}`}
        columns={attemptColumns}
        dataSource={run.attempts}
        pagination={false}
        title={() => <Typography.Text strong>Tax strategies evaluated ({run.attempts.length})</Typography.Text>}
        expandable={{
          expandedRowRender: (a) => (
            <pre
              className="invoice-demo-code text-xs whitespace-pre-wrap p-2 rounded m-0"
              style={{ background: token.colorFillAlter }}
            >
              {a.log}
            </pre>
          ),
        }}
      />
      <Collapse
        size="small"
        items={[
          {
            key: "memo",
            label: "Full reconciliation trace (Memo)",
            children: (
              <pre
                className="invoice-demo-code text-xs whitespace-pre-wrap m-0"
                style={{ maxHeight: "42vh", overflow: "auto" }}
              >
                {run.log}
              </pre>
            ),
          },
        ]}
      />
    </div>
  );
};

const ReconciliationPanel: React.FC = () => {
  const { api, emitEvent } = useStudioRuntime();
  const json = useDemoStore((s) => s.extraction.json);
  const r = useDemoStore((s) => s.reconciliation);
  const patch = useDemoStore((s) => s.patchReconciliation);
  const addScenario = useDemoStore((s) => s.addScenario);
  const setStage = useDemoStore((s) => s.setStage);
  const [logics, setLogics] = useState<string[]>(AUTO_CORE_LOGICS);

  useEffect(() => {
    let cancelled = false;
    api
      .getCoreLogics()
      .then((list) => {
        if (!cancelled && list.length > 0) setLogics(list);
      })
      .catch(() => {
        /* fallback to default 6 */
      });
    return () => {
      cancelled = true;
    };
  }, [api]);

  const ready = canReconcile();
  const colorOf = (run: DemoRunResult) => r.scenarios.find((s) => s.id === run.scenarioId)?.color ?? "blue";

  if (!json.trim()) {
    return (
      <Empty className="p-6" description="Extract a PDF first to run tax reconciliation">
        <Button onClick={() => setStage("extraction")}>Go to Extraction</Button>
      </Empty>
    );
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Space wrap>
          <Typography.Text strong>Strategy Mode</Typography.Text>
          <Segmented<"auto" | "scenarios">
            size="small"
            value={r.mode}
            onChange={(mode) => patch({ mode })}
            options={[
              { label: "Auto", value: "auto" },
              { label: "Custom Scenarios", value: "scenarios" },
            ]}
          />
        </Space>
        <Button
          size="small"
          type="primary"
          loading={r.busy}
          disabled={!ready}
          onClick={() => runReconcile(api, emitEvent)}
        >
          Reconcile
        </Button>
      </div>

      {r.mode === "auto" && (
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          Evaluates the 6 generic strategies ({AUTO_CORE_LOGICS.join(", ")}), and TaxByRate first where a country has several rates, selects the one that agrees best with the printed
          figures among those balancing within $1.00 (or the smallest rounding), and discloses the exact 40/40/20 confidence breakdown.
        </Typography.Text>
      )}

      {r.mode === "scenarios" && (
        <div className="flex flex-col gap-2">
          {r.scenarios.map((s) => (
            <ScenarioCard key={s.id} scenario={s} logics={logics} />
          ))}
          <div>
            <Button size="small" icon={<PlusOutlined />} onClick={addScenario}>
              Add scenario
            </Button>
          </div>
        </div>
      )}

      {r.error && <Alert type="error" showIcon message="Reconciliation failed" description={r.error} />}
      {r.result && r.resultInput !== json && (
        <Alert type="info" showIcon message="Extraction JSON changed since this reconciliation run. Click Reconcile to refresh." />
      )}

      <Spin spinning={r.busy}>
        {r.result?.invoices.map((inv) => (
          <div key={inv.index} className="flex flex-col gap-2">
            {r.result!.invoices.length > 1 && <Typography.Title level={5}>Invoice {inv.index + 1}</Typography.Title>}
            <Tabs
              size="small"
              activeKey={inv.runs.some((run) => `${inv.index}:${run.scenarioId}` === r.selectedRun) ? r.selectedRun! : undefined}
              onChange={(key) => patch({ selectedRun: key })}
              items={inv.runs.map((run) => ({
                key: `${inv.index}:${run.scenarioId}`,
                label: (
                  <Space size={4}>
                    <Tag color={colorOf(run)}>{run.label ?? run.scenarioId}</Tag>
                    {run.selectedCoreLogic && <span className="text-xs">{run.selectedCoreLogic}</span>}
                    <StatusTag status={run.invoice?.processStatus} />
                  </Space>
                ),
                children: <RunResult run={run} />,
              }))}
            />
          </div>
        ))}
      </Spin>
    </div>
  );
};

export default ReconciliationPanel;
