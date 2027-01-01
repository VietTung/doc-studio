import React from "react";
import { Descriptions, Empty, Modal, Table, Tag, Typography, theme } from "antd";
import type { ColumnsType } from "antd/es/table";
import type { Invoice, LineItem } from "../../types/demo";

export const cleanBase64 = (value: string): string => (value.includes(",") ? value.split(",")[1] : value);

export const prettyJson = (text: string | null | undefined): string => {
  if (!text) return "";
  try {
    return JSON.stringify(JSON.parse(text), null, 2);
  } catch {
    return text;
  }
};

export const isJson = (text: string): boolean => {
  try {
    JSON.parse(text);
    return true;
  } catch {
    return false;
  }
};

export const errorText = (err: unknown): string => {
  const e = err as { response?: { data?: { message?: string } | string }; message?: string };
  const data = e?.response?.data;
  if (typeof data !== "string") return data?.message ?? e?.message ?? "Request failed.";
  if (data.trimStart().startsWith("<")) return e?.message ?? "Request failed.";
  const firstLine = data.split(/\r?\n/)[0].split(" ---> ")[0].split(/\s+at\s+[\w.`<>]+\(/)[0];
  const cleaned = firstLine.replace(/^(?:[A-Za-z_][\w`]*\.)+[A-Za-z_]\w*(?:Exception|Error):\s*/, "").trim();
  return cleaned.length > 0 ? (cleaned.length > 260 ? cleaned.slice(0, 260) + "…" : cleaned) : e?.message ?? "Request failed.";
};

const PROCESS_STATUS_LABELS: Record<number, string> = {
  0: "Unprocessed",
  1: "Processed",
  2: "AutoProcessed",
  3: "RoundingError",
  4: "ProcessFailed",
  5: "NoTemplate",
  6: "NoSupplierFound",
  7: "NoABN",
};

const PROCESS_STATUS_COLORS: Record<string, string> = {
  Processed: "green",
  AutoProcessed: "cyan",
  RoundingError: "orange",
  ProcessFailed: "red",
  NoTemplate: "gold",
  NoSupplierFound: "volcano",
  NoABN: "default",
};

export const formatProcessStatus = (status: string | number | null | undefined): string => {
  if (status === null || status === undefined || status === "") return "-";
  return typeof status === "number" ? PROCESS_STATUS_LABELS[status] ?? String(status) : String(status);
};

export const StatusTag: React.FC<{ status: string | number | null | undefined }> = ({ status }) => {
  const label = formatProcessStatus(status);
  if (label === "-") return null;
  return <Tag color={PROCESS_STATUS_COLORS[label] ?? "default"}>{label}</Tag>;
};

export const money = (n?: number | null) => (typeof n === "number" && Number.isFinite(n) ? n.toFixed(2) : "-");
const textVal = (s: unknown) => (s === null || s === undefined || s === "" ? "-" : String(s));

const lineItemColumns: ColumnsType<LineItem> = [
  { title: "Code", dataIndex: "productCode", key: "code", width: 95, render: (v) => textVal(v) },
  { title: "Description", dataIndex: "description", key: "desc", ellipsis: true, render: (v) => textVal(v) },
  { title: "Unit", dataIndex: "unitOfMeasure", key: "unit", width: 65, render: (v) => textVal(v) },
  { title: "Qty", dataIndex: "quantity", key: "qty", width: 65, align: "right", render: (v) => (typeof v === "number" ? v : "-") },
  {
    title: "Unit Price",
    key: "unitPrice",
    width: 95,
    align: "right",
    render: (_, r) => money(r.unitPriceTaxExclusive || r.unitPrice || r.unitPriceTaxInclusive),
  },
  {
    title: "Disc %",
    dataIndex: "discount",
    key: "disc",
    width: 72,
    align: "right",
    render: (v) => (typeof v === "number" && v !== 0 ? `${v}%` : "-"),
  },
  {
    title: "Tax",
    dataIndex: "tax",
    key: "tax",
    width: 75,
    align: "right",
    render: (v, r) =>
      typeof v === "number" && v !== 0 ? (
        money(v)
      ) : r.hasTax === false ? (
        <Tag color="default">Free</Tag>
      ) : r.hasTax === true ? (
        <Tag color="blue">GST</Tag>
      ) : (
        "-"
      ),
  },
  {
    title: "Line Total",
    key: "lineTotal",
    width: 95,
    align: "right",
    render: (_, r) => money(r.lineTotalTaxExclusive || r.lineTotal || r.lineTotalTaxInclusive),
  },
];

export const LineItemTable: React.FC<{ items?: LineItem[] | null }> = ({ items }) => (
  <Table<LineItem>
    size="small"
    bordered
    pagination={false}
    scroll={{ x: "max-content" }}
    rowKey={(r, i) => `${r.lineItemId ?? i}-${r.productCode ?? ""}-${i}`}
    columns={lineItemColumns}
    dataSource={items ?? []}
    locale={{ emptyText: "No line items extracted" }}
  />
);

export const InvoiceResult: React.FC<{ invoice: Invoice | null | undefined }> = ({ invoice }) => {
  if (!invoice) return <Empty description="No invoice data" />;
  const roundingBad = Math.abs(invoice.roundingAmount ?? 0) > 1;
  return (
    <div className="flex flex-col gap-3">
      <Descriptions
        size="small"
        bordered
        column={{ xs: 1, sm: 2, xxl: 3 }}
        items={[
          { key: "abn", label: "Supplier ABN", children: textVal(invoice.supplierABN) },
          { key: "num", label: "Invoice #", children: textVal(invoice.invoiceNumber) },
          { key: "date", label: "Date", children: invoice.invoiceDate ? String(invoice.invoiceDate).slice(0, 10) : "-" },
          { key: "due", label: "Due Date", children: invoice.dueDate ? String(invoice.dueDate).slice(0, 10) : "-" },
          { key: "sub", label: "Sub Total", children: money(invoice.subTotal) },
          { key: "tax", label: "Total Tax", children: money(invoice.totalTax) },
          { key: "freight", label: "Freight", children: money(invoice.taxExclusiveFreight ?? invoice.freight) },
          { key: "discount", label: "Discount", children: money(invoice.totalDiscount) },
          { key: "total", label: "Total Amount", children: <Typography.Text strong>{money(invoice.totalAmount)}</Typography.Text> },
          {
            key: "round",
            label: "Rounding",
            children: <Tag color={roundingBad ? "red" : "green"}>{money(invoice.roundingAmount)}</Tag>,
          },
        ]}
      />
      <LineItemTable items={invoice.lineItems} />
    </div>
  );
};

export const JsonModal: React.FC<{
  title: string;
  json: string | null | undefined;
  open: boolean;
  onClose: () => void;
}> = ({ title, json, open, onClose }) => {
  const { token } = theme.useToken();
  return (
    <Modal title={title} open={open} onCancel={onClose} footer={null} width="72vw" destroyOnHidden>
      {json ? (
        <pre
          className="invoice-demo-code text-xs p-3 rounded overflow-auto"
          style={{ maxHeight: "70vh", background: token.colorFillAlter, color: token.colorText }}
        >
          {prettyJson(json)}
        </pre>
      ) : (
        <Empty description="No output yet" />
      )}
    </Modal>
  );
};
