# DATA MIGRATION REPORT

## Backup Created
- Pre-Phase 3 backup stored under `Backups\PrePhase3_<timestamp>\` containing `Source` and `TestData`.

## Migration Logic (`DataStore.MigrateLegacyNotes`, `SchemaVersion` 0/1 → 2)
- On load, any `NoteRecord` with `SchemaVersion < 2` is recalculated deterministically via `DataStore.RecalculateFromSnapshot(note.Data)`:
  - **When recalculation succeeds:** Populates `DebitNoteValue = calc.InterestIncludingGst`, `Total = calc.InterestIncludingGst`, `PrincipalOutstanding = calc.PrincipalDue`, `AccruedInterest = calc.InterestBeforeGst`, `TaxAmount = calc.GstOnInterest`, `RoundOffAdjustment = calc.InterestRoundOff`, `CombinedOutstanding = calc.NetPayable`, backfills `FinancialYear`, and appends a timestamped entry to `AuditTrail`.
  - **When recalculation fails (corrupt/incomplete snapshot):** Does **not** overwrite `Total`; sets `NeedsManualReview = true`, records `ReviewReason`, and appends a warning to `AuditTrail`.
- **Verified:** Tested in `Phase3Verify` Test 5 against both a contaminated v1 record (`Total = 152,293` → migrated to `DN Value = 52,830`, `Principal = 99,463`) and a corrupt snapshot (`Total = 9,999` preserved, `NeedsManualReview = true`).
