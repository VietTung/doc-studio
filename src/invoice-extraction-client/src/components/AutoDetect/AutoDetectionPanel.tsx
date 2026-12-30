import React from "react";
import { Alert, Descriptions, Empty, Table, Tag, Tooltip, Typography } from "antd";
import type { ColumnsType } from "antd/es/table";
import type {
  AutoDetectColumn,
  AutoDetectConfidence,
  AutoDetectDetection,
  AutoDetectOverlay,
  AutoExtractSource,
} from "../../types/demo";
import type { HighlightRegion } from "../PDFViewer/types";

export const AUTO_DETECT_COLORS: Record<AutoDetectOverlay["kind"], string> = {
  table: "#722ed1",
  column: "#fa8c16",
  header: "#13c2c2",
};

export const detectionToHighlights = (detection: AutoDetectDetection | null): HighlightRegion[] =>
  (detection?.overlays ?? []).map((o) => ({
    ...o.region,
    pageIndex: o.pageIndex,
    color: AUTO_DETECT_COLORS[o.kind],
    label: o.kind === "table" ? undefined : o.label,
  }));

const CONFIDENCE: Record<AutoDetectConfidence, { color: string; text: string; help: string }> = {
  High: {
    color: "green",
    text: "High confidence",
    help: "Most rows satisfy quantity × unit price = line total, including rows whose quantity is not 1.",
  },
  Medium: {
    color: "gold",
    text: "Medium confidence",
    help: "A table with rows was found, but the rows could not be verified by arithmetic.",
  },
  Low: { color: "red", text: "Low confidence", help: "A table header was found with no item rows under it." },
  None: { color: "default", text: "No table found", help: "No line-items table was found on this page." },
};

export interface AutoDetectionPanelProps {
  detection: AutoDetectDetection | null;
  source?: AutoExtractSource;
  info?: string | null;
  engineLineCount?: number;
  detectorLineCount?: number;
}

const AutoDetectionPanel: React.FC<AutoDetectionPanelProps> = ({
  detection,
  source,
  info,
  engineLineCount,
  detectorLineCount,
}) => {
  if (!detection) {
    return <Empty description="Run Auto-Detect or Auto-Extract to inspect detected boundaries and column grades" />;
  }

  const confidence = CONFIDENCE[detection.confidence] ?? CONFIDENCE.None;
  const firstRow = detection.sampleRows[0] ?? [];

  const columns: ColumnsType<AutoDetectColumn & { key: number; sample: string }> = [
    { title: "PDF Header", dataIndex: "header", key: "header" },
    {
      title: "Mapped Field",
      dataIndex: "field",
      key: "field",
      render: (field: string | null | undefined, row) =>
        field ? (
          <Tooltip title={row.contested.length > 0 ? `Also matched: ${row.contested.join(", ")}` : undefined}>
            <Tag color={row.sectionType ? "orange" : "default"}>{field}</Tag>
          </Tooltip>
        ) : (
          <Typography.Text type="secondary">unmapped</Typography.Text>
        ),
    },
    {
      title: "Template Section",
      dataIndex: "sectionType",
      key: "sectionType",
      render: (sectionType: string | null | undefined, row) =>
        sectionType ? (
          sectionType.replace("SectionInvoiceDetails", "")
        ) : row.field ? (
          <Tooltip title={row.hasValues ? "Template has no dedicated section for this field." : "Column is empty."}>
            <Typography.Text type="secondary">omitted</Typography.Text>
          </Tooltip>
        ) : null,
    },
    {
      title: "Grade",
      dataIndex: "score",
      key: "score",
      width: 72,
      render: (s: number, row) =>
        row.field ? <Tag color={s >= 0.9 ? "green" : s >= 0.7 ? "gold" : "orange"}>{s.toFixed(2)}</Tag> : null,
    },
    { title: "Sample Cell", dataIndex: "sample", key: "sample", ellipsis: true },
  ];

  return (
    <div className="flex flex-col gap-3 text-start">
      <div className="flex flex-wrap items-center gap-2">
        <Tooltip title={confidence.help}>
          <Tag color={confidence.color}>{confidence.text}</Tag>
        </Tooltip>
        {detection.foundTable && <Tag>{detection.itemRows} item row(s)</Tag>}
        {detection.checkableRows > 0 && (
          <Tooltip title="Rows where quantity × unit price equals the line total (including discount/tax variants).">
            <Tag color={detection.passedRows === detection.checkableRows ? "green" : "gold"}>
              {detection.passedRows} / {detection.checkableRows} rows verified
            </Tag>
          </Tooltip>
        )}
        <span className="ml-auto flex items-center gap-3 text-xs">
          <Legend color={AUTO_DETECT_COLORS.table} text="Table band" />
          <Legend color={AUTO_DETECT_COLORS.column} text="Column" />
          <Legend color={AUTO_DETECT_COLORS.header} text="Header field" />
        </span>
      </div>

      {source === "Engine" && (
        <Alert
          type="success"
          showIcon
          message={`Extracted by the template engine using the auto-generated boundary template (${engineLineCount ?? 0} line items).`}
        />
      )}
      {source === "Detector" && (
        <Alert
          type="warning"
          showIcon
          message="Line items supplied directly by the geometric table detector."
          description={
            <>
              {info}
              {engineLineCount !== undefined && detectorLineCount !== undefined && (
                <div>
                  Engine lines: {engineLineCount} · Detector lines: {detectorLineCount}
                </div>
              )}
            </>
          }
        />
      )}
      {source === "None" && <Alert type="error" showIcon message={info ?? "Nothing could be extracted."} />}

      {detection.columns.length > 0 && (
        <Table
          size="small"
          bordered
          pagination={false}
          scroll={{ x: "max-content" }}
          columns={columns}
          dataSource={detection.columns.map((c, i) => ({ ...c, key: i, sample: firstRow[i] ?? "" }))}
        />
      )}

      {detection.headerFields.length > 0 && (
        <Descriptions
          size="small"
          bordered
          column={{ xs: 1, sm: 2 }}
          items={detection.headerFields.map((f) => ({
            key: f.field,
            label: (
              <Tooltip title={`Matched label on PDF: ${f.label}`}>
                <span>{f.field}</span>
              </Tooltip>
            ),
            children: f.value,
          }))}
        />
      )}

      {detection.warnings.length > 0 && (
        <Alert
          type="info"
          showIcon
          message="Detection notes"
          description={
            <ul className="list-disc pl-4 m-0">
              {detection.warnings.map((w, i) => (
                <li key={i}>{w}</li>
              ))}
            </ul>
          }
        />
      )}
    </div>
  );
};

const Legend: React.FC<{ color: string; text: string }> = ({ color, text }) => (
  <Typography.Text type="secondary" className="inline-flex items-center gap-1 text-xs">
    <span style={{ width: 10, height: 10, border: `2px solid ${color}`, display: "inline-block" }} />
    {text}
  </Typography.Text>
);

export default AutoDetectionPanel;
