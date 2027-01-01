import React from "react";
import { Alert, Tag, Tooltip, Typography, theme } from "antd";
import { useDemoStore } from "../../stores/useDemoStore";
import { openDocument } from "./actions";
import { DECISIONS, kindLabel, pagesLabel } from "./derive";
import { useStudioRuntime } from "./StudioContext";

/** The documents found in the file: what each is, its pages and the decision on it. Opens one on click. */
const DocumentBar: React.FC = () => {
  const { token } = theme.useToken();
  const { api, emitEvent } = useStudioRuntime();
  const documents = useDemoStore((s) => s.documents);
  const country = useDemoStore((s) => s.country);
  const busy = useDemoStore((s) => s.documents.busy || s.detection.busy || s.extraction.busy || s.reconciliation.busy);
  const { bundle, error, selected } = documents;

  if (error) return <Alert type="error" showIcon message="The file could not be read" description={error} />;
  if (!bundle) return null;

  return (
    <div className="flex items-stretch gap-2 overflow-x-auto shrink-0" role="group" aria-label="Documents in this file">
      {bundle.results.map((result, i) => {
        const doc = { segment: bundle.segments[i], result };
        const decision = DECISIONS[result.decision];
        const active = i === selected;
        const number = result.document?.type === "transaction" ? result.document.number?.value : null;
        return (
          <Tooltip key={result.segmentIndex} title={result.failures.map((f) => f.message).join(" ") || undefined}>
            <button
              type="button"
              aria-pressed={active}
              disabled={busy && !active}
              onClick={() => openDocument(api, i, emitEvent)}
              className="flex items-center gap-2 rounded-md px-3 py-1.5 whitespace-nowrap shrink-0"
              style={{
                cursor: busy ? "default" : "pointer",
                background: token.colorBgContainer,
                border: `1px solid ${active ? token.colorPrimary : token.colorBorderSecondary}`,
              }}
            >
              <Typography.Text strong style={{ fontSize: 12 }}>
                {kindLabel(doc)}
                {number ? ` ${number}` : ""}
              </Typography.Text>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {pagesLabel(doc.segment.pages)}
              </Typography.Text>
              <Tag color={decision.color} style={{ marginInlineEnd: 0 }}>
                {decision.text}
              </Tag>
            </button>
          </Tooltip>
        );
      })}
      {documents.country !== country && (
        <Tag color="warning" className="self-center shrink-0">
          Country changed: run again
        </Tag>
      )}
    </div>
  );
};

export default DocumentBar;
