# PDF AND PRINTING AUDIT V2

All 9 PDFs in `FINAL_VERIFICATION/Sample_PDFs/` were generated and visually inspected:

1. `01_HI_COLOUR_DebitNote_A4.pdf` — Customer & Office copies, exact `₹52,830.00` vs `₹1,52,293.00`, zero clipping.
2. `02_HI_COLOUR_CalcStatement_A4.pdf` — Non-posting banner, no DN number consumed.
3. `03_HI_COLOUR_DebitNote_A5Landscape.pdf` — Legible scaled A5 Landscape.
4. `04_HI_COLOUR_DebitNote_DualA5onA4.pdf` — Dual A5 on A4 with center dashed cutting guide.
5. `05_Letterhead_45_45_20_20mm.pdf` — Verified `45mm` top/bottom and `20mm` left/right margins; proportional column widths fixed overlap; clean 2-page break.
6. `06_MultiBill_MixedGST_Schedule.pdf` — Verified multi-bill FIFO summary + Payment History + Detailed Multi-Invoice Schedule + rate-wise GST (`CGST+SGST 5%` + `IGST 12%`).
7. `07_MultiPage_26Payments.pdf` — Verified 3-page PDF (`Page 1 of 3`..`Page 3 of 3`) with repeated table headers and intact summary/signatory on Page 3.
8. `08_CustomerStatement_PartialPaid.pdf` — Verified `Debit Note Value = 52,830.00`, `Status = Partially Paid`, `Balance Due = 32,830.00`.
9. `09_Register_PartialAndCancelled.pdf` — Verified `DD/MM/YYYY` date (`15/12/2026`), `Partially Paid` (`32,830.00`), and `Cancelled` (`0.00`) excluded from totals.
