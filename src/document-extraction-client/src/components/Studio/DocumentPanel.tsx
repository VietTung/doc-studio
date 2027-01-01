import React, { useMemo, useState } from "react";
import { Alert, Button, Card, Segmented, Select, Space, Tag, Tooltip, Typography, Upload, message } from "antd";
import { AimOutlined, FileTextOutlined, InboxOutlined, UploadOutlined } from "@ant-design/icons";
import { useDemoStore } from "../../stores/useDemoStore";
import { SAMPLE_PDFS } from "../../types/demo";
import PDFMappingViewer from "../PDFViewer";
import { AUTO_DETECT_COLORS, detectionToHighlights } from "../AutoDetect/AutoDetectionPanel";
import { inspectDrawnRegion, loadSamplePdf, runAutoDetect, runFullPipeline } from "./actions";
import { isInvoiceLike, selectedDocument } from "./derive";
import { useStudioRuntime } from "./StudioContext";

type ViewerMode = "detected" | "draw" | "clean";

const SLICE_TYPES = [
  { value: "SectionInvoiceNumber", label: "Header: Invoice Number" },
  { value: "SectionInvoiceDate", label: "Header: Invoice Date" },
  { value: "SectionSupplierABN", label: "Header: Supplier ABN" },
  { value: "SectionTotalAmountInclGST", label: "Header: Total Amount" },
  { value: "SectionInvoiceDetailsDescription", label: "Column: Description" },
  { value: "SectionInvoiceDetailsUnitPrice", label: "Column: Unit Price" },
];

const DocumentPanel: React.FC = () => {
  const { api, samplesBaseUrl, emitEvent } = useStudioRuntime();
  const pdf = useDemoStore((s) => s.pdf);
  const setPdf = useDemoStore((s) => s.setPdf);
  const setPdfPages = useDemoStore((s) => s.setPdfPages);
  const setStage = useDemoStore((s) => s.setStage);
  const detection = useDemoStore((s) => s.detection);
  const extraction = useDemoStore((s) => s.extraction);
  const documents = useDemoStore((s) => s.documents);
  const opened = selectedDocument(documents);
  const regionInspect = useDemoStore((s) => s.regionInspect);

  const [viewerMode, setViewerMode] = useState<ViewerMode>("detected");
  const [sliceType, setSliceType] = useState<string>("SectionInvoiceNumber");
  const [loadingSample, setLoadingSample] = useState<string | null>(null);

  const activeDetection = extraction.response?.detection ?? detection.detection;
  const highlights = useMemo(() => {
    if (viewerMode === "clean") return [];
    return detectionToHighlights(activeDetection);
  }, [viewerMode, activeDetection]);

  const handleUploadFile = (file: File) => {
    if (file.size > 10 * 1024 * 1024) {
      message.error("PDF exceeds the 10 MB demo size limit.");
      return Upload.LIST_IGNORE;
    }
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === "string") {
        setPdf({ dataUri: reader.result, name: file.name, sizeBytes: file.size });
        setStage("extraction");
        emitEvent({ type: "pdf_loaded", payload: { name: file.name, sizeBytes: file.size, sample: false } });
      }
    };
    reader.readAsDataURL(file);
    return false;
  };

  const handleLoadSample = async (fileName: string, runImmediately: boolean) => {
    setLoadingSample(fileName);
    try {
      await loadSamplePdf(samplesBaseUrl, fileName, emitEvent);
      if (runImmediately) {
        await runFullPipeline(api, emitEvent);
      }
    } catch (err) {
      message.error(err instanceof Error ? err.message : "Could not load sample PDF.");
    } finally {
      setLoadingSample(null);
    }
  };

  const handleModeChange = (mode: ViewerMode) => {
    setViewerMode(mode);
    if (mode === "detected" && !activeDetection && pdf && !detection.busy && isInvoiceLike(opened)) {
      runAutoDetect(api, emitEvent);
    }
  };

  if (!pdf) {
    return (
      <div className="flex flex-col h-full p-4 gap-4 overflow-y-auto">
        <Upload.Dragger
          accept=".pdf,application/pdf"
          multiple={false}
          showUploadList={false}
          beforeUpload={handleUploadFile}
          style={{ padding: "18px 12px" }}
        >
          <p className="ant-upload-drag-icon">
            <InboxOutlined />
          </p>
          <p className="ant-upload-text">Drop any text-based invoice or statement PDF here, or click to browse</p>
          <p className="ant-upload-hint">
            Processed strictly in memory for this session - never uploaded to cloud storage or a database (max 10 MB).
          </p>
        </Upload.Dragger>

        <div className="flex flex-col gap-2">
          <Typography.Text strong>Or try a synthetic sample (one click):</Typography.Text>
          <div className="grid grid-cols-1 gap-2">
            {SAMPLE_PDFS.map((s) => (
              <Card key={s.id} size="small" hoverable styles={{ body: { padding: "10px 12px" } }}>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex flex-col">
                    <Space size={6}>
                      <FileTextOutlined />
                      <Typography.Text strong>{s.label}</Typography.Text>
                      <Tag color="blue">{s.tag}</Tag>
                    </Space>
                    <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                      {s.description}
                    </Typography.Text>
                  </div>
                  <Space size={6}>
                    <Button
                      size="small"
                      loading={loadingSample === s.fileName}
                      onClick={() => handleLoadSample(s.fileName, false)}
                    >
                      Load PDF
                    </Button>
                    <Button
                      size="small"
                      type="primary"
                      loading={loadingSample === s.fileName}
                      onClick={() => handleLoadSample(s.fileName, true)}
                    >
                      Load &amp; Run
                    </Button>
                  </Space>
                </div>
              </Card>
            ))}
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="flex flex-col h-full min-h-0 gap-2 p-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Space wrap size={6}>
          <Segmented<ViewerMode>
            size="small"
            value={viewerMode}
            onChange={handleModeChange}
            options={[
              {
                value: "detected",
                label: (
                  <Tooltip title="Overlay auto-detected table band, column bounds, and header fields">
                    Boundaries
                  </Tooltip>
                ),
              },
              {
                value: "draw",
                label: (
                  <Tooltip title="Drag a box anywhere on the PDF to slice text into keyword + value in real time">
                    <span>
                      <AimOutlined /> Inspect Region
                    </span>
                  </Tooltip>
                ),
              },
              { value: "clean", label: "PDF Only" },
            ]}
          />
          {viewerMode === "detected" && activeDetection && (
            <Space size={4}>
              <Tag color={AUTO_DETECT_COLORS.table}>Table</Tag>
              <Tag color={AUTO_DETECT_COLORS.column}>Columns</Tag>
              <Tag color={AUTO_DETECT_COLORS.header}>Header</Tag>
            </Space>
          )}
          {viewerMode === "draw" && (
            <Select
              size="small"
              style={{ width: 185 }}
              value={sliceType}
              onChange={setSliceType}
              options={SLICE_TYPES}
            />
          )}
        </Space>
        <Upload accept=".pdf,application/pdf" multiple={false} showUploadList={false} beforeUpload={handleUploadFile}>
          <Button size="small" icon={<UploadOutlined />}>
            Change PDF
          </Button>
        </Upload>
      </div>

      {viewerMode === "draw" && (
        <Alert
          type="info"
          showIcon
          banner
          message="Drag across any area on the PDF to extract its PDF-point coordinates and keyword/value slice."
        />
      )}

      {detection.error && viewerMode === "detected" && <Alert type="warning" showIcon message={detection.error} />}

      <div className="flex-1 min-h-0" style={{ minHeight: 280 }}>
        <PDFMappingViewer
          file={pdf.dataUri}
          value={viewerMode === "draw" ? regionInspect?.region ?? null : null}
          highlights={highlights}
          page={opened ? opened.segment.pages.startPage - 1 : undefined}
          readOnly={viewerMode !== "draw"}
          onChange={(region, pageIndex) => inspectDrawnRegion(api, region, pageIndex, sliceType, emitEvent)}
          onDocumentLoad={(info) => setPdfPages(info.numPages)}
        />
      </div>
    </div>
  );
};

export default DocumentPanel;
