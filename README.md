# Invoice Extraction Studio

A stateless, deterministic **PDF invoice extraction and tax-reconciliation engine** built with **.NET 10**, **PdfOxide** (native Rust PDF parser), and a **React 19** interactive visual studio.

Upload any text-based PDF invoice or statement, or several of them in one file - or try the built-in synthetic samples - to split the file into its documents, run zero-shot table detection, inspect colour-coded coordinate bounding boxes directly on the PDF, draw custom regions on the fly, and reconcile line items across **Tax-Exclusive** and **Tax-Inclusive** accounting modes with full confidence breakdowns.

> **Privacy & Stateless Design:** Everything runs strictly in memory. Uploaded PDFs are validated, parsed in a bounded ephemeral cache (disposed automatically after 5 minutes), and never written to disk, databases, or cloud storage.

---

## Table of Contents

1. [Pipeline Overview](#pipeline-overview)
2. [Supported Document Types](#supported-document-types)
3. [Supported Attachment Types](#supported-attachment-types)
4. [Tax Reconciliation Modes](#tax-reconciliation-modes)
5. [Confidence Scoring](#confidence-scoring)
6. [Tech Stack](#tech-stack)
7. [Project Structure](#project-structure)
8. [API Endpoints](#api-endpoints)
9. [Running Locally & Testing](#running-locally--testing)
10. [Embedding & Deployment](#embedding--deployment)
11. [License](#license)

---

## Pipeline Overview

The engine separates **PDF geometric extraction** from **financial reconciliation** into two clean, deterministic stages:

```mermaid
flowchart TD
    PDF["Textual PDF"] --> Phase1

    subgraph Phase1 ["1. Extraction Phase - DocumentExtraction.Pdf"]
        direction TB
        E1["PdfOxide native word-box & layout geometry extraction"]
        E0["AttachmentSegmenter: where each document in the file starts and ends"]
        E2["Zero-shot table detection: horizontal, transposed, service lines, statement entries"]
        E3["HeaderFieldDetector (invoice number, date, tax ID/ABN, subtotal, tax, total)"]
        E4["Row-level arithmetic verification & ExtractionScorer (page evidence checks)"]
        E5["Interactive Region Slicer (click-and-drag custom box extraction in UI)"]
        
        E1 ~~~ E0 ~~~ E2 ~~~ E3 ~~~ E4 ~~~ E5
    end

    Phase1 -->|"ExtractedInvoice<br/>(normalized lines + tri-state HasTax / HasSpecialTax flags)"| Phase2

    subgraph Phase2 ["2. Processing Phase - DocumentExtraction.Processing"]
        direction TB
        P1["Auto-reconciliation with the country's tax strategies (or user-defined scenarios)"]
        P2["TaxExclusive vs TaxInclusive line recalculation, discount & special-tax handling"]
        P3["InvoiceConfidence 100-point breakdown (Line Items 40% / Tax 40% / Rounding 20%)"]
        
        P4["StatementReconciler: opening balance + entries = closing balance, running balances, aging"]

        P1 ~~~ P2 ~~~ P3 ~~~ P4
    end
```



---

## Supported Document Types

Document types are modelled in `DocumentExtraction.Domain/DataTransfer/DocumentType.cs`:

| Document Type | Status | Notes |
| --- | --- | --- |
| **Invoice** | Supported | Primary pipeline target - single-page and multi-page tax invoices with line-item tables, discounts, freight, and GST/VAT/special-tax columns. |
| **Credit Note** | Supported | Recognised by its printed title ("Credit Note", "Adjustment Note", "Credit Memo", ...) or a negative total. Lines, tax and total are returned as positive figures whether they were printed negative or positive; the subtotal keeps its printed sign. |
| **Service / Utility Bill** | Supported | An invoice whose lines are hours, visits or usage, in columns or inside the description ("12 hrs @ $45.00/hr"). Lines that print only an amount are read too, with a lower confidence because there is nothing to multiply. |
| **Statement** | Supported | Entries, opening and closing balance, running balances and aging, checked against each other. |
| **Unknown** | Review or Ignored | A document without a title goes to review. Pages without a title, number, table or amounts, such as a cover letter, are ignored when the file also holds something else. |

### Several Documents in One File

`AttachmentSegmenter` decides for every page whether it starts a new document, from document numbers, "Page 1 of N", tax IDs, titles and closing totals. Each document is then read, checked and decided on separately. A boundary that is not clear sends the document to review; pages are never merged silently.

Current limits:

- Two documents on the same page are not separated.
- A page without text, including a blank back page, counts as a scan and goes to review.
- A transposed table (field names down the left, one column per item) is read only when its quantities, prices and totals multiply out.

---

## Supported Attachment Types

| Attachment Type | Status | How It Works |
| --- | --- | --- |
| **Text-based (Digital) PDF** | **Supported** | Native PDFs containing embedded vector text streams (`%PDF-`, up to 10 MB in the demo API). Word coordinates and font sizes are read directly from PDF points (bottom-left origin) with no OCR overhead. |
| **Image-based / Scanned PDF** | **TBD** | Scanned PDFs contain raster page images with no text layer. Supporting these requires plugging an **OCR engine** (with word-level bounding boxes) and/or a **vision-AI fallback** into the reader abstraction. |
| **Raster Images (JPG / PNG)** | **TBD** | Not accepted by the deterministic PDF parser yet; requires the same OCR + AI ingestion path as scanned PDFs. |

---

## Tax Reconciliation Modes

Real-world supplier invoices are notoriously inconsistent in how they display prices and taxes:

- Some suppliers print **tax-exclusive** unit prices and line totals, adding GST/VAT only in the summary footer.
- Other suppliers print **tax-inclusive** unit prices and line totals, where tax is already baked into every row.
- Some invoices mix taxable and tax-free items on the same page, apply percentage or dollar discounts, or include special excise taxes (such as Australian **WET** - Wine Equalisation Tax).
- Occasionally, an invoice prints a reliable `LineTotal` and `Quantity`, while the `UnitPrice` column is rounded, packed per carton, or noisy - or vice versa.

To handle this deterministically without hand-coding rules per supplier, the processing engine supports two foundational tax modes:

### 1. `TaxExclusive` Mode
Treats the extracted `UnitPrice` and `LineTotal` as **pre-tax (net)** values and derives tax on top:

```text
UnitPrice (Inc)      = UnitPrice (Exc) * (1 + TaxRate)
LineTotal (Exc)      = Quantity * UnitPrice (Exc)
LineTotal (Inc)      = Quantity * UnitPrice (Inc)
Tax                  = (LineTotal (Inc) - LineTotal (Exc)) * (1 - Discount%)
```

- Cross-checks each line against the extracted line total; if a tax-sized residual appears on an unmarked line, it flags the line as taxable.
- Supports tri-state per-line tax indicators (`HasTax: true | false | null`) and special tax flags (`HasSpecialTax: true | false | null`) inferred from raw tax cells and header totals.

### 2. `TaxInclusive` Mode
Treats the extracted `UnitPrice` and `LineTotal` as **already containing tax (gross)** and backs out the net price:

```text
UnitPrice (Exc)      = UnitPrice (Inc) / (1 + TaxRate)
LineTotal (Inc)      = Quantity * UnitPrice (Inc)
LineTotal (Exc)      = Quantity * UnitPrice (Exc)
Tax                  = (LineTotal (Inc) - LineTotal (Exc)) * (1 - Discount%)
```

### The 6 Core Auto-Reconciliation Strategies

In **Auto** mode, `InvoiceProcessor` tries up to 6 core strategies, and `TaxByRate` before them in Singapore and Japan (see below). Of those that reconcile within the rounding tolerance (`|rounding| < 1.00`), it selects the one that agrees best with the printed figures (tax, subtotal, tax basis, and the printed quantities and prices). On a tie, the earlier one in this table wins:

| Strategy | Tax Basis | Source of Truth | Recalculated Field |
| --- | --- | --- | --- |
| `TaxExclusive` | Exclusive | `Quantity` & `UnitPrice` | Line totals & tax |
| `TaxInclusive` | Inclusive | `Quantity` & `UnitPrice` | Net price, line totals & tax |
| `TaxExclusiveCalculateQuantity` | Exclusive | `UnitPrice` & `LineTotal` | `Quantity` |
| `TaxInclusiveCalculateQuantity` | Inclusive | `UnitPrice` & `LineTotal` | `Quantity` |
| `TaxExclusiveCalculateUnitPrice` | Exclusive | `Quantity` & `LineTotal` | `UnitPrice` |
| `TaxInclusiveCalculateUnitPrice` | Inclusive | `Quantity` & `LineTotal` | `UnitPrice` |

### Countries and Tax Rates

Each country is a *region pack* in `DocumentExtraction.Regions`: its tax rates with their dates, currency, tax number, allowed rounding, strategies and, where needed, the words its documents use. Packs hold data only.

- **Country:** the one in the request is used. `/api/v1/documents/extract` without one finds it per document from a tax number, the currency or the language. When nothing tells, no country is assumed: the rate is taken from the printed tax, and a date that can be read in two ways sends the document to review.
- **Rate:** the one in the request, else the country's standard rate **on the document's date** (Singapore: 7%, 8% from 2023, 9% from 2024). A country without a pack needs an explicit rate; leaving it out, or sending one outside 0-100, returns `400 Bad Request`.
- **Several rates on one invoice** (`TaxByRate`): each line goes to its rate, by the percentage or mark it prints (`8%`, `※`, `ZR`). The tax is worked out with and without tax in the prices and with every rounding the country allows, and has to match the printed tax, total and each rate **exactly**.

| Pack | Covers |
| --- | --- |
| Australia | 10% GST, 29% WET, ABN check |
| Singapore | Dated 7% / 8% / 9% GST, zero-rated and exempt lines, rounding to five cents |
| Japan | 10% and 8% on one invoice, tax rounded up, down or to the nearest yen per rate, T-number check, Japanese labels and dates |
| New Zealand, United Kingdom, United States, Germany, Vietnam, Norway | Rates only, **not checked with the tax office** (marked `*` in the studio) |

Singapore and Japan were tested on synthetic documents only.

Additional specialized processors (`TaxExclusiveNoSubtotal`, `TaxInclusiveNoSubtotal`, and `TaxExclusiveForLiquorUsingBasePrice`) are also available in the UI's **Custom Scenarios** comparator along with configurable per-strategy parameters.

---

## Confidence Scoring

Confidence is evaluated independently in **both phases** so users and downstream systems can tell *whether the PDF was read accurately* separately from *whether the accounting math balanced*.

### Phase 1: Extraction Confidence

Extraction uses two complementary checks:

#### A. Table Detection Confidence (`DetectionConfidence`)
During zero-shot table discovery (`LineItemTableDetector`), each candidate header row is scored by `ColumnAssigner` (one-to-one keyword + sample-value matching where invalid sample values veto bad column assignments) and verified row-by-row with arithmetic (`Quantity * UnitPrice ≈ LineTotal`, allowing GST and discounts):

| Band | Criteria |
| --- | --- |
| **High** | At least **80%** of checkable rows pass arithmetic **and** at least one passing row has `Quantity != 1`. *(Requiring `Quantity != 1` guarantees `UnitPrice` and `LineTotal` columns were not accidentally swapped.)* |
| **Medium** | A header with core fields and item rows was found, but arithmetic could not be checked, mostly failed, or passed only on `Quantity == 1` rows. |
| **Low** | A header with core fields was detected, but no valid item rows were found beneath it. |
| **None** | No line-items table could be located on the page. |

#### B. Extraction Score (`ExtractionScorer`)
When running template/boundary extraction, `ExtractionScorer` produces a normalized `0.00 - 1.00` score against independent page evidence (`PageEvidence`) so an extraction cannot score well merely by agreeing with its own recalculated sums:

| Check | Default Weight | What It Measures |
| --- | ---: | --- |
| **Page Total** | `0.30` | Extracted invoice total matches the printed total detected on the page (within 1% / \$0.02 floor). |
| **Line Count** | `0.20` | `min(extractedLines, detectedLines) / max(extractedLines, detectedLines)` (penalizes both missed and extra rows). |
| **Internal Sums** | `0.10` | Share of internal invoice sums that agree (line sum vs subtotal, subtotal + tax vs total). |
| **Tax ID / ABN** | `0.10` | Extracted supplier tax identifier matches the expected identifier on the page. |
| **Diagnostics** | `0.00` (reported) | `InvoiceNumber`, `RowArithmetic`, and `HeaderFields` completeness are reported in the UI breakdown for auditability. |

*(Each individual check yields `0.0 - 1.0`, or `0.5` neutral when the page has no independent evidence for that check; the final score is the weighted average across active weights.)*

### Phase 2: Processing Confidence (`InvoiceConfidence`)

After a core tax processor reconciles the invoice, `InvoiceConfidence` computes a transparent **`0.00 - 1.00` score** (rounded to 2 decimal places) out of 100 points:

```text
Confidence = 0.40 * LineItemsScore + 0.40 * TaxScore + 0.20 * RoundingScore
```

| Component | Weight | Formula & Behavior |
| --- | ---: | --- |
| **Line Items** | **40%** | `accurateLines / totalLines` (`0` if no line items exist). A line is accurate when its calculated quantity, unit price and total agree with the ones printed on it, to 2 cents on the total. A figure that was not read contradicts nothing, and a discount counts only when the line prints one. |
| **Tax Accuracy** | **40%** | `1 - min(|printedTax - calculatedTax| / max(|printedTax|, |calculatedTax|), 1)` - compares the tax printed on the document with the tax calculated from lines, freight and fees. Valid GST-free invoices (`0` vs `0`) receive full credit rather than `NaN`. |
| **Rounding** | **20%** | `1 - min(|rounding|, 1)` - measures variance between recalculated grand total and printed total. Every **\$0.01** of rounding drift reduces total confidence by `0.002`; variance `>= \$1.00` scores `0` on this component. |

In auto-processed runs, an invoice must satisfy `AcceptedConfidence` (default `1.00`) to clear without manual review.

### Acceptance (`AcceptanceGate`)

The pipeline behind the studio and `/api/v1/documents/extract` accepts an invoice or credit note only when **all** of these hold; otherwise it goes to `ManualReview` with the reasons:

1. A strategy reconciled it with a rounding under `1.00`.
2. Processing confidence is at least `0.80`.
3. The total printed on the page was read, and the reconciled total equals it. A total that could not be read is a failure, not an agreement.
4. The reconciled tax equals the printed tax to within 5 cents, when a tax was read.
5. No line item seen on the page is missing.
6. Every line agrees with the quantity, price and total printed on it. One wrong line is enough to send the document to review.
7. A title says what the document is.
8. The pages tell clearly where the document starts and ends.
9. In a country with several rates, every printed rate applied on the document's date, and the tax printed for each follows from the lines.
10. Without a known country, the date can be read in one way only.

A statement is accepted when its entries lead from the opening to the closing balance and nothing printed on it (running balances, aging) contradicts that. Its confidence is 40% entries read, 40% balance, 20% running balances and aging.

The studio lists the documents of a file with their decisions; the **Decision** tab shows every check behind one.

---

## Tech Stack

### Backend (`.NET 10`)
- **Runtime & Web API:** ASP.NET Core on `.NET 10.0` (`DocumentExtraction.Server`) with Swagger/OpenAPI (dev), configurable CORS, `X-Robots-Tag: noindex, nofollow` middleware, and per-IP fixed-window rate limiting.
- **PDF Geometry Engine:** [`PdfOxide` `0.3.78`](https://www.nuget.org/packages/PdfOxide) - high-performance native Rust PDF parser invoked via P/Invoke through an explicit `IPdfTextReader` abstraction and lifetime-managed native shim.
- **PDF Utilities & Fixtures:** [`PDFsharp` `6.2.4`](https://www.nuget.org/packages/PDFsharp) (MIT) - used for font-width inlining and generating synthetic test invoices.
- **Core Libraries:** `DocumentExtraction.Domain` (entities, DTOs, `FieldSpecCatalog`, `ColumnAssigner`, `LineItemTaxIndicator`), `DocumentExtraction.Pdf` (auto-detect, header detector, template engine, `ExtractionScorer`), and `DocumentExtraction.Processing` (core tax processors, `InvoiceProcessor`, `InvoiceConfidence`), joined by `DocumentExtraction.Pipeline` (PDF in, decision per document out).
- **Serialization & Logging:** `System.Text.Json`, `Newtonsoft.Json` `13.0.3`, `NLog` `6.0.1`, `IMemoryCache` (SHA-256 keyed bounded reader cache, max 16 entries, 5-minute TTL).

### Frontend (`React 19` + `Vite 7`)
- **Framework:** `React 19`, `TypeScript 5.9`, `Vite 7` (`src/document-extraction-client`).
- **UI & Styling:** `Ant Design 5` (`antd` `5.29` + `@ant-design/v5-patch-for-react-19`) and `Tailwind CSS 4`.
- **Interactive PDF Rendering:** `pdfjs-dist` `6.4` - renders PDF pages onto HTML5 canvas with interactive colour-coded bounding boxes and click-and-drag region slicing.
- **State & Networking:** `Zustand 5` and `Axios`.
- **Responsive Layout:** 3-tier `ResizeObserver` layout (Desktop horizontal split, Tablet stacked split, Mobile compact stepper with `PDF & Samples` / `Results & Tables` toggle).

### Build, Container & CI/CD
- **Container:** Multi-stage `Dockerfile` building the React SPA (`node:22-alpine`) and publishing a single-RID **`linux-x64`** `.NET 10` image (stripping multi-OS `PdfOxide` native libraries for a lean container footprint) with an HTTP `/api/health` healthcheck.
- **CI/CD:** GitHub Actions workflow running `dotnet test`, React typecheck + Vite build, and keyless OIDC deployment to Google Cloud Run (`australia-southeast2`).

---

## Project Structure

The solution is `DocumentExtraction.sln`. Each project's namespaces start with the project's name.

| Path | Contents |
| --- | --- |
| `src/DocumentExtraction.Domain` | Entities, DTOs, column and keyword mapping, tax indicators, shared helpers. No dependency on the other projects. |
| `src/DocumentExtraction.Regions` | The region packs, and which one a text points to. |
| `src/DocumentExtraction.Pdf` | PDF reading (`PdfOxide`), table and header detection, template engine, extraction scoring. |
| `src/DocumentExtraction.Processing` | Tax strategies, `InvoiceProcessor`, `InvoiceConfidence`. Strategies are listed by name in `LogicClassResolver`; a new one must be added there. |
| `src/DocumentExtraction.Pipeline` | `DocumentPipeline`: split the file, then extract, reconcile and run `AcceptanceGate` for each document. Any host can call it; it does not depend on the server. |
| `src/DocumentExtraction.Server` | ASP.NET Core API; also serves the built client. |
| `src/document-extraction-client` | React studio and its embeddable component. |
| `tests/DocumentExtraction.Tests` | API, registry, golden regression and evaluation tests, and the generator for the sample PDFs. |

The sample invoices are fictional: suppliers, customers, products, invoice numbers and ABNs are all made up.

---

## API Endpoints

All `/api/v1/*` and `/api/demo/*` routes are rate-limited (`429 Too Many Requests` on burst) and enforce a **10 MB** raw PDF / **15 MB** request body limit:

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/health` | Liveness check (`{ "status": "ok", "service": "invoice-extraction-demo" }`). |
| `POST` | `/api/v1/documents/extract` | One call from a PDF to a decision per document: the printed figures with their positions, the reconciled figures, and `Accepted`, `ManualReview` or `Ignored` with the checks behind it. |
| `POST` | `/api/demo/auto-detect` | Runs zero-shot table & header detection; returns bounding boxes, column grades, and `DetectionConfidence`. |
| `POST` | `/api/demo/auto-extract` | Runs full extraction (engine + detector fallback) on one document: the pages `startPage` to `endPage`, or the first document when left out; returns structured invoices, `ExtractionScore`, and `ExtractedInvoice` JSON. |
| `POST` | `/api/demo/extract-region` | Extracts raw text inside a user-drawn PDF rectangle (PDF point coordinates). |
| `POST` | `/api/demo/process` | Reconciles extracted invoice JSON via Auto (the country's strategies) or custom scenario list; returns `InvoiceConfidence` breakdown. |
| `GET` | `/api/demo/regions` | Lists the countries with their currency and today's rates. |
| `GET` | `/api/demo/core-logics` | Lists all available core reconciliation strategy class names. |
| `GET` | `/api/demo/core-logics/{className}/parameters` | Returns accepted optional parameters and defaults for a specific core strategy. |

---

## Running Locally & Testing

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 22+](https://nodejs.org/)

### 1. Run the test suite
```bash
dotnet test DocumentExtraction.sln
```

The golden tests compare results with the JSON files in `tests/DocumentExtraction.Tests/Golden/Snapshots`. After an intended change, set the environment variable `UPDATE_GOLDEN=1`, run the tests once to rewrite the files, and review the differences before committing.

The evaluation tests (`tests/DocumentExtraction.Tests/Evaluation`) run whole synthetic PDFs against known right answers and report how many are accepted, how many would be **accepted wrongly**, and which fields are right by country and layout. The report is the snapshot `evaluation/synthetic.json`. It includes documents the engine cannot read yet, such as scans and German number formats, so not every case is expected to pass. A wrong accept without a listed cause fails the tests.

Real documents can be measured the same way without adding them to the repository: see `PrivateCorpus` in `EvaluationTests.cs`.

### 2. Run in development mode (hot-reload UI + API)
Start the .NET API (defaults to `http://localhost:5208`):
```bash
dotnet run --project src/DocumentExtraction.Server
```

In a second terminal, start the Vite dev server (proxies `/api` to the .NET server):
```bash
cd src/document-extraction-client
npm install
npm run dev
```

### 3. Run as a single production container
```bash
docker build -t invoice-extraction-studio .
docker run --rm -p 8080:8080 invoice-extraction-studio
```
Then open `http://localhost:8080`.

---

## Embedding & Deployment

The frontend supports two integration modes for portfolio or host-app embedding:

1. **Iframe Embed Mode (`?embed=1`):** Appending `?embed=1` (and optional `&theme=dark|light`) switches the studio into a compact frameless layout and emits height/status events via `window.postMessage`.
2. **Direct React Component Export (`./embed`):** `src/document-extraction-client/src/embed.ts` exports `<InvoiceExtractionStudio />` for direct bundling into another React application.

Environment variables supported by the server:
- `CORS__AllowedOrigins` - Semicolon- or comma-separated list of allowed frontend origins (e.g. `https://tungnguyenviet.com;http://localhost:4321`).
- `RateLimit__PermitsPerMinute` - Per-IP fixed-window request budget (default `60`).

---

## License

Released under the [MIT License](LICENSE).
