namespace InterestCalculatorNative;

public enum LedgerTransactionCategory
{
    SalesInvoice,
    BankReceipt,
    ChequeReturn,
    BankCharges,
    JournalInterest,
    OpeningBalance,
    ClosingBalance,
    HeaderOrSummary,
    OrphanedNarration,
    Unknown
}

public enum LedgerTransactionStatus
{
    Valid,
    ExcludedChequeReturn,
    ExcludedDuplicate,
    ExcludedNonInterest,
    RequiresReview
}

public enum LedgerOverrideAction
{
    None,
    Include,
    Exclude,
    MarkAsChequeReturn,
    MatchWithDeposit,
    Unmatch,
    MarkAsDuplicate,
    Restore
}

public sealed record LedgerManualOverride(
    LedgerOverrideAction Action,
    Guid? TargetRowId = null,
    string Reason = "");

public sealed record LedgerDiagnostic(
    string Severity,
    int? SourceRow,
    string Code,
    string Message);

public sealed record LedgerOrphanedLine(
    int SourceRow,
    string RawText,
    string Reason,
    bool IsAcknowledged = false);

public sealed class LedgerTransaction
{
    public Guid RowId { get; init; } = Guid.NewGuid();
    public int StartRow { get; init; }
    public int EndRow { get; set; }
    public string RawBlock { get; set; } = "";
    public DateOnly Date { get; init; }
    public string FinancialYear { get; init; } = "";
    public string VoucherType { get; init; } = "";
    public string Particulars { get; init; } = "";
    public string InvoiceNumber { get; init; } = "";
    public List<string> NarrationLines { get; } = [];
    public string FullNarration { get; set; } = "";
    public string? ChequeNumber { get; set; }
    public string? BankName { get; set; }
    public string? Reference { get; set; }
    public string? ExplicitPaymentMode { get; set; }
    public decimal Debit { get; init; }
    public decimal Credit { get; init; }
    public decimal? SuppliedBalance { get; init; }
    public decimal OriginalCalculatedBalance { get; set; }
    public decimal EffectiveCalculatedBalance { get; set; }
    public decimal? BalanceDifference { get; set; }
    public LedgerTransactionCategory Category { get; set; } = LedgerTransactionCategory.Unknown;
    public LedgerTransactionStatus Status { get; set; } = LedgerTransactionStatus.Valid;
    public string Reason { get; set; } = "";
    public Guid? MatchedPairId { get; set; }
    public int? DuplicateOfRow { get; set; }
    public bool IsManuallyOverridden { get; set; }
    public List<string> AuditTrail { get; } = [];

    public bool IsIncludedInEffective =>
        Status == LedgerTransactionStatus.Valid &&
        (Category == LedgerTransactionCategory.SalesInvoice || Category == LedgerTransactionCategory.BankReceipt);
}

public sealed class ParsedLedgerRaw
{
    public string RawInput { get; init; } = "";
    public bool HasSuppliedBalances { get; init; }
    public int DetectedColumnCount { get; init; }
    public decimal? DetectedOpeningBalance { get; init; }
    public bool HasOpeningBalanceRow { get; init; }
    public List<LedgerTransaction> Transactions { get; init; } = [];
    public List<LedgerOrphanedLine> OrphanedLines { get; init; } = [];
    public List<LedgerDiagnostic> Diagnostics { get; init; } = [];
}

public sealed class LedgerAnalysisSummary
{
    public int OriginalDatedTransactions { get; init; }
    public decimal RawTotalDebit { get; init; }
    public decimal RawTotalCredit { get; init; }
    public decimal RawClosingBalance { get; init; }

    public int DuplicateCount { get; init; }
    public int TransactionsAfterDuplicateRemoval { get; init; }
    public decimal PostDuplicateDebit { get; init; }
    public decimal PostDuplicateCredit { get; init; }
    public decimal PostDuplicateClosingBalance { get; init; }

    public int UniqueChequeReturnPairs { get; init; }
    public int ChequeReturnEntriesExcluded { get; init; }
    public decimal ExcludedChequeAmount { get; init; }

    public int FinalEffectiveTransactions { get; init; }
    public int ValidSalesInvoices { get; init; }
    public int ValidPayments { get; init; }
    public decimal TotalSales { get; init; }
    public decimal TotalPayments { get; init; }
    public decimal EffectiveClosingBalance { get; init; }

    public decimal OpeningBalance { get; init; }
    public bool HasOpeningBalanceRow { get; init; }
    public bool HasSuppliedBalances { get; init; }
    public int BalanceMismatchCount { get; init; }
    public int UnresolvedCount { get; init; }
    public int OrphanedNarrationCount { get; init; }
    public bool CanConfirmImport { get; init; }
}

public sealed class LedgerAnalysisResult
{
    public ParsedLedgerRaw Raw { get; init; } = new();
    public List<LedgerTransaction> Transactions { get; init; } = [];
    public List<LedgerOrphanedLine> OrphanedLines { get; init; } = [];
    public LedgerAnalysisSummary Summary { get; init; } = new();
    public List<LedgerDiagnostic> Diagnostics { get; init; } = [];
    public Dictionary<Guid, LedgerManualOverride> Overrides { get; init; } = [];

    public List<BillInput> EffectiveBills =>
        Transactions
            .Where(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.SalesInvoice)
            .Select(t => new BillInput(t.InvoiceNumber, t.Date, t.Debit))
            .ToList();

    public List<PaymentInput> EffectivePayments =>
        Transactions
            .Where(t => t.Status == LedgerTransactionStatus.Valid && t.Category == LedgerTransactionCategory.BankReceipt)
            .Select(t => new PaymentInput(t.Date, t.Credit, t.Reference ?? "", t.ExplicitPaymentMode ?? ""))
            .ToList();
}
