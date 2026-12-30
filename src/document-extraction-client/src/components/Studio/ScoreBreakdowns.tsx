import React from "react";
import { Popover, Table, Tag, Typography } from "antd";
import { InfoCircleOutlined } from "@ant-design/icons";
import type { ConfidenceBreakdown, ExtractionScore } from "../../types/demo";

const pct = (v: number) => `${Math.round(v * 100)}%`;
const valueTag = (v: number) => (
  <Tag color={v >= 1 ? "green" : v <= 0 ? "red" : v === 0.5 ? "default" : "gold"}>{pct(v)}</Tag>
);

export const ScoreBreakdownTable: React.FC<{ score: ExtractionScore }> = ({ score }) => {
  const checks = score.checks ?? [];
  const totalWeight = checks.reduce((n, c) => n + c.weight, 0);
  return (
    <div style={{ maxWidth: 620 }}>
      <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>
        Score = Σ (weight × value) ÷ {totalWeight.toFixed(2)}. Each check scores 0–100% (50% when the page gives nothing
        to compare against). Weight 0 checks are diagnostic only.
      </Typography.Paragraph>
      <Table
        size="small"
        pagination={false}
        rowKey="check"
        dataSource={checks}
        columns={[
          { title: "Check", dataIndex: "check", key: "check", width: 145 },
          { title: "Value", dataIndex: "value", key: "value", width: 70, render: valueTag },
          {
            title: "Weight",
            dataIndex: "weight",
            key: "weight",
            width: 65,
            render: (w: number) => (w === 0 ? <Typography.Text type="secondary">0</Typography.Text> : w.toFixed(2)),
          },
          { title: "Adds", dataIndex: "contribution", key: "contribution", width: 60, render: (v: number) => v.toFixed(3) },
          { title: "Comparison", dataIndex: "detail", key: "detail", render: (v: string) => <span style={{ fontSize: 12 }}>{v}</span> },
        ]}
        summary={() => (
          <Table.Summary.Row>
            <Table.Summary.Cell index={0} colSpan={3}>
              <Typography.Text strong>Extraction Score</Typography.Text>
            </Table.Summary.Cell>
            <Table.Summary.Cell index={1}>
              <Typography.Text strong>{score.score.toFixed(3)}</Typography.Text>
            </Table.Summary.Cell>
            <Table.Summary.Cell index={2} />
          </Table.Summary.Row>
        )}
      />
      {score.notes.length > 0 && (
        <ul className="text-xs mt-2 pl-4 list-disc">
          {score.notes.map((n, i) => (
            <li key={i}>{n}</li>
          ))}
        </ul>
      )}
    </div>
  );
};

export const ScoreCell: React.FC<{ score: ExtractionScore }> = ({ score }) => {
  const tag = (
    <Tag
      color={!score.usable ? "default" : score.score >= 0.95 ? "green" : score.score >= 0.8 ? "gold" : "red"}
      style={{ cursor: "pointer" }}
    >
      {score.usable ? score.score.toFixed(2) : "unusable"} <InfoCircleOutlined />
    </Tag>
  );
  return (
    <Popover
      trigger="click"
      title="Extraction Score Breakdown"
      content={
        score.usable && (score.checks?.length ?? 0) > 0 ? (
          <ScoreBreakdownTable score={score} />
        ) : (
          <span>{score.notes.join(" ") || "Not scored."}</span>
        )
      }
    >
      {tag}
    </Popover>
  );
};

export const ConfidenceBreakdownTable: React.FC<{ breakdown: ConfidenceBreakdown }> = ({ breakdown }) => (
  <div style={{ maxWidth: 580 }}>
    <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>
      {breakdown.formula}
    </Typography.Paragraph>
    <Table
      size="small"
      pagination={false}
      rowKey="part"
      dataSource={breakdown.parts}
      columns={[
        { title: "Component", dataIndex: "part", key: "part", width: 95 },
        { title: "Value", dataIndex: "value", key: "value", width: 70, render: valueTag },
        { title: "Weight", dataIndex: "weight", key: "weight", width: 65, render: (w: number) => w.toFixed(1) },
        { title: "Points", dataIndex: "points", key: "points", width: 65, render: (v: number) => v.toFixed(3) },
        { title: "Figures", dataIndex: "detail", key: "detail", render: (v: string) => <span style={{ fontSize: 12 }}>{v}</span> },
      ]}
      summary={() => (
        <Table.Summary.Row>
          <Table.Summary.Cell index={0} colSpan={3}>
            <Typography.Text strong>Reconciliation Confidence</Typography.Text>
          </Table.Summary.Cell>
          <Table.Summary.Cell index={1}>
            <Typography.Text strong>{breakdown.confidence.toFixed(2)}</Typography.Text>
          </Table.Summary.Cell>
          <Table.Summary.Cell index={2} />
        </Table.Summary.Row>
      )}
    />
  </div>
);

export const ConfidenceCell: React.FC<{ value: number; breakdown?: ConfidenceBreakdown | null }> = ({
  value,
  breakdown,
}) =>
  breakdown ? (
    <Popover trigger="click" title="Confidence Breakdown" content={<ConfidenceBreakdownTable breakdown={breakdown} />}>
      <Typography.Link>
        {value.toFixed(2)} <InfoCircleOutlined />
      </Typography.Link>
    </Popover>
  ) : (
    <>{value.toFixed(2)}</>
  );
