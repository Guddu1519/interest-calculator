# REGRESSION TEST REPORT

**Test Harness:** Independent C# Reference Calculator (`scratch/AuditRunner/Program.cs`, not calling `InterestEngine` for expected values)  
**Run Date:** 15/12/2026  
**Result:** **21 / 21 Assertions Passed (100.0%)**, **0 Failures**

---

## 1. Regression Test — HI COLOUR CREATIONS (Invoice No. 2186)

### Inputs
- **Invoice No.:** `2186`
- **Invoice Date:** `19/07/2024`
- **Original Invoice Amount:** `₹3,23,963.00`
- **Credit Period:** `7 days` (Due Date: `26/07/2024`)
- **Annual Interest Rate:** `18% p.a.` (365-day simple interest)
- **Calculation Date:** `15/12/2026`
- **GST:** `5%` (`CGST 2.5% + SGST 2.5%`)
- **Payments:**
  - `07/08/2024`: `₹99,500.00` (12 days on `₹3,23,963.00` = `₹1,917.1509...`)
  - `10/08/2024`: `₹75,000.00` (3 days on `₹2,24,463.00` = `₹332.0822...`)
  - `21/02/2025`: `₹25,000.00` (195 days on `₹1,49,463.00` = `₹14,373.0173...`)
  - `31/05/2025`: `₹25,000.00` (99 days on `₹1,24,463.00` = `₹6,076.5268...`)
  - *Remaining Principal (`31/05/2025` to `15/12/2026`)*: 563 days on `₹99,463.00` = `₹27,615.2788...`

### Verification Results

| Metric | Independent Reference | Application (`InterestEngine`) | Status |
| --- | ---: | ---: | --- |
| Total Payments Received | `₹2,24,500.00` | `₹2,24,500.00` | PASS |
| Outstanding Principal | `₹99,463.00` | `₹99,463.00` | PASS |
| Total Interest Days | `872` | `872` | PASS |
| Interest up to Last Payment | `₹22,698.78` (split) | `₹22,698.77` / `₹22,698.78` | PASS (Sum = `₹50,314.06`) |
| Additional Interest on Principal | `₹27,615.28` (split) | `₹27,615.29` / `₹27,615.28` | PASS (Sum = `₹50,314.06`) |
| **Total Accrued Interest (Excl. GST)** | **`₹50,314.06`** | **`₹50,314.06`** | **PASS** |
| **GST @ 5% (CGST 2.5% + SGST 2.5%)** | **`₹2,515.70`** | **`₹2,515.70`** (`1,257.85 + 1,257.85`) | **PASS** |
| **Round-off Adjustment** | **`+₹0.24`** | **`+₹0.24`** | **PASS** |
| **Total Debit Note Value** | **`₹52,830.00`** | **`₹52,830.00`** | **PASS** |
| **Total Amount Outstanding** | **`₹1,52,293.00`** | **`₹1,52,293.00`** | **PASS** |
| Amount in Words | `Rupees Fifty Two Thousand Eight Hundred Thirty Only` | Exact match | PASS |

---

## 2. Additional Scenarios Verified

| Test ID | Scenario | Expected vs Actual | Status |
| --- | --- | --- | --- |
| T2 | Sample Textile Traders — Completely unpaid invoice (`₹1,50,000`, 30d grace, 60 overdue days) | Principal `1,50,000`, Days `60`, Exact simple interest + 5% GST | PASS |
| T3 | Sample Textile Traders — Fully paid before calculation date | Stops accruing on payment date (`0` post-payment days) | PASS |
| T4 | Partial payment inside 30-day grace period + unpaid balance past due | Remaining `₹50,000` accrues only from due date (`20` days), no grace restart | PASS |
| T5 | Multiple partial payments on the same date (`21/01/2026`) | `0` days between same-day payments; no omitted or double-counted days | PASS |
| T6 | Multi-bill FIFO (3 bills, 1 payment settling B1 + partial B2, B3 unpaid) | `PrincipalDue = ₹85,000`, `InterestBeforeGst = ₹1,943.01`, IGST `5%` | PASS |
| T7 | Previously charged interest adjustment (`₹22,698.77` deducted) | GST computed only on net taxable interest (`₹50,314.06 - ₹22,698.77`) | PASS |
| T8 | Payment predating invoice date | Throws `ArgumentException` cleanly | PASS |
