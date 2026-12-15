# REGRESSION TEST REPORT V2

**Test Suite:** `Phase3Verify` (Independent Reference Calculator + DataStore Persistence + PDF Generation)  
**Execution Log:** [test_execution_log.txt](file:///C:/Users/GARVIT%20SEMLANI/Documents/Codex/2026-11-29/referenced-chatgpt-conversation-this-is-an/outputs/Interest%20Calculator%20Windows%20App/FINAL_VERIFICATION/test_execution_log.txt)  
**Result:** **30 / 30 Checks Passed (100.0%)**, **0 Failures**, **0 Regressions**

## Mandatory Regression Test 1 — HI COLOUR CREATIONS
- Principal outstanding: `₹99,463.00` (PASS)
- Accrued interest (Excl. GST): `₹50,314.06` (PASS)
- GST @ 5% (`CGST 2.5% + SGST 2.5%`): `₹2,515.70` (PASS)
- Rounded Debit Note Value: `₹52,830.00` (PASS)
- Combined Outstanding: `₹1,52,293.00` (PASS)

## Mandatory Regression Test 2 — Sample Textile Traders
- Principal outstanding: `₹75,000.00` (PASS)
- Accrued interest (Excl. GST): `₹2,115.62` (PASS)
- Rounded interest incl. GST (5%): `₹2,221.00` (PASS)
- Combined Outstanding: `₹77,221.00` (PASS)

## Additional Tests Passed
- **Test 3 — Mixed Invoice-Wise GST Rates (`5% CGST+SGST` + `12% IGST` + `0% Exempt`)**: `3` tax breakdown groups reconciling to `TotalTax = ₹184.69` (PASS)
- **Test 4 — Genuine Advance Payment Before Invoice Date**: `₹40,000` advance reduced principal to `₹60,000` with `0` negative days, `Interest = ₹532.60` (PASS)
- **Test 5 — Migration, Receipts, Reversal, Duplicate Guard, FY Reset, Cancellation & Restart Persistence**: All assertions passed (PASS)
- **Test 6 — 9 Sample PDFs Generated**: All 9 PDFs generated without error (PASS)
