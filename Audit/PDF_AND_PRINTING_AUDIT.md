# PDF AND PRINTING AUDIT

**Scope:** Visual and structural inspection of 8 generated PDFs across all supported document types and print layouts.

---

## 1. Inspected PDFs

| File | Document Type | Layout | Visual Result |
| --- | --- | --- | --- |
| `01_HI_COLOUR_DebitNote_A4.pdf` | Interest Debit Note (Customer + Office Copy) | A4 Portrait | Clean, sharp, zero overlap, exact `₹52,830.00` vs `₹1,52,293.00`, `₹` renders cleanly |
| `02_HI_COLOUR_CalcStatement_A4.pdf` | Interest Calculation Statement | A4 Portrait | Non-posting banner visible, no DN number consumed, identical math |
| `03_HI_COLOUR_DebitNote_A5Landscape.pdf` | Interest Debit Note | A5 Landscape | Legible and unclipped; proportional scaling leaves wide side margins |
| `04_HI_COLOUR_DebitNote_DualA5onA4.pdf` | Interest Debit Note (2-up) | 2× A5 on A4 Portrait | Customer Copy top, dashed cutting guide center, Office Copy bottom |
| `05_MultiBill_DebitNote_A4.pdf` | Multi-Bill Interest Debit Note | A4 Portrait | Consolidated FIFO table + Payment History + IGST breakdown clean |
| `06_UnpaidInvoice_DebitNote_A4.pdf` | Unpaid Invoice (Missing Customer Info) | A4 Portrait | Blank address/GSTIN omitted cleanly with no empty labels |
| `07_CustomerOutstandingStatement.pdf` | Customer Outstanding Statement | A4 Portrait | Clean layout; **defect found** in `Debit Note Value` column (`REQ-09.05`) |
| `08_InterestRegisterReport.pdf` | Interest Debit Note Register | A4 Portrait | Clean layout; **defects found** in Date format (`REQ-13.02`) & DN Value (`REQ-09.05`) |

---

## 2. Specific Defects Observed During Visual Inspection

1. **Register & Statement `Debit Note Value` Column (`REQ-09.05`)**:
   - `07_CustomerOutstandingStatement.pdf` and `08_InterestRegisterReport.pdf` display `1,52,293.00` (combined invoice + interest outstanding) under `Debit Note Value (₹)` because `CalculatorPage.SaveClicked` stores `_calculation.NetPayable` into `NoteRecord.Total`.
   - **Fix needed:** Store `_calculation.InterestIncludingGst` as the Debit Note Value (or display `Interest + Tax` separately from `Combined Outstanding`).
2. **Register Report Date Format (`REQ-13.02`)**:
   - `08_InterestRegisterReport.pdf` prints `15-12-2026` (hyphens) instead of `15/12/2026` (`DD/MM/YYYY`) because it renders raw `n.Date` without `ToPdfDateStr`.
3. **Multi-Bill Per-Period Schedule (`REQ-07.06`)**:
   - `05_MultiBill_DebitNote_A4.pdf` prints the bill-wise summary and payment history, but does not include a detailed per-period calculation schedule (`result.Rows`).
4. **A5 Landscape Scaling (`REQ-14.06`)**:
   - `03_HI_COLOUR_DebitNote_A5Landscape.pdf` scales A4 portrait down proportionally into A5 landscape, leaving unused horizontal space on left/right.
5. **Untested Multi-Page Continuation (`REQ-14.04`) & Letterhead Mode (`REQ-14.03`)**:
   - Single-page layouts were visually verified; 25+ row multi-page continuation and `LetterheadMode = true` were not visually rendered in this batch.
