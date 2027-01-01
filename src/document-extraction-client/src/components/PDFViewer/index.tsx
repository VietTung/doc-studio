import React, { useCallback, useEffect, useRef, useState } from "react";
import { Button, Space, Tooltip, theme } from "antd";
import {
    LeftOutlined,
    RightOutlined,
    ZoomInOutlined,
    ZoomOutOutlined,
    ExpandOutlined,
} from "@ant-design/icons";
import * as pdfjsLib from "pdfjs-dist";
// Vite resolves this to the bundled worker URL (pdfjs-dist v6 ships an .mjs worker).
import pdfWorkerUrl from "pdfjs-dist/build/pdf.worker.min.mjs?url";
import type { PDFDocumentProxy, PageViewport, RenderTask } from "pdfjs-dist";
import { cssRectToPdfRect, pdfRectToCssRect } from "./coords";
import type { SectionRegionDto, HighlightRegion } from "./types";

pdfjsLib.GlobalWorkerOptions.workerSrc = pdfWorkerUrl;

// Browser canvas backing-store safety cap (keeps very wide/HiDPI renders within GPU limits).
const MAX_BACKING_DIM = 8192;

export interface PDFMappingViewerProps {
    /** PDF source: a URL/base64 data-URL string, or raw bytes. */
    file: string | Uint8Array | ArrayBuffer;
    /** Region of the section currently being edited, in PDF points. null = unmapped. */
    value: SectionRegionDto | null;
    /** Fired when the user draws a new rectangle (coordinates in PDF points, plus the 0-based page). */
    onChange?: (region: SectionRegionDto, pageIndex: number) => void;
    /**
     * Fired once when a document finishes loading, reporting page-0 dimensions in PDF points
     * (unscaled, MediaBox). Used by the editor to flip legacy top-left-Y regions
     * into PDF-native (bottom-left-Y) space - the web analogue of pdfViewer.GetPageHeight(0).
     */
    onDocumentLoad?: (info: { pageHeight: number; pageWidth: number; numPages: number }) => void;
    /** Other mapped regions to display read-only (e.g. sibling sections). */
    highlights?: HighlightRegion[];
    /** 0-based page to turn to, each time it changes and when a document has loaded. */
    page?: number;
    /** Disable drawing (view-only). */
    readOnly?: boolean;
    /** Initial zoom; "fit" tracks the container width. */
    initialZoom?: number | "fit";
    className?: string;
}

type DragBox = { x: number; y: number; w: number; h: number };

const ZOOM_STEP = 0.25;
const MIN_ZOOM = 0.25;
const MAX_ZOOM = 5;

const PDFMappingViewer: React.FC<PDFMappingViewerProps> = ({
    file,
    value,
    onChange,
    onDocumentLoad,
    highlights = [],
    page,
    readOnly = false,
    initialZoom = "fit",
    className,
}) => {
    const { token } = theme.useToken();
    const wrapRef = useRef<HTMLDivElement>(null);
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const docRef = useRef<PDFDocumentProxy | null>(null);
    // Keep the latest onDocumentLoad without making it a load-effect dependency
    // (an inline parent callback would otherwise re-trigger the whole document load).
    const onDocumentLoadRef = useRef(onDocumentLoad);
    onDocumentLoadRef.current = onDocumentLoad;
    // Guards against overlapping async renders writing to the canvas out of order.
    const renderSeq = useRef(0);
    // The in-flight PDF.js render, so we can cancel it before starting the next one
    // (two renders on the same canvas corrupt output - the wide-screen "breaking").
    const renderTaskRef = useRef<RenderTask | null>(null);

    const [numPages, setNumPages] = useState(0);
    const [pageIndex, setPageIndex] = useState(0); // 0-based
    // Bumped when a new document finishes loading, to trigger the first render
    // (setPageIndex(0) alone is a no-op when already on page 0).
    const [docReady, setDocReady] = useState(0);
    // null zoom == fit-to-width; a number is an explicit scale multiplier.
    const [zoom, setZoom] = useState<number | null>(initialZoom === "fit" ? null : initialZoom);
    const [viewport, setViewport] = useState<PageViewport | null>(null);
    const [drag, setDrag] = useState<DragBox | null>(null);

    // ── Load document ────────────────────────────────────────────────────────
    useEffect(() => {
        let cancelled = false;
        // Destroying the loading task tears down the underlying document/worker.
        const task = pdfjsLib.getDocument(
            typeof file === "string" ? { url: file } : { data: file },
        );
        task.promise.then(
            async (doc) => {
                if (cancelled) return;
                docRef.current = doc;
                setNumPages(doc.numPages);
                setPageIndex(0);
                // Force a render now that the doc is ready - setPageIndex(0) is a no-op
                // when already on page 0, so it wouldn't retrigger the render effect.
                setDocReady((n) => n + 1);
                // Report page-0 size in PDF points so the editor can flip legacy coordinates.
                try {
                    const page = await doc.getPage(1);
                    if (cancelled) return;
                    const vp = page.getViewport({ scale: 1 });
                    onDocumentLoadRef.current?.({ pageHeight: vp.height, pageWidth: vp.width, numPages: doc.numPages });
                } catch {
                    /* dimensions unavailable - editor simply won't auto-flip */
                }
            },
            () => {
                /* caller surfaces load errors */
            },
        );
        return () => {
            cancelled = true;
            docRef.current = null;
            task.destroy();
        };
    }, [file]);

    useEffect(() => {
        const count = docRef.current?.numPages ?? 0;
        if (page !== undefined && page < count) setPageIndex(page);
    }, [page, docReady]);

    // ── Render current page ──────────────────────────────────────────────────
    const render = useCallback(async () => {
        const doc = docRef.current;
        const canvas = canvasRef.current;
        const wrap = wrapRef.current;
        if (!doc || !canvas || !wrap || pageIndex >= doc.numPages) return;

        // Cancel any in-flight render before we touch/resize the canvas - running two
        // renders on the same canvas (and resizing mid-render) corrupts the output.
        if (renderTaskRef.current) {
            renderTaskRef.current.cancel();
            renderTaskRef.current = null;
        }

        const seq = ++renderSeq.current;
        const page = await doc.getPage(pageIndex + 1); // pdf.js is 1-based
        if (seq !== renderSeq.current) return;

        const unscaled = page.getViewport({ scale: 1 });
        // fit-to-width when zoom is null, otherwise the explicit multiplier. Clamp the
        // fit scale to MAX_ZOOM so an ultra-wide pane doesn't render an enormous canvas.
        const fitScale = Math.max(MIN_ZOOM, wrap.clientWidth / unscaled.width);
        const scale = zoom ?? Math.min(fitScale, MAX_ZOOM);
        const vp = page.getViewport({ scale }); // math/overlay viewport (CSS px)

        // HiDPI backing store, but capped so it stays within browser canvas limits.
        const dpr = window.devicePixelRatio || 1;
        const longest = Math.max(vp.width, vp.height) * dpr;
        const effDpr = longest > MAX_BACKING_DIM ? dpr * (MAX_BACKING_DIM / longest) : dpr;

        canvas.width = Math.floor(vp.width * effDpr); // HiDPI backing store
        canvas.height = Math.floor(vp.height * effDpr);
        canvas.style.width = `${vp.width}px`; // CSS size == math viewport
        canvas.style.height = `${vp.height}px`;

        // pdf.js v6: pass `canvas` (its recommended path) and express the HiDPI scale via the
        // `transform` option - applied just before the viewport transform - so the page
        // background AND content render at the same scale. Pre-setting the 2D context transform
        // and also passing `canvasContext` conflicts with pdf.js's own canvas setup: the default
        // white background gets filled at a different scale than the content, which is why the
        // white page appeared smaller (≈ A4) than the text.
        const transform = effDpr !== 1 ? [effDpr, 0, 0, effDpr, 0, 0] : undefined;
        const task = page.render({ canvas, viewport: vp, transform });
        renderTaskRef.current = task;
        try {
            await task.promise;
        } catch {
            return; // RenderingCancelledException (superseded) - ignore
        }
        if (seq !== renderSeq.current) return;
        renderTaskRef.current = null;
        setViewport(vp);
    }, [pageIndex, zoom]);

    // Render on page/zoom change and whenever a new document finishes loading.
    useEffect(() => {
        render();
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [render, docReady]);

    // Re-render (new viewport) on container resize - coalesced via rAF so a burst of
    // resize events (splitter drag, layout) doesn't spawn a storm of overlapping renders.
    useEffect(() => {
        const wrap = wrapRef.current;
        if (!wrap) return;
        let raf = 0;
        const ro = new ResizeObserver(() => {
            if (zoom !== null) return; // only fit-to-width tracks size
            cancelAnimationFrame(raf);
            raf = requestAnimationFrame(() => render());
        });
        ro.observe(wrap);
        return () => {
            cancelAnimationFrame(raf);
            ro.disconnect();
        };
    }, [render, zoom]);

    // ── Drag-to-draw (CSS pixels relative to the canvas) ─────────────────────
    const toLocal = (e: React.MouseEvent) => {
        const rect = canvasRef.current!.getBoundingClientRect();
        return { x: e.clientX - rect.left, y: e.clientY - rect.top };
    };

    const onMouseDown = (e: React.MouseEvent) => {
        if (readOnly || !viewport) return;
        const p = toLocal(e);
        setDrag({ x: p.x, y: p.y, w: 0, h: 0 });
    };

    const onMouseMove = (e: React.MouseEvent) => {
        if (!drag) return;
        const p = toLocal(e);
        setDrag({ x: drag.x, y: drag.y, w: p.x - drag.x, h: p.y - drag.y });
    };

    const onMouseUp = () => {
        if (!drag || !viewport) {
            setDrag(null);
            return;
        }
        const left = Math.min(drag.x, drag.x + drag.w);
        const top = Math.min(drag.y, drag.y + drag.h);
        const w = Math.abs(drag.w);
        const h = Math.abs(drag.h);
        setDrag(null);
        if (w > 2 && h > 2) onChange?.(cssRectToPdfRect(left, top, w, h, viewport), pageIndex);
    };

    // ── Overlay boxes ────────────────────────────────────────────────────────
    const savedBox = value && viewport ? pdfRectToCssRect(value, viewport) : null;
    const highlightBoxes = viewport
        ? highlights
              .filter((h) => h.pageIndex === undefined || h.pageIndex === pageIndex)
              .map((h) => ({ ...pdfRectToCssRect(h, viewport), label: h.label, color: h.color }))
        : [];
    const liveBox = drag
        ? {
              left: Math.min(drag.x, drag.x + drag.w),
              top: Math.min(drag.y, drag.y + drag.h),
              width: Math.abs(drag.w),
              height: Math.abs(drag.h),
          }
        : null;

    // ── Navigation / zoom ────────────────────────────────────────────────────
    const goPage = (delta: number) =>
        setPageIndex((i) => Math.max(0, Math.min(numPages - 1, i + delta)));
    const changeZoom = (delta: number) =>
        setZoom((z) => {
            const base = z ?? (viewport ? viewport.scale : 1);
            return Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, base + delta));
        });

    return (
        <div className={className} style={{ display: "flex", flexDirection: "column", height: "100%" }}>
            <Space style={{ padding: 8, borderBottom: `1px solid ${token.colorBorderSecondary}` }}>
                <Tooltip title="Previous page">
                    <Button size="small" icon={<LeftOutlined />} disabled={pageIndex <= 0} onClick={() => goPage(-1)} />
                </Tooltip>
                <span style={{ minWidth: 96, textAlign: "center" }}>
                    {numPages === 0 ? "No document" : `Page ${pageIndex + 1} of ${numPages}`}
                </span>
                <Tooltip title="Next page">
                    <Button size="small" icon={<RightOutlined />} disabled={pageIndex >= numPages - 1} onClick={() => goPage(1)} />
                </Tooltip>
                <Tooltip title="Zoom out">
                    <Button size="small" icon={<ZoomOutOutlined />} onClick={() => changeZoom(-ZOOM_STEP)} />
                </Tooltip>
                <Tooltip title="Zoom in">
                    <Button size="small" icon={<ZoomInOutlined />} onClick={() => changeZoom(ZOOM_STEP)} />
                </Tooltip>
                <Tooltip title="Fit to width">
                    <Button size="small" icon={<ExpandOutlined />} onClick={() => setZoom(null)} />
                </Tooltip>
            </Space>

            <div ref={wrapRef} style={{ flex: 1, overflow: "auto", background: "#525659", padding: 16 }}>
                <div style={{ position: "relative", width: "fit-content", margin: "0 auto" }}>
                    <canvas
                        ref={canvasRef}
                        onMouseDown={onMouseDown}
                        onMouseMove={onMouseMove}
                        onMouseUp={onMouseUp}
                        style={{ display: "block", cursor: readOnly ? "default" : "crosshair" }}
                    />
                    {highlightBoxes.map((b, i) => (
                        <Box key={`hl-${i}`} {...b} color={b.color ?? "rgba(255,0,0,0.9)"} width2 />
                    ))}
                    {savedBox && <Box {...savedBox} color="#1677ff" />}
                    {liveBox && <Box {...liveBox} color="#1677ff" dashed />}
                </div>
            </div>
        </div>
    );
};

interface BoxProps {
    left: number;
    top: number;
    width: number;
    height: number;
    color: string;
    dashed?: boolean;
    width2?: boolean;
    /** Shown in a small tag on the box's top-left corner. */
    label?: string;
}

const Box: React.FC<BoxProps> = ({ left, top, width, height, color, dashed, width2, label }) => (
    <div
        style={{
            position: "absolute",
            left,
            top,
            width,
            height,
            border: `${width2 ? 2 : 1}px ${dashed ? "dashed" : "solid"} ${color}`,
            boxSizing: "border-box",
            pointerEvents: "none",
        }}
    >
        {label && (
            <span
                style={{
                    position: "absolute",
                    left: -2,
                    top: -15,
                    padding: "0 4px",
                    background: color,
                    color: "#fff",
                    fontSize: 10,
                    lineHeight: "14px",
                    whiteSpace: "nowrap",
                    borderRadius: 2,
                }}
            >
                {label}
            </span>
        )}
    </div>
);

export default PDFMappingViewer;
