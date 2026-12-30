// The load-bearing piece of the WinForms -> web migration.
//
// These two functions are the web equivalent of PdfViewerControl.ScreenToPdfRect /
// PdfToScreenRect. The single PageViewport object is the whole transform: it carries
// the render scale AND the PDF bottom-left Y-flip. Because the SAME viewport (i.e. the
// same scale) that produced the on-screen pixels is divided back out here, the stored
// PDF points are invariant under browser size / zoom / devicePixelRatio. Re-derive the
// viewport on resize and re-render; the saved coordinates never move.

import type { PageViewport } from "pdfjs-dist";
import type { SectionRegionDto } from "./types";

/**
 * Drag rectangle in CSS pixels (overlay space) -> PDF points (storage space).
 * @param viewport must be built at the SAME scale the overlay/canvas is sized to.
 */
export function cssRectToPdfRect(
    px: number,
    py: number,
    pw: number,
    ph: number,
    viewport: PageViewport,
): SectionRegionDto {
    // Convert both corners; convertToPdfPoint handles scale AND the bottom-left Y-flip.
    const [x1, y1] = viewport.convertToPdfPoint(px, py);
    const [x2, y2] = viewport.convertToPdfPoint(px + pw, py + ph);
    // Normalize: after the Y-flip the corners may invert (mirrors GetDragRect()).
    return {
        x: Math.min(x1, x2),
        y: Math.min(y1, y2),
        width: Math.abs(x2 - x1),
        height: Math.abs(y2 - y1),
    };
}

/** Stored PDF points -> CSS-pixel box for drawing an overlay rectangle. */
export function pdfRectToCssRect(
    r: SectionRegionDto,
    viewport: PageViewport,
): { left: number; top: number; width: number; height: number } {
    const [x1, y1] = viewport.convertToViewportPoint(r.x, r.y);
    const [x2, y2] = viewport.convertToViewportPoint(r.x + r.width, r.y + r.height);
    return {
        left: Math.min(x1, x2),
        top: Math.min(y1, y2),
        width: Math.abs(x2 - x1),
        height: Math.abs(y2 - y1),
    };
}
