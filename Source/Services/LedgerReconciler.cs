namespace InterestCalculatorNative;

public static class LedgerReconciler
{
    public static LedgerAnalysisResult Analyze(
        ParsedLedgerRaw raw,
        decimal? openingBalanceOverride = null,
        Dictionary<Guid, LedgerManualOverride>? overrides = null)
    {
        var effectiveOverrides = overrides is not null
            ? new Dictionary<Guid, LedgerManualOverride>(overrides)
            : new Dictionary<Guid, LedgerManualOverride>();

        var txs = raw.Transactions.Select(CloneTransaction).ToList();
        var diagnostics = new List<LedgerDiagnostic>(raw.Diagnostics);
        var orphaned = new List<LedgerOrphanedLine>(raw.OrphanedLines);

        var openingBalance = openingBalanceOverride ?? raw.DetectedOpeningBalance ?? 0m;

        // Step 7: Calculate original ledger running balances and verify supplied balances.
        decimal origRunning = openingBalance;
        var balanceMismatches = 0;
        foreach (var tx in txs)
        {
            origRunning += tx.Debit - tx.Credit;
            tx.OriginalCalculatedBalance = origRunning;
            if (tx.SuppliedBalance.HasValue)
            {
                var diff = origRunning - tx.SuppliedBalance.Value;
                tx.BalanceDifference = diff;
                if (diff != 0m)
                {
                    balanceMismatches++;
                    tx.Status = LedgerTransactionStatus.RequiresReview;
                    tx.Reason = $"Balance mismatch at row {tx.StartRow}: calculated {FormatBalance(origRunning)}, ledger shows {FormatBalance(tx.SuppliedBalance.Value)} (diff {Format.Money(Math.Abs(diff))}).";
                    diagnostics.Add(new LedgerDiagnostic("Error", tx.StartRow, "BALANCE_MISMATCH", tx.Reason));
                }
            }
        }

        // Step 8 & 9: Detect repeated blocks and single-row duplicates BEFORE cheque return matching.
        DetectDuplicateBlocks(txs);
        DetectSingleRowDuplicates(txs);
        ResolveRedundantOrphanedNarrations(txs, orphaned, diagnostics);

        // Apply early duplicate/restore manual overrides before cheque matching if any.
        ApplyPreMatchOverrides(txs, effectiveOverrides);

        // Step 10 & 11: Identify cheque return candidates and perform 1-to-1 matching on non-duplicate rows.
        var pairCount = MatchChequeReturns(txs, effectiveOverrides);

        // Step 12: Apply remaining manual overrides, pre-bill advance checks, and opening balance checks.
        ApplyPostMatchOverrides(txs, effectiveOverrides);
        FlagPreBillPayments(txs, effectiveOverrides, diagnostics);

        if (openingBalance > 0m && txs.Any(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.BankReceipt))
        {
            diagnostics.Add(new LedgerDiagnostic(
                "Warning",
                null,
                "OPENING_DR_FIFO",
                $"Opening DR balance of {Format.Money(openingBalance)} is used for reconciliation only. Verify whether prior-period bills affect FIFO payment allocation."));
        }

        // Step 13: Calculate effective interest balances across valid sales & payments.
        decimal effRunning = openingBalance;
        foreach (var tx in txs)
        {
            if (tx.IsIncludedInEffective)
                effRunning += tx.Debit - tx.Credit;
            tx.EffectiveCalculatedBalance = effRunning;
        }

        // Step 14: Build summary & reconciliation totals.
        var dupTxs = txs.Where(t => t.Status == LedgerTransactionStatus.ExcludedDuplicate).ToList();
        var postDupTxs = txs.Where(t => t.Status != LedgerTransactionStatus.ExcludedDuplicate).ToList();
        var chqExcludedTxs = txs.Where(t => t.Status == LedgerTransactionStatus.ExcludedChequeReturn).ToList();
        var validSales = txs.Where(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.SalesInvoice).ToList();
        var validPayments = txs.Where(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.BankReceipt).ToList();
        var unresolvedCount = txs.Count(t => t.Status == LedgerTransactionStatus.RequiresReview);
        var unackOrphaned = orphaned.Count(o => !o.IsAcknowledged);

        var rawTotalDebit = txs.Sum(t => t.Debit);
        var rawTotalCredit = txs.Sum(t => t.Credit);
        var postDupDebit = postDupTxs.Sum(t => t.Debit);
        var postDupCredit = postDupTxs.Sum(t => t.Credit);
        var totalSales = validSales.Sum(t => t.Debit);
        var totalPayments = validPayments.Sum(t => t.Credit);

        var summary = new LedgerAnalysisSummary
        {
            OriginalDatedTransactions = txs.Count,
            RawTotalDebit = rawTotalDebit,
            RawTotalCredit = rawTotalCredit,
            RawClosingBalance = openingBalance + rawTotalDebit - rawTotalCredit,

            DuplicateCount = dupTxs.Count,
            TransactionsAfterDuplicateRemoval = postDupTxs.Count,
            PostDuplicateDebit = postDupDebit,
            PostDuplicateCredit = postDupCredit,
            PostDuplicateClosingBalance = openingBalance + postDupDebit - postDupCredit,

            UniqueChequeReturnPairs = pairCount,
            ChequeReturnEntriesExcluded = chqExcludedTxs.Count,
            ExcludedChequeAmount = chqExcludedTxs.Where(t => t.Debit > 0m).Sum(t => t.Debit),

            FinalEffectiveTransactions = validSales.Count + validPayments.Count,
            ValidSalesInvoices = validSales.Count,
            ValidPayments = validPayments.Count,
            TotalSales = totalSales,
            TotalPayments = totalPayments,
            EffectiveClosingBalance = openingBalance + totalSales - totalPayments,

            OpeningBalance = openingBalance,
            HasOpeningBalanceRow = raw.HasOpeningBalanceRow,
            HasSuppliedBalances = raw.HasSuppliedBalances,
            BalanceMismatchCount = balanceMismatches,
            UnresolvedCount = unresolvedCount,
            OrphanedNarrationCount = unackOrphaned,
            CanConfirmImport = balanceMismatches == 0 && unresolvedCount == 0 && unackOrphaned == 0 && validSales.Count > 0
        };

        return new LedgerAnalysisResult
        {
            Raw = raw,
            Transactions = txs,
            OrphanedLines = orphaned,
            Summary = summary,
            Diagnostics = diagnostics,
            Overrides = effectiveOverrides
        };
    }

    private static void DetectDuplicateBlocks(List<LedgerTransaction> txs)
    {
        var n = txs.Count;
        if (n < 4) return;

        var sigs = txs.Select(BuildSignature).ToArray();
        var excluded = new bool[n];

        for (var i = 0; i < n; i++)
        {
            if (excluded[i]) continue;

            var bestLen = 0;
            var bestSrcStart = -1;

            for (var prev = 0; prev < i; prev++)
            {
                if (excluded[prev] || sigs[prev] != sigs[i]) continue;

                var len = 0;
                while (prev + len < i && i + len < n && !excluded[prev + len] && !excluded[i + len] && sigs[prev + len] == sigs[i + len])
                    len++;

                if (len >= 2 && len > bestLen)
                {
                    bestLen = len;
                    bestSrcStart = prev;
                }
            }

            if (bestLen >= 2)
            {
                var srcStartRow = txs[bestSrcStart].StartRow;
                var srcEndRow = txs[bestSrcStart + bestLen - 1].EndRow;
                for (var k = 0; k < bestLen; k++)
                {
                    var dup = txs[i + k];
                    excluded[i + k] = true;
                    dup.Status = LedgerTransactionStatus.ExcludedDuplicate;
                    dup.DuplicateOfRow = txs[bestSrcStart + k].StartRow;
                    dup.Reason = $"Part of repeated copy-paste block matching rows {srcStartRow}–{srcEndRow}.";
                    dup.AuditTrail.Add($"Excluded as duplicate block (matches row {txs[bestSrcStart + k].StartRow}).");
                }
                i += bestLen - 1;
            }
        }
    }

    private static void DetectSingleRowDuplicates(List<LedgerTransaction> txs)
    {
        var seenInvoices = new Dictionary<string, LedgerTransaction>(StringComparer.OrdinalIgnoreCase);
        var seenRefReceipts = new Dictionary<string, LedgerTransaction>(StringComparer.OrdinalIgnoreCase);
        var seenExactDateAmt = new Dictionary<string, LedgerTransaction>(StringComparer.OrdinalIgnoreCase);

        foreach (var tx in txs)
        {
            if (tx.Status == LedgerTransactionStatus.ExcludedDuplicate || tx.Status == LedgerTransactionStatus.ExcludedNonInterest)
                continue;

            if (tx.Category == LedgerTransactionCategory.SalesInvoice && !string.IsNullOrWhiteSpace(tx.InvoiceNumber))
            {
                var invKey = $"{tx.FinancialYear}|{tx.InvoiceNumber}|{tx.Debit:F2}";
                if (seenInvoices.TryGetValue(invKey, out var firstInv))
                {
                    if (firstInv.Date == tx.Date)
                    {
                        tx.Status = LedgerTransactionStatus.ExcludedDuplicate;
                        tx.DuplicateOfRow = firstInv.StartRow;
                        tx.Reason = $"Duplicate Sales Invoice #{tx.InvoiceNumber} ({tx.FinancialYear}) matching row {firstInv.StartRow}.";
                    }
                    else
                    {
                        tx.Status = LedgerTransactionStatus.RequiresReview;
                        tx.DuplicateOfRow = firstInv.StartRow;
                        tx.Reason = $"Same invoice #{tx.InvoiceNumber} & amount in {tx.FinancialYear} on different date (row {firstInv.StartRow}) — verify.";
                    }
                    tx.AuditTrail.Add(tx.Reason);
                    continue;
                }
                seenInvoices[invKey] = tx;
            }
            else if (tx.Category == LedgerTransactionCategory.BankReceipt && tx.Credit > 0m)
            {
                var dir = tx.Credit > 0m ? "CR" : "DR";
                var refToken = !string.IsNullOrWhiteSpace(tx.ChequeNumber) ? $"CHQ:{tx.ChequeNumber}" : tx.Reference;
                if (!string.IsNullOrWhiteSpace(refToken))
                {
                    var refKey = $"{tx.Date:yyyyMMdd}|{tx.VoucherType}|{dir}|{tx.Credit:F2}|{refToken}";
                    if (seenRefReceipts.TryGetValue(refKey, out var firstRef))
                    {
                        tx.Status = LedgerTransactionStatus.ExcludedDuplicate;
                        tx.DuplicateOfRow = firstRef.StartRow;
                        tx.Reason = $"Duplicate receipt ({refToken}, {Format.Money(tx.Credit)}) matching row {firstRef.StartRow}.";
                        tx.AuditTrail.Add(tx.Reason);
                        continue;
                    }
                    seenRefReceipts[refKey] = tx;
                }
                else
                {
                    var amtKey = $"{tx.Date:yyyyMMdd}|{tx.VoucherType}|{dir}|{tx.Credit:F2}";
                    if (seenExactDateAmt.TryGetValue(amtKey, out var firstAmt))
                    {
                        tx.Status = LedgerTransactionStatus.RequiresReview;
                        tx.DuplicateOfRow = firstAmt.StartRow;
                        tx.Reason = $"Same date & amount as row {firstAmt.StartRow} without cheque/reference — verify not duplicate.";
                        tx.AuditTrail.Add(tx.Reason);
                        continue;
                    }
                    seenExactDateAmt[amtKey] = tx;
                }
            }
        }
    }

    private static int MatchChequeReturns(List<LedgerTransaction> txs, Dictionary<Guid, LedgerManualOverride> overrides)
    {
        var matchedPairCount = 0;
        var matchedIds = new HashSet<Guid>();

        // Honor explicit manual MatchWithDeposit overrides first.
        foreach (var tx in txs)
        {
            if (!overrides.TryGetValue(tx.RowId, out var ov) || ov.Action != LedgerOverrideAction.MatchWithDeposit || ov.TargetRowId is null)
                continue;
            var dep = txs.FirstOrDefault(t => t.RowId == ov.TargetRowId.Value);
            if (dep is null || matchedIds.Contains(tx.RowId) || matchedIds.Contains(dep.RowId)) continue;
            if (dep.Date > tx.Date) continue;

            var pairId = Guid.NewGuid();
            matchedIds.Add(tx.RowId);
            matchedIds.Add(dep.RowId);
            tx.MatchedPairId = pairId;
            dep.MatchedPairId = pairId;
            tx.Status = LedgerTransactionStatus.ExcludedChequeReturn;
            dep.Status = LedgerTransactionStatus.ExcludedChequeReturn;
            tx.Reason = $"Manually matched cheque return with deposit on row {dep.StartRow}.";
            dep.Reason = $"Manually matched failed deposit with return on row {tx.StartRow}.";
            matchedPairCount++;
        }

        var returnCandidates = txs
            .Where(t => !matchedIds.Contains(t.RowId)
                && t.Status != LedgerTransactionStatus.ExcludedDuplicate
                && t.Status != LedgerTransactionStatus.ExcludedNonInterest
                && !(overrides.TryGetValue(t.RowId, out var ov) && ov.Action == LedgerOverrideAction.Unmatch)
                && (t.Category == LedgerTransactionCategory.ChequeReturn
                    || (overrides.TryGetValue(t.RowId, out var ov2) && ov2.Action == LedgerOverrideAction.MarkAsChequeReturn)))
            .ToList();

        var depositCandidates = txs
            .Where(t => !matchedIds.Contains(t.RowId)
                && t.Status != LedgerTransactionStatus.ExcludedDuplicate
                && t.Status != LedgerTransactionStatus.ExcludedNonInterest
                && t.Category == LedgerTransactionCategory.BankReceipt
                && t.Credit > 0m)
            .ToList();

        foreach (var ret in returnCandidates)
        {
            if (string.IsNullOrWhiteSpace(ret.ChequeNumber))
            {
                ret.Status = LedgerTransactionStatus.RequiresReview;
                ret.Reason = $"Cheque return ({Format.Money(ret.Debit)}) missing cheque number — cannot auto-match safely; review manually.";
                ret.AuditTrail.Add(ret.Reason);
                continue;
            }

            var eligible = new List<(LedgerTransaction Dep, int Score)>();

            foreach (var dep in depositCandidates)
            {
                if (matchedIds.Contains(dep.RowId)) continue;
                if (dep.Credit != ret.Debit) continue;
                if (dep.Date > ret.Date) continue; // Hard rule: never match a return against a future-dated deposit.
                if (string.IsNullOrWhiteSpace(dep.ChequeNumber)) continue;
                if (!string.Equals(dep.ChequeNumber, ret.ChequeNumber, StringComparison.OrdinalIgnoreCase)) continue;

                // If both have distinct explicit bank names, require compatible bank identity.
                if (!string.IsNullOrWhiteSpace(dep.BankName) && !string.IsNullOrWhiteSpace(ret.BankName) &&
                    !string.Equals(dep.BankName, ret.BankName, StringComparison.OrdinalIgnoreCase))
                    continue;

                var score = 100;
                if (!string.IsNullOrWhiteSpace(dep.BankName) && string.Equals(dep.BankName, ret.BankName, StringComparison.OrdinalIgnoreCase))
                    score += 25;
                else if (string.Equals(dep.Particulars, ret.Particulars, StringComparison.OrdinalIgnoreCase))
                    score += 15;

                var daysApart = ret.Date.DayNumber - dep.Date.DayNumber;
                if (daysApart == 0)
                    score += dep.StartRow < ret.StartRow ? 25 : 20; // Supports both orders on same day.
                else if (daysApart <= 7)
                    score += 15;
                else if (daysApart <= 30)
                    score += 5;

                if (dep.SuppliedBalance.HasValue && ret.SuppliedBalance.HasValue &&
                    ret.SuppliedBalance.Value - dep.SuppliedBalance.Value == ret.Debit)
                {
                    score += 10;
                }

                eligible.Add((dep, score));
            }

            var bestDep = (LedgerTransaction?)null;
            var isAmbiguous = false;
            if (eligible.Count > 0)
            {
                var topScore = eligible.Max(e => e.Score);
                var topMatches = eligible.Where(e => e.Score == topScore).ToList();
                if (topMatches.Count == 1)
                    bestDep = topMatches[0].Dep;
                else
                    isAmbiguous = true;
            }

            if (bestDep is not null)
            {
                var pairId = Guid.NewGuid();
                matchedIds.Add(ret.RowId);
                matchedIds.Add(bestDep.RowId);
                ret.MatchedPairId = pairId;
                bestDep.MatchedPairId = pairId;

                var chqLabel = ret.ChequeNumber;
                ret.Status = LedgerTransactionStatus.ExcludedChequeReturn;
                bestDep.Status = LedgerTransactionStatus.ExcludedChequeReturn;
                ret.Reason = $"Cheque return (Ch No. {chqLabel}) matched 1-to-1 with deposit at row {bestDep.StartRow} ({Format.PdfDate(bestDep.Date)}).";
                bestDep.Reason = $"Failed cheque deposit (Ch No. {chqLabel}) matched 1-to-1 with return at row {ret.StartRow} ({Format.PdfDate(ret.Date)}).";
                ret.AuditTrail.Add(ret.Reason);
                bestDep.AuditTrail.Add(bestDep.Reason);
                matchedPairCount++;
            }
            else
            {
                ret.Status = LedgerTransactionStatus.RequiresReview;
                ret.Reason = isAmbiguous
                    ? $"Ambiguous cheque return (Ch No. {ret.ChequeNumber}, {Format.Money(ret.Debit)}) — multiple equally plausible deposits found."
                    : $"Unmatched cheque return (Ch No. {ret.ChequeNumber}, {Format.Money(ret.Debit)}) — no corresponding prior/same-day deposit found.";
                ret.AuditTrail.Add(ret.Reason);
            }
        }

        return matchedPairCount;
    }

    private static void ResolveRedundantOrphanedNarrations(
        List<LedgerTransaction> txs,
        List<LedgerOrphanedLine> orphaned,
        List<LedgerDiagnostic> diagnostics)
    {
        if (orphaned.Count == 0) return;

        var priorNarrationLines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tx in txs.Where(t => t.Status == LedgerTransactionStatus.Valid))
        {
            foreach (var line in tx.NarrationLines)
            {
                var norm = line.Trim();
                if (!string.IsNullOrEmpty(norm))
                    priorNarrationLines.Add(norm);
            }
        }

        var dupBlocks = txs.Where(t => t.Status == LedgerTransactionStatus.ExcludedDuplicate).ToList();
        if (dupBlocks.Count == 0) return;

        for (var i = 0; i < orphaned.Count; i++)
        {
            var o = orphaned[i];
            if (o.IsAcknowledged) continue;

            var cells = o.RawText.Split('\t').Select(c => c.Trim()).ToArray();
            var normText = string.Join(" ", cells.Where(c => !string.IsNullOrWhiteSpace(c))).Trim();
            if (string.IsNullOrEmpty(normText)) continue;

            // Never auto-resolve if the orphaned line contains any numeric debit/credit amount in tail columns.
            var hasFinancialAmount = cells.Skip(3).Any(c =>
                !string.IsNullOrWhiteSpace(c) &&
                decimal.TryParse(c.Replace(",", "").Replace("₹", "").Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amt) &&
                amt != 0m);
            if (hasFinancialAmount) continue;

            // Must immediately precede a confirmed duplicate block (within 5 rows, with no valid transaction in between)
            // AND its exact narration text must already appear in an earlier valid transaction.
            var adjacentDup = dupBlocks.FirstOrDefault(d =>
                d.StartRow > o.SourceRow &&
                d.StartRow - o.SourceRow <= 5 &&
                !txs.Any(t => t.Status != LedgerTransactionStatus.ExcludedDuplicate && t.StartRow > o.SourceRow && t.StartRow < d.StartRow));

            if (adjacentDup is not null && priorNarrationLines.Contains(normText))
            {
                var updatedReason = $"{o.Reason} [Auto-resolved: redundant narration preceding duplicate block at row {adjacentDup.StartRow}]";
                orphaned[i] = o with { IsAcknowledged = true, Reason = updatedReason };
                diagnostics.Add(new LedgerDiagnostic("Informational", o.SourceRow, "ORPHANED_DUPLICATE_RESOLVED", $"Row {o.SourceRow}: {updatedReason}"));
            }
        }
    }

    private static void ApplyPreMatchOverrides(List<LedgerTransaction> txs, Dictionary<Guid, LedgerManualOverride> overrides)
    {
        foreach (var tx in txs)
        {
            if (!overrides.TryGetValue(tx.RowId, out var ov)) continue;
            if (ov.Action == LedgerOverrideAction.MarkAsDuplicate)
            {
                tx.Status = LedgerTransactionStatus.ExcludedDuplicate;
                tx.IsManuallyOverridden = true;
                tx.Reason = string.IsNullOrWhiteSpace(ov.Reason) ? "Manually marked as duplicate." : ov.Reason;
                tx.AuditTrail.Add(tx.Reason);
            }
            else if (ov.Action == LedgerOverrideAction.Restore && tx.Status == LedgerTransactionStatus.ExcludedDuplicate)
            {
                tx.Status = LedgerTransactionStatus.Valid;
                tx.IsManuallyOverridden = true;
                tx.Reason = string.IsNullOrWhiteSpace(ov.Reason) ? "Manually restored from duplicate." : ov.Reason;
                tx.AuditTrail.Add(tx.Reason);
            }
        }
    }

    private static void ApplyPostMatchOverrides(List<LedgerTransaction> txs, Dictionary<Guid, LedgerManualOverride> overrides)
    {
        foreach (var tx in txs)
        {
            if (!overrides.TryGetValue(tx.RowId, out var ov)) continue;
            switch (ov.Action)
            {
                case LedgerOverrideAction.Include:
                case LedgerOverrideAction.Restore:
                    if (tx.Category == LedgerTransactionCategory.Unknown && tx.Credit > 0m)
                        tx.Category = LedgerTransactionCategory.BankReceipt;
                    tx.Status = LedgerTransactionStatus.Valid;
                    tx.IsManuallyOverridden = true;
                    tx.Reason = string.IsNullOrWhiteSpace(ov.Reason) ? "Manually included." : ov.Reason;
                    tx.AuditTrail.Add(tx.Reason);
                    break;
                case LedgerOverrideAction.Exclude:
                    tx.Status = LedgerTransactionStatus.ExcludedNonInterest;
                    tx.IsManuallyOverridden = true;
                    tx.Reason = string.IsNullOrWhiteSpace(ov.Reason) ? "Manually excluded." : ov.Reason;
                    tx.AuditTrail.Add(tx.Reason);
                    break;
                case LedgerOverrideAction.Unmatch:
                    if (tx.MatchedPairId is Guid pid)
                    {
                        foreach (var p in txs.Where(t => t.MatchedPairId == pid))
                        {
                            p.MatchedPairId = null;
                            p.Status = LedgerTransactionStatus.RequiresReview;
                            p.IsManuallyOverridden = true;
                            p.Reason = "Manually unmatched — review required.";
                            p.AuditTrail.Add(p.Reason);
                        }
                    }
                    break;
            }
        }
    }

    private static void FlagPreBillPayments(
        List<LedgerTransaction> txs,
        Dictionary<Guid, LedgerManualOverride> overrides,
        List<LedgerDiagnostic> diagnostics)
    {
        var validBills = txs
            .Where(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.SalesInvoice)
            .ToList();
        if (validBills.Count == 0) return;

        var earliestBillDate = validBills.Min(b => b.Date);
        foreach (var tx in txs)
        {
            if (tx.Status != LedgerTransactionStatus.Valid || tx.Category != LedgerTransactionCategory.BankReceipt)
                continue;
            if (tx.Date >= earliestBillDate)
                continue;
            if (overrides.TryGetValue(tx.RowId, out var ov) && (ov.Action == LedgerOverrideAction.Include || ov.Action == LedgerOverrideAction.Restore))
                continue;

            tx.Status = LedgerTransactionStatus.RequiresReview;
            tx.Reason = $"Payment dated {Format.PdfDate(tx.Date)} predates earliest sales invoice ({Format.PdfDate(earliestBillDate)}) — confirm advance treatment.";
            tx.AuditTrail.Add(tx.Reason);
            diagnostics.Add(new LedgerDiagnostic("Warning", tx.StartRow, "PRE_BILL_PAYMENT", $"Row {tx.StartRow}: {tx.Reason}"));
        }
    }

    private static string BuildSignature(LedgerTransaction tx) =>
        $"{tx.Date:yyyyMMdd}|{tx.VoucherType}|{tx.Particulars.Trim().ToUpperInvariant()}|{tx.Debit:F2}|{tx.Credit:F2}|{tx.ChequeNumber ?? ""}";

    private static string FormatBalance(decimal bal) =>
        bal >= 0m ? $"{Format.Money(bal)} DR" : $"{Format.Money(Math.Abs(bal))} CR";

    private static LedgerTransaction CloneTransaction(LedgerTransaction s)
    {
        var copy = new LedgerTransaction
        {
            RowId = s.RowId,
            StartRow = s.StartRow,
            EndRow = s.EndRow,
            RawBlock = s.RawBlock,
            Date = s.Date,
            FinancialYear = s.FinancialYear,
            VoucherType = s.VoucherType,
            Particulars = s.Particulars,
            InvoiceNumber = s.InvoiceNumber,
            FullNarration = s.FullNarration,
            ChequeNumber = s.ChequeNumber,
            BankName = s.BankName,
            Reference = s.Reference,
            ExplicitPaymentMode = s.ExplicitPaymentMode,
            Debit = s.Debit,
            Credit = s.Credit,
            SuppliedBalance = s.SuppliedBalance,
            Category = s.Category,
            Status = s.Status,
            Reason = s.Reason
        };
        copy.NarrationLines.AddRange(s.NarrationLines);
        copy.AuditTrail.AddRange(s.AuditTrail);
        return copy;
    }
}
