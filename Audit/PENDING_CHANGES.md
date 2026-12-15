# PENDING CHANGES (PRIORITIZED REMEDIATION BACKLOG)

Listed strictly in order of priority: **Critical → High → Medium → Low**.

---

## Critical
1. **`REQ-09.05` — Fix `NoteRecord.Total` vs Debit Note Value in Register & Customer Statement PDFs**
   - **File:** `Source/Views/CalculatorPage.xaml.cs` (`SaveClicked`), `Source/PdfRenderer.cs` (`CreatePartyStatement`, `CreateRegisterReport`), `Source/Views/RegisterPage.xaml.cs`.
   - **Issue:** `SaveNote` currently stores `_calculation.NetPayable` (`₹1,52,293.00`, which includes unpaid invoice principal) into `NoteRecord.Total`. As a result, `CreatePartyStatement` and `CreateRegisterReport` print `₹1,52,293.00` under `"Debit Note Value (₹)"` instead of `₹52,830.00` (`InterestIncludingGst`).
   - **Action:** Store `DebitNoteValue` (`InterestIncludingGst`) separately from `CombinedOutstanding` (`NetPayable`), and display `Debit Note Value` accurately in Register & Customer Statements.

---

## High
2. **`REQ-04.04` — Mandatory Statutory Validation Before Formal Debit Note Issuance**
   - **File:** `Source/Views/CalculatorPage.xaml.cs` (`SaveClicked`).
   - **Action:** Validate Seller GSTIN, Seller State/Code, Customer Billing Address, and Customer State/Code (or explicit Unregistered status) before allowing formal Debit Note issuance (while keeping non-posting Calculation Statements unrestricted).
3. **`REQ-07.06` — Multi-Bill Detailed Interest Calculation Schedule**
   - **File:** `Source/PdfRenderer.cs` (`DrawMultiInvoiceTables`).
   - **Action:** Add an optional/continuation-page Detailed Interest Calculation Schedule (`result.Rows`) for multi-bill Debit Notes and Calculation Statements so customers can verify every period-by-period line.
4. **`REQ-10.04` — Per-Invoice / Tax-Rate-Wise GST Consolidation in Multi-Bill Mode**
   - **File:** `Source/CalculatorModels.cs` (`BillInput`), `Source/InterestEngine.cs` (`Multi`), `Source/Views/CalculatorPage.xaml.cs`.
   - **Action:** Support per-bill GST rates when invoices in a single multi-bill note attract different GST rates, consolidating tax rate-wise.

---

## Medium
5. **`REQ-13.02` — Consistent `DD/MM/YYYY` Date Formatting in Register Report PDF**
   - **File:** `Source/PdfRenderer.cs` (`CreateRegisterReport`).
   - **Action:** Format `n.Date` via `ToPdfDateStr(n.Date)` so Register PDF uses `DD/MM/YYYY` consistently.
6. **`REQ-04.06` — Auto-Apply Customer `DefaultGstPercent` and `TaxTreatment`**
   - **File:** `Source/Views/CalculatorPage.xaml.cs` (`AutoPopulateCustomer`).
   - **Action:** Populate `GstBox` and `TaxTreatmentBox` from the saved customer profile when selected.
7. **`REQ-11.01` — UI to Record Partial Interest Receipts (`AmountReceived`) on Issued Debit Notes**
   - **File:** `Source/Views/RegisterPage.xaml.cs`.
   - **Action:** Add a `"Record Payment"` action next to `Settled` toggle so partial receipts update `NoteRecord.AmountReceived` and `OutstandingInterestBalance`.
8. **`REQ-05.02` — Financial-Year-Wise Auto-Resetting Sequence Option**
   - **File:** `Source/DataStore.cs` (`NextAvailableNumber`).
   - **Action:** Optionally scope auto-numbering per `FinancialYear` (`2026-27`).
9. **`REQ-10.06` — Rule 53(1A) Place of Supply & E-Invoice Readiness Fields**
   - **File:** `Source/PdfRenderer.cs`, `Source/CalculatorModels.cs`.
   - **Action:** Add explicit Place of Supply line and optional IRN/Ack No./Date fields for e-invoicing.
10. **`REQ-14.03` / `REQ-14.04` / `REQ-18.03` — Verification of Untested Paths**
    - Visually test a 25+ row multi-page continuation PDF, `LetterheadMode = true` margins, and run an interactive WinUI + physical printer walkthrough.

---

## Low
11. **`REQ-06.05` — Explicit Date-Counting Convention Text**
    - **File:** `Source/PdfRenderer.cs` (`RenderDocumentIntoPdf`).
    - **Action:** Append `Days = End Date − Start Date (Actual/365)` to the methodology bar.
12. **`REQ-14.06` — Native Wide A5 Landscape Layout Optimization**
    - **File:** `Source/PdfRenderer.cs` (`ComposeScaledLayout`).
    - **Action:** Optimize A5 Landscape geometry instead of uniform A4 scaling.
13. **`REQ-08.02` / `REQ-08.03` — Optional Payment Reference & Mode Columns**
    - **File:** `Source/CalculatorModels.cs`, `Source/Views/CalculatorPage.xaml.cs`, `Source/PdfRenderer.cs`.
    - **Action:** Add optional `Reference` and `Mode` fields to `PaymentInput` and Payment History table.
