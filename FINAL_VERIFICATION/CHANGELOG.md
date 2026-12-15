# CHANGELOG — PHASE 3

- **REQ-09.05**: Corrected `CalculatorPage.SaveClicked` to store `InterestIncludingGst` in `NoteRecord.DebitNoteValue` / `Total`, separating principal, accrued interest, tax, round-off, and combined outstanding.
- **Data Migration**: Added `DataStore.MigrateLegacyNotes` (`SchemaVersion = 2`) with safe snapshot recalculation, FY backfill, and `NeedsManualReview` flagging.
- **REQ-04.04 & REQ-04.06**: Added statutory pre-issuance validation in `SaveClicked` and full customer default application (`DefaultGstPercent`, `TaxTreatment`, switch-reset) in `AutoPopulateCustomer`.
- **REQ-07.06 & REQ-10.04**: Added per-invoice GST rates & treatments in `BillInput`/`InterestEngine.Multi`, rate-wise consolidation in `TaxBreakdowns`, and Detailed Multi-Invoice Schedule in `PdfRenderer`.
- **REQ-11.01**: Added `RecordInterestPayment`, `ReverseInterestPayment`, and `Record Payment` UI in `RegisterPage`.
- **REQ-05.02**: Added `UseFinancialYearReset` (1 Apr – 31 Mar) in Settings and `DataStore.NextAvailableNumber`.
- **REQ-13.02 & REQ-06.05**: Fixed `DD/MM/YYYY` formatting in `CreateRegisterReport`, added explicit `Actual/365: End − Start` methodology disclosure, and made table columns width-proportional for `20mm` letterhead margins.
- **Advance Payments**: Added `AllowAdvanceAllocation` / `PaymentInput.IsAdvance` support without allowing negative interest days.
