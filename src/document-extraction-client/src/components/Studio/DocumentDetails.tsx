import React from "react";
import { Alert, Descriptions, Table, Tag, Tooltip, Typography } from "antd";
import type { ColumnsType } from "antd/es/table";
import { CheckCircleTwoTone, CloseCircleTwoTone } from "@ant-design/icons";
import type { StatementDocument, StatementEntry, StatementReconciliation } from "../../types/demo";
import { DECISIONS, kindLabel, pagesLabel, type SelectedDocument } from "./derive";
import { ConfidenceBreakdownTable } from "./ScoreBreakdowns";
import { money } from "./shared";

const ENTRY_LABELS: Record<StatementEntry["type"], string> = {
  Invoice: "Invoice",
  CreditNote: "Credit Note",
  Payment: "Payment",
  Adjustment: "Adjustment",
  Other: "Other",
};

/** Why the document was accepted, sent to review or ignored. */
export const DecisionPanel: React.FC<{ doc: SelectedDocument }> = ({ doc }) => {
  const { segment, result } = doc;
  const { document } = result;
  const period = document?.period;
  const decision = DECISIONS[result.decision];
  return (
    <div className="flex flex-col gap-3 pb-4">
      <Descriptions
        size="small"
        bordered
        column={{ xs: 1, sm: 2 }}
        items={[
          { key: "kind", label: "Document", children: `${kindLabel(doc)}, ${pagesLabel(segment.pages)}` },
          { key: "decision", label: "Decision", children: <Tag color={decision.color}>{decision.text}</Tag> },
          { key: "issuer", label: "Issuer", children: document?.issuer?.name ?? document?.issuer?.taxIdValue ?? "-" },
          { key: "source", label: "Read By", children: document?.source ?? "-" },
          ...(period ? [{ key: "period", label: "Period", children: `${period.start} to ${period.end}` }] : []),
        ]}
      />
      {result.failures.length > 0 && (
        <Alert
          type="warning"
          showIcon
          message="What a person should check"
          description={
            <ul className="m-0 pl-4 list-disc">
              {result.failures.map((f, i) => (
                <li key={i}>{f.message}</li>
              ))}
            </ul>
          }
        />
      )}
      <Typography.Text strong>How It Was Decided</Typography.Text>
      <Table
        size="small"
        bordered
        pagination={false}
        rowKey={(_, i) => String(i)}
        dataSource={result.trace}
        columns={[
          {
            title: "Step",
            dataIndex: "step",
            key: "step",
            width: 190,
            render: (step: string, t) => (
              <span className="inline-flex items-center gap-1.5">
                {t.passed ? <CheckCircleTwoTone twoToneColor="#52c41a" /> : <CloseCircleTwoTone twoToneColor="#ff4d4f" />}
                {step.replace(/([a-z])([A-Z])/g, "$1 $2")}
              </span>
            ),
          },
          { title: "Detail", dataIndex: "detail", key: "detail" },
        ]}
      />
    </div>
  );
};

/** A statement's entries from its opening to its closing balance, its aging and its own check. */
export const StatementPanel: React.FC<{ statement: StatementDocument; check?: StatementReconciliation | null }> = ({ statement, check }) => {
  const wrong = new Set(check?.wrongRunningBalances ?? []);
  const columns: ColumnsType<StatementEntry> = [
    { title: "Date", key: "date", width: 100, render: (_, e) => e.date?.value ?? "-" },
    { title: "Type", key: "type", width: 105, render: (_, e) => ENTRY_LABELS[e.type] },
    { title: "Reference", key: "reference", render: (_, e) => e.reference ?? e.docNumber?.value ?? "-" },
    { title: "Amount", key: "amount", width: 100, align: "right", render: (_, e) => money(e.amount.value) },
    {
      title: "Printed Balance",
      key: "balance",
      width: 130,
      align: "right",
      render: (_, e, i) =>
        wrong.has(i) ? (
          <Tooltip title="Does not follow from the balance before it">
            <Typography.Text type="danger" strong>
              {money(e.runningBalance?.value)}
            </Typography.Text>
          </Tooltip>
        ) : (
          money(e.runningBalance?.value)
        ),
    },
  ];
  const { aging } = statement;

  return (
    <div className="flex flex-col gap-3 pb-4">
      {check && check.problems.length > 0 && (
        <Alert
          type="error"
          showIcon
          message="The statement does not agree with itself"
          description={
            <ul className="m-0 pl-4 list-disc">
              {check.problems.map((p, i) => (
                <li key={i}>{p}</li>
              ))}
            </ul>
          }
        />
      )}
      <Descriptions
        size="small"
        bordered
        column={{ xs: 1, sm: 2, xxl: 3 }}
        items={[
          { key: "issuer", label: "Issuer", children: statement.issuer?.name ?? statement.issuer?.taxIdValue ?? "-" },
          { key: "account", label: "Account", children: statement.accountNumber ?? "-" },
          { key: "date", label: "Statement Date", children: statement.statementDate?.value ?? "-" },
          { key: "opening", label: "Opening Balance", children: money(statement.openingBalance?.value) },
          { key: "closing", label: "Closing Balance", children: <Typography.Text strong>{money(statement.closingBalance?.value)}</Typography.Text> },
          {
            key: "difference",
            label: "Difference",
            children:
              typeof check?.difference === "number" ? (
                <Tag color={check.difference === 0 ? "green" : "red"}>{money(check.difference)}</Tag>
              ) : (
                "-"
              ),
          },
        ]}
      />
      <Table<StatementEntry>
        size="small"
        bordered
        pagination={false}
        scroll={{ x: "max-content" }}
        rowKey={(_, i) => String(i)}
        columns={columns}
        dataSource={statement.entries}
        locale={{ emptyText: "No entries read" }}
        summary={() =>
          check && (
            <>
              <Table.Summary.Row>
                <Table.Summary.Cell index={0} colSpan={3}>
                  Opening balance {money(check.openingBalance)} plus entries
                </Table.Summary.Cell>
                <Table.Summary.Cell index={3} align="right">
                  {money(check.entriesTotal)}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={4} />
              </Table.Summary.Row>
              <Table.Summary.Row>
                <Table.Summary.Cell index={0} colSpan={4}>
                  <Typography.Text strong>Calculated closing balance</Typography.Text>
                </Table.Summary.Cell>
                <Table.Summary.Cell index={4} align="right">
                  <Typography.Text strong>{money(check.calculatedClosing)}</Typography.Text>
                </Table.Summary.Cell>
              </Table.Summary.Row>
            </>
          )
        }
      />
      {aging && (
        <>
          <Typography.Text strong>Aging</Typography.Text>
          <Table
            size="small"
            bordered
            pagination={false}
            scroll={{ x: "max-content" }}
            rowKey="key"
            dataSource={[{ key: "aging", ...aging, total: check?.agingTotal }]}
            columns={[
              { title: "Current", dataIndex: "current", align: "right", render: money },
              { title: "30 Days", dataIndex: "days30", align: "right", render: money },
              { title: "60 Days", dataIndex: "days60", align: "right", render: money },
              { title: "90+ Days", dataIndex: "days90Plus", align: "right", render: money },
              { title: "Total", dataIndex: "total", align: "right", render: money },
            ]}
          />
        </>
      )}
      {check && <ConfidenceBreakdownTable breakdown={check.confidence} />}
    </div>
  );
};
