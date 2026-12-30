// DTO mirror of the C# template shapes the mapping UI touches.
//
// IMPORTANT: every coordinate here is in PDF user-space POINTS (72dpi, bottom-left
// origin, Y increases upward). This is the same convention as the backend's
// RegionCoordinates.BottomLeft, so regions produced here are stored as-is and the
// server never re-flips them. The on-screen pixel size (browser width, zoom,
// devicePixelRatio) never enters these values — see coords.ts.

/** Mirrors DocumentExtraction.Pdf.Template.SectionRegion (UI only ever writes X/Y/Width/Height). */
export interface SectionRegionDto {
    x: number;
    y: number;
    width: number;
    height: number;
}

/**
 * A read-only region drawn over the PDF. The optional fields are for callers that show several kinds of
 * region at once (the auto-detected template): a label drawn on the box, its colour, and the page it
 * belongs to. Without pageIndex the region is drawn on every page, as the mapping editor expects.
 */
export interface HighlightRegion extends SectionRegionDto {
    label?: string;
    color?: string;
    pageIndex?: number;
}

/** Mirrors DocumentExtraction.Pdf.Template.InvoiceSection (only the fields the editor reads). */
export interface SectionDto {
    /** Discriminator matching the C# KnownType, e.g. "SectionInvoiceNumber". */
    type: string;
    title: string;
    keywords: string;
    /** null = unmapped (IsMapped() == false on the server). */
    region: SectionRegionDto | null;
    children: SectionDto[];
}

/** Mirrors DocumentExtraction.Pdf.Template.InvoicePageTemplate (fields the editor reads). */
export interface TemplateDto {
    title: string;
    docType: string;
    rotateAngle: number;
    /** Stamp so the server keeps coordinates in native space and never re-flips. "PDFiumOxide" is the stored name of RegionCoordinates.BottomLeft. */
    coordinateSystem: "PDFiumOxide";
    rootSection: SectionDto;
}
