using System.Globalization;
using System.Text.RegularExpressions;

namespace InterestCalculatorNative;

public static partial class LedgerParser
{
    public sealed record ParsedLedger(List<BillInput> Bills, List<PaymentInput> Payments);

    private static readonly string[] DateFormats =
    [
        "dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd",
        "d-M-yyyy", "d/M/yyyy", "dd-MMM-yyyy", "dd/MMM/yyyy",
        "d-MMM-yyyy", "d/MMM/yyyy"
    ];

    [GeneratedRegex(@"\bCh(?:q|eque)?\.?\s*(?:No\.?)?\s*[-:#.]*\s*(\d{4,10})\b", RegexOptions.IgnoreCase)]
    private static partial Regex ChequeNumberRegex();

    [GeneratedRegex(@"^Sales\s*Bill\s*[-:]?\s*", RegexOptions.IgnoreCase)]
    private static partial Regex SalesBillPrefixRegex();

    [GeneratedRegex(@"\b(N\d{6,}|UTR[:\s-]*[A-Z0-9]+|RTGS[:\s-]*[A-Z0-9]+|IMPS[:\s-]*[A-Z0-9]+|UPI[:\s-]*[A-Z0-9@.-]+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BankReferenceRegex();

    private static readonly string[] ReturnKeywords =
    [
        "CHQ DEP RET", "CHEQUE RETURN", "CHQ RETURN", "CHQ RET",
        "FUNDS INSUFFICIENT", "INSUFFICIENT FUNDS", "CHEQUE BOUNCE", "CHQ BOUNCE",
        "DISHONOUR", "DISHONORED", "PAYMENT STOPPED", "STOP PAYMENT",
        "ACCOUNT CLOSED", "RETURNED UNPAID", "REFER TO DRAWER", "EXCEEDS ARRANGEMENT"
    ];

    private static readonly string[] BankChargeKeywords =
    [
        "CHQ RET CHG", "RETURN CHARGES", "RET CHG", "BANK CHARGES",
        "SMS CHARGES", "INCIDENTAL CHARGES", "CHEQUE RETURN CHARGES", "BOUNCE CHARGES"
    ];

    private static readonly string[] OpeningKeywords =
    [
        "OPENING BALANCE", "OP. BAL", "OP BAL", "BALANCE B/F", "BROUGHT FORWARD", "B/F"
    ];

    private static readonly string[] ClosingKeywords =
    [
        "CLOSING BALANCE", "CL. BAL", "CL BAL", "BALANCE C/F", "CARRIED FORWARD", "C/F", "GRAND TOTAL"
    ];

    public static ParsedLedger Parse(string rawText)
    {
        var raw = ParseDetailed(rawText);
        if (raw.Transactions.Count == 0)
        {
            var err = raw.Diagnostics.FirstOrDefault(d => d.Severity == "Error")?.Message
                      ?? raw.Diagnostics.FirstOrDefault()?.Message
                      ?? "No valid dated ledger rows were found.";
            throw new ArgumentException(err);
        }

        var result = LedgerReconciler.Analyze(raw);
        if (!result.Summary.CanConfirmImport)
        {
            var issues = new List<string>();

            var reviewTx = result.Transactions.FirstOrDefault(t => t.Status == LedgerTransactionStatus.RequiresReview);
            if (reviewTx is not null)
                issues.Add($"Row {reviewTx.StartRow}: {reviewTx.Reason}");

            var unackOrphan = result.OrphanedLines.FirstOrDefault(o => !o.IsAcknowledged);
            if (unackOrphan is not null)
                issues.Add($"Row {unackOrphan.SourceRow}: {unackOrphan.Reason}");

            if (result.Summary.ValidSalesInvoices == 0)
                issues.Add("Import requires at least one valid sales invoice (SL).");

            if (issues.Count == 0)
            {
                var diag = result.Diagnostics.FirstOrDefault(d => d.Severity == "Error")?.Message
                           ?? "Ledger reconciliation failed validation.";
                issues.Add(diag);
            }

            throw new ArgumentException(string.Join(" ", issues));
        }

        return new ParsedLedger(result.EffectiveBills, result.EffectivePayments);
    }

    public static ParsedLedgerRaw ParseDetailed(string rawText)
    {
        var transactions = new List<LedgerTransaction>();
        var orphaned = new List<LedgerOrphanedLine>();
        var diagnostics = new List<LedgerDiagnostic>();

        if (string.IsNullOrWhiteSpace(rawText))
        {
            diagnostics.Add(new LedgerDiagnostic("Error", null, "EMPTY_INPUT", "Paste ledger rows before analysing."));
            return new ParsedLedgerRaw { RawInput = rawText ?? "", Diagnostics = diagnostics };
        }

        var physicalLines = rawText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        LedgerTransaction? activeTx = null;
        var maxCols = 0;
        var hasSuppliedBalances = false;
        decimal? detectedOpening = null;
        var hasOpeningRow = false;

        for (var i = 0; i < physicalLines.Length; i++)
        {
            var rowNo = i + 1;
            var rawLine = physicalLines[i];
            if (string.IsNullOrWhiteSpace(rawLine))
                continue;

            var cells = rawLine.Split('\t').Select(c => c.Trim()).ToArray();
            if (cells.Length > maxCols) maxCols = cells.Length;

            if (IsHeaderRow(cells))
            {
                activeTx = null;
                continue;
            }

            if (TryParseLedgerDate(cells[0], out var parsedDate))
            {
                var voucherType = cells.Length > 1 ? cells[1].ToUpperInvariant() : "";
                var particulars = cells.Length > 2 ? cells[2] : "";
                var (debit, credit, balance, balError) = ParseTailAmounts(cells);

                if (balance.HasValue)
                    hasSuppliedBalances = true;

                if (balError is not null)
                    diagnostics.Add(new LedgerDiagnostic("Error", rowNo, "AMOUNT_PARSE", balError));

                var combinedHead = $"{voucherType} {particulars}".ToUpperInvariant();
                if (IsMarkerMatch(combinedHead, OpeningKeywords))
                {
                    hasOpeningRow = true;
                    detectedOpening = balance ?? (debit - credit);
                    activeTx = null;
                    continue;
                }
                if (IsMarkerMatch(combinedHead, ClosingKeywords))
                {
                    activeTx = null;
                    continue;
                }

                var tx = new LedgerTransaction
                {
                    StartRow = rowNo,
                    EndRow = rowNo,
                    RawBlock = rawLine,
                    Date = parsedDate,
                    FinancialYear = Format.FinancialYear(parsedDate),
                    VoucherType = voucherType,
                    Particulars = particulars,
                    InvoiceNumber = voucherType == "SL" ? SalesBillPrefixRegex().Replace(particulars, "").Trim() : "",
                    Debit = debit,
                    Credit = credit,
                    SuppliedBalance = balance
                };
                transactions.Add(tx);
                activeTx = tx;
            }
            else if (string.IsNullOrEmpty(cells[0]))
            {
                var joined = string.Join(" ", cells.Where(c => !string.IsNullOrWhiteSpace(c))).Trim();
                if (string.IsNullOrWhiteSpace(joined))
                    continue;

                var upperJoined = joined.ToUpperInvariant();
                if (IsMarkerMatch(upperJoined, OpeningKeywords))
                {
                    var (debit, credit, balance, _) = ParseTailAmounts(cells);
                    hasOpeningRow = true;
                    detectedOpening = balance ?? (debit - credit);
                    activeTx = null;
                    continue;
                }
                if (IsMarkerMatch(upperJoined, ClosingKeywords))
                {
                    activeTx = null;
                    continue;
                }

                if (activeTx is null)
                {
                    orphaned.Add(new LedgerOrphanedLine(rowNo, rawLine, "Narration line appeared before any dated transaction."));
                    diagnostics.Add(new LedgerDiagnostic("Warning", rowNo, "ORPHANED_NARRATION", $"Row {rowNo}: Narration line before first dated transaction."));
                    continue;
                }

                // Do not attach cheque/bank continuation lines onto an SL invoice row (common in partial copy-pastes).
                if (activeTx.VoucherType == "SL" && LooksLikeBankOrChequeNarration(joined))
                {
                    orphaned.Add(new LedgerOrphanedLine(rowNo, rawLine, $"Bank/cheque narration line under Sales Bill ({activeTx.InvoiceNumber}) — likely partial copy-paste."));
                    diagnostics.Add(new LedgerDiagnostic("Warning", rowNo, "ORPHANED_NARRATION", $"Row {rowNo}: Bank/cheque narration '{joined}' appeared under Sales Bill {activeTx.InvoiceNumber}."));
                    continue;
                }

                activeTx.NarrationLines.Add(joined);
                activeTx.EndRow = rowNo;
                activeTx.RawBlock += "\n" + rawLine;
            }
            else
            {
                var upperLine = rawLine.ToUpperInvariant();
                if (IsMarkerMatch(upperLine, OpeningKeywords))
                {
                    var (debit, credit, balance, _) = ParseTailAmounts(cells);
                    hasOpeningRow = true;
                    detectedOpening = balance ?? (debit - credit);
                    activeTx = null;
                    continue;
                }
                if (IsMarkerMatch(upperLine, ClosingKeywords))
                {
                    activeTx = null;
                    continue;
                }

                orphaned.Add(new LedgerOrphanedLine(rowNo, rawLine, $"Unrecognized non-dated row starting with '{cells[0]}'."));
                diagnostics.Add(new LedgerDiagnostic("Warning", rowNo, "UNRECOGNIZED_ROW", $"Row {rowNo}: Unrecognized non-dated row '{cells[0]}'."));
                activeTx = null;
            }
        }

        foreach (var tx in transactions)
            EnrichMetadataAndInitialCategory(tx, diagnostics);

        return new ParsedLedgerRaw
        {
            RawInput = rawText,
            HasSuppliedBalances = hasSuppliedBalances,
            DetectedColumnCount = maxCols,
            DetectedOpeningBalance = detectedOpening,
            HasOpeningBalanceRow = hasOpeningRow,
            Transactions = transactions,
            OrphanedLines = orphaned,
            Diagnostics = diagnostics
        };
    }

    private static void EnrichMetadataAndInitialCategory(LedgerTransaction tx, List<LedgerDiagnostic> diagnostics)
    {
        var allLines = new List<string>();
        if (!string.IsNullOrWhiteSpace(tx.Particulars)) allLines.Add(tx.Particulars);
        allLines.AddRange(tx.NarrationLines);
        tx.FullNarration = string.Join("\n", allLines);

        var chqMatch = ChequeNumberRegex().Match(tx.FullNarration);
        if (chqMatch.Success)
            tx.ChequeNumber = chqMatch.Groups[1].Value;

        tx.BankName = ExtractBankName(tx.FullNarration);
        tx.Reference = ExtractReference(tx);
        tx.ExplicitPaymentMode = ExtractExplicitPaymentMode(tx);

        var upperNarration = tx.FullNarration.ToUpperInvariant();
        if (tx.VoucherType == "SL")
        {
            tx.Category = LedgerTransactionCategory.SalesInvoice;
            if (string.IsNullOrWhiteSpace(tx.InvoiceNumber) || tx.Debit <= 0m)
            {
                tx.Status = LedgerTransactionStatus.RequiresReview;
                tx.Reason = "Sales invoice missing invoice number or debit amount.";
                diagnostics.Add(new LedgerDiagnostic("Error", tx.StartRow, "INVALID_SL", $"Row {tx.StartRow}: {tx.Reason}"));
            }
            else
            {
                tx.Status = LedgerTransactionStatus.Valid;
                tx.Reason = $"Sales Invoice #{tx.InvoiceNumber}";
            }
        }
        else if (tx.VoucherType == "BB")
        {
            if (tx.Credit > 0m && tx.Debit == 0m)
            {
                tx.Category = LedgerTransactionCategory.BankReceipt;
                tx.Status = LedgerTransactionStatus.Valid;
                tx.Reason = tx.ChequeNumber is not null
                    ? $"Bank receipt (Ch No. {tx.ChequeNumber})"
                    : "Bank receipt";
            }
            else if (tx.Debit > 0m && tx.Credit == 0m)
            {
                if (IsMarkerMatch(upperNarration, BankChargeKeywords))
                {
                    tx.Category = LedgerTransactionCategory.BankCharges;
                    tx.Status = LedgerTransactionStatus.ExcludedNonInterest;
                    tx.Reason = "Bank / cheque return charges (not a payment reversal).";
                }
                else if (IsMarkerMatch(upperNarration, ReturnKeywords))
                {
                    tx.Category = LedgerTransactionCategory.ChequeReturn;
                    tx.Status = LedgerTransactionStatus.RequiresReview;
                    tx.Reason = "Cheque return candidate awaiting 1-to-1 deposit match.";
                }
                else
                {
                    tx.Category = LedgerTransactionCategory.Unknown;
                    tx.Status = LedgerTransactionStatus.RequiresReview;
                    tx.Reason = tx.ChequeNumber is not null
                        ? $"Debit bank entry (Ch No. {tx.ChequeNumber}) without cheque return narration — verify manually."
                        : "Debit bank entry without cheque return narration — verify manually.";
                }
            }
            else
            {
                tx.Category = LedgerTransactionCategory.Unknown;
                tx.Status = LedgerTransactionStatus.RequiresReview;
                tx.Reason = "Bank entry has both or zero Debit/Credit amounts.";
            }
        }
        else if (tx.VoucherType == "BC")
        {
            if (tx.Credit > 0m && tx.Debit == 0m)
            {
                if (IsMarkerMatch(upperNarration, ReturnKeywords))
                {
                    tx.Category = LedgerTransactionCategory.ChequeReturn;
                    tx.Status = LedgerTransactionStatus.RequiresReview;
                    tx.Reason = "Cheque return candidate awaiting match.";
                }
                else
                {
                    tx.Category = LedgerTransactionCategory.BankReceipt;
                    tx.Status = LedgerTransactionStatus.Valid;
                    tx.Reason = "Credit entry (BC)";
                }
            }
            else if (tx.Debit > 0m && tx.Credit == 0m)
            {
                tx.Category = LedgerTransactionCategory.JournalInterest;
                tx.Status = LedgerTransactionStatus.ExcludedNonInterest;
                tx.Reason = "Debit journal / interest receivable posting (non-invoice).";
            }
            else
            {
                tx.Category = LedgerTransactionCategory.Unknown;
                tx.Status = LedgerTransactionStatus.RequiresReview;
                tx.Reason = "BC entry missing valid Debit or Credit amount.";
            }
        }
        else
        {
            tx.Category = LedgerTransactionCategory.Unknown;
            tx.Status = LedgerTransactionStatus.RequiresReview;
            tx.Reason = $"Unsupported voucher type '{tx.VoucherType}' — review manually.";
            diagnostics.Add(new LedgerDiagnostic("Warning", tx.StartRow, "UNKNOWN_VOUCHER", $"Row {tx.StartRow}: Unsupported voucher type '{tx.VoucherType}'."));
        }

        tx.AuditTrail.Add($"Parsed row {tx.StartRow}" + (tx.EndRow > tx.StartRow ? $"–{tx.EndRow}" : "") + $": {tx.Category} ({tx.Status})");
    }

    private static bool IsHeaderRow(string[] cells)
    {
        if (cells.Length < 3) return false;
        var c0 = cells[0].ToUpperInvariant();
        if (c0 is "DATE" or "VCH DATE" or "DT") return true;
        var joined = string.Join(" ", cells).ToUpperInvariant();
        return joined.Contains("PARTICULARS") && (joined.Contains("DEBIT") || joined.Contains("CREDIT"));
    }

    private static bool IsMarkerMatch(string upperText, string[] keywords) =>
        keywords.Any(k => upperText.Contains(k, StringComparison.Ordinal));

    private static bool LooksLikeBankOrChequeNarration(string text)
    {
        if (ChequeNumberRegex().IsMatch(text)) return true;
        var u = text.ToUpperInvariant();
        return u.Contains("CHQ ") || u.Contains("CHEQUE") || u.Contains("BANK") ||
               u.Contains("NEFT") || u.Contains("RTGS") || u.Contains("IMPS") ||
               u.Contains("UPI") || u.Contains("MICR") || u.Contains("CTS CLG");
    }

    private static bool TryParseLedgerDate(string raw, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var clean = raw.Trim();
        return DateOnly.TryParseExact(clean, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static (decimal Debit, decimal Credit, decimal? Balance, string? Error) ParseTailAmounts(string[] cells)
    {
        var tail = cells.Skip(3).ToList();
        if (tail.Count >= 4 && string.IsNullOrEmpty(tail[0]))
            tail.RemoveAt(0);

        decimal debit = 0m, credit = 0m;
        decimal? balance = null;
        string? err = null;

        if (tail.Count > 0 && !string.IsNullOrWhiteSpace(tail[0]))
        {
            if (TryParseLedgerAmount(tail[0], out var d, out _)) debit = d;
            else err = $"Invalid debit amount '{tail[0]}'.";
        }
        if (tail.Count > 1 && !string.IsNullOrWhiteSpace(tail[1]))
        {
            if (TryParseLedgerAmount(tail[1], out var c, out _)) credit = c;
            else err = $"Invalid credit amount '{tail[1]}'.";
        }
        if (tail.Count > 2 && !string.IsNullOrWhiteSpace(tail[2]))
        {
            if (TryParseLedgerAmount(tail[2], out var b, out var sign))
                balance = b * sign;
            else
                err = $"Invalid balance amount '{tail[2]}'.";
        }

        return (debit, credit, balance, err);
    }

    private static bool TryParseLedgerAmount(string raw, out decimal amount, out int drCrSign)
    {
        amount = 0m;
        drCrSign = 1;
        var s = raw.Trim();
        if (string.IsNullOrEmpty(s)) return true;

        if (s.EndsWith("DR", StringComparison.OrdinalIgnoreCase))
        {
            drCrSign = 1;
            s = s[..^2].Trim();
        }
        else if (s.EndsWith("CR", StringComparison.OrdinalIgnoreCase))
        {
            drCrSign = -1;
            s = s[..^2].Trim();
        }

        s = s.Replace("₹", "").Replace("Rs.", "", StringComparison.OrdinalIgnoreCase)
             .Replace("Rs", "", StringComparison.OrdinalIgnoreCase)
             .Replace(",", "").Trim();

        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out amount) && amount >= 0m;
    }

    private static string? ExtractBankName(string narration)
    {
        foreach (var line in narration.Split('\n'))
        {
            var u = line.ToUpperInvariant();
            if (u.Contains("BANK") && !u.Contains("CHQ DEP RET"))
                return line.Trim();
        }
        return null;
    }

    private static string? ExtractReference(LedgerTransaction tx)
    {
        if (!string.IsNullOrWhiteSpace(tx.ChequeNumber))
            return $"Ch No. {tx.ChequeNumber}";
        var m = BankReferenceRegex().Match(tx.FullNarration);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    private static string? ExtractExplicitPaymentMode(LedgerTransaction tx)
    {
        var u = tx.FullNarration.ToUpperInvariant();
        if (u.Contains("NEFT")) return "NEFT";
        if (u.Contains("RTGS")) return "RTGS";
        if (u.Contains("IMPS")) return "IMPS";
        if (u.Contains("UPI")) return "UPI";
        if (u.Contains("CASH")) return "Cash";
        if (!string.IsNullOrWhiteSpace(tx.ChequeNumber) || u.Contains("CHQ ") || u.Contains("CHEQUE")) return "Cheque";
        return null;
    }
}
