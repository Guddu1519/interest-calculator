using System.Globalization;
using System.Text.Json.Serialization;

namespace InterestCalculatorNative;

public sealed class CalculatorData
{
    public int Version { get; set; } = 1;
    public string ActiveCompanyId { get; set; } = "";
    public List<CompanyProfile> Companies { get; set; } = [];
    public RegisterData Register { get; set; } = new();
    public CompanyData Company { get; set; } = new();
}

public sealed class CompanyProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public CompanyData Company { get; set; } = new();
    public RegisterData Register { get; set; } = new();
    public List<CustomerData> Customers { get; set; } = [];
    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Company.Name) ? "Untitled Company" : Company.Name;
}

public enum DocumentKind
{
    InterestDebitNote,
    CalculationStatement,
    CustomerOutstandingStatement,
    InterestRegister
}

public enum PrintLayoutMode
{
    A4Portrait,
    A5Landscape,
    DualA5OnA4Portrait
}

public static class TaxTreatments
{
    public const string Auto = "Auto";
    public const string CgstSgst = "CGST+SGST";
    public const string Igst = "IGST";
    public const string Exempt = "Exempt";
}

public sealed class RegisterData
{
    public int Next { get; set; } = 1;
    public List<NoteRecord> Notes { get; set; } = [];
    public List<DeletedNoteRecord> Deleted { get; set; } = [];
}

public sealed class CompanyData
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Gst { get; set; } = "";
    public string StateName { get; set; } = "";
    public string StateCode { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public string Logo { get; set; } = "";
    public string SignatureImage { get; set; } = "";
    public string SignatoryName { get; set; } = "";
    public string SignatoryDesignation { get; set; } = "Authorised Signatory";
    public bool PrintSignatureImage { get; set; } = true;
    public bool IncludeCustomerAcknowledgement { get; set; } = true;
    public string VoucherPrefix { get; set; } = "PDN/";
    [JsonIgnore] public string NormalizedPrefix => string.IsNullOrWhiteSpace(VoucherPrefix) ? "PDN/" : VoucherPrefix.Trim();
    public bool UseFinancialYearReset { get; set; }
    public string HsnCode { get; set; } = "";
    public int DefaultCreditDays { get; set; }
    public decimal DefaultInterestRate { get; set; } = 18m;
    public decimal DefaultGstRate { get; set; } = 5m;
    public bool PrintBankDetails { get; set; } = true;
    public bool LetterheadMode { get; set; }
    public double LetterheadTopMm { get; set; } = 32;
    public double LetterheadBottomMm { get; set; } = 16;
    public double LetterheadLeftMm { get; set; } = 10;
    public double LetterheadRightMm { get; set; } = 10;
    public List<BankAccountData> BankAccounts { get; set; } = [];
    public PrintLayoutTemplate? CustomA4Layout { get; set; }
    public PrintLayoutTemplate? CustomA5Layout { get; set; }
    public PrintLayoutTemplate? CustomA4LayoutBackup { get; set; }
    public PrintLayoutTemplate? CustomA5LayoutBackup { get; set; }
}

public sealed class PrintLayoutTemplate
{
    public int SchemaVersion { get; set; } = 2;
    public bool IsEnabled { get; set; }
    public double PageWidth { get; set; } = 595.28;
    public double PageHeight { get; set; } = 841.89;
    public List<PrintLayoutElement> Elements { get; set; } = [];
}

public sealed class PrintTableColumn
{
    public string Key { get; set; } = "";
    public string Header { get; set; } = "";
    public double Width { get; set; } = 70;
    public string Align { get; set; } = "Left";
    public bool IsVisible { get; set; } = true;
}

public sealed class PrintTextStyle
{
    public string FontFamily { get; set; } = "Arial";
    public double FontSize { get; set; } = 10.5;
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public string TextColorHex { get; set; } = "#141C26";
    public string FillColorHex { get; set; } = "Transparent";
    public string BorderColorHex { get; set; } = "#D0D5DB";
    public double BorderThickness { get; set; } = 0.6;
}

public sealed class PrintLayoutElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Kind { get; set; } = "Block"; // "Block", "Text", "Line", "Box"
    public string BindingKey { get; set; } = "";
    public string Label { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double FontSize { get; set; } = 10.5;
    public string FontFamily { get; set; } = "Arial";
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public string TextAlign { get; set; } = "Left";
    public string TextColorHex { get; set; } = "#141C26";
    public string BorderColorHex { get; set; } = "#D0D5DB";
    public string FillColorHex { get; set; } = "Transparent";
    public double BorderThickness { get; set; }
    public bool IsVisible { get; set; } = true;
    public string AnchorMode { get; set; } = "Fixed"; // "Fixed" | "Flow"
    public double FlowGap { get; set; } = 8.0;
    public string GroupId { get; set; } = "";
    public bool IsLocked { get; set; }
    public double Padding { get; set; } = 6.0;
    public double RowSpacing { get; set; } = 4.0;
    public List<PrintLayoutElement> SubElements { get; set; } = [];
    public List<PrintTableColumn> Columns { get; set; } = [];
    public PrintTextStyle? HeaderStyle { get; set; }
    public PrintTextStyle? BodyStyle { get; set; }
}

public sealed class BankAccountData
{
    public string BeneficiaryName { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string IfscCode { get; set; } = "";
    public string Branch { get; set; } = "";
    public string AccountType { get; set; } = "";
    public bool IsSelected { get; set; } = true;
}

public sealed class CustomerData
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string StateCode { get; set; } = "";
    public string PinCode { get; set; } = "";
    public string Gst { get; set; } = "";
    public string RegistrationStatus { get; set; } = "Registered";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string LedgerCode { get; set; } = "";
    public int DefaultCreditDays { get; set; }
    public decimal DefaultInterestRate { get; set; }
    public decimal DefaultGstPercent { get; set; } = 5m;
    public bool ApplyInterestGst { get; set; } = true;
    public string TaxTreatment { get; set; } = TaxTreatments.Auto;
}

public sealed class NoteSnapshot
{
    public Dictionary<string, string> Fields { get; set; } = [];
    public List<List<string>> Bills { get; set; } = [];
    public List<List<string>> Payments { get; set; } = [];
}

public sealed class InterestPaymentReceipt
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Date { get; set; } = "";
    public decimal Amount { get; set; }
    public string Reference { get; set; } = "";
    public string Mode { get; set; } = "";
    public bool IsReversed { get; set; }
    public string ReversalReason { get; set; } = "";
    public string RecordedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
}

public sealed class NoteRevisionRecord
{
    public int RevisionNumber { get; set; }
    public string Label { get; set; } = "Original";
    public string SavedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public string PreviousCalculatedThrough { get; set; } = "";
    public string UpdatedCalculatedThrough { get; set; } = "";
    public decimal PreviousDebitNoteValue { get; set; }
    public decimal UpdatedDebitNoteValue { get; set; }
    public decimal AdditionalInterest { get; set; }
    public decimal AdditionalGst { get; set; }
    public decimal RoundOffAdjustment { get; set; }
    public decimal InterestReceivedAtRevision { get; set; }
    public decimal OutstandingAtRevision { get; set; }
    public NoteSnapshot Snapshot { get; set; } = new();
}

public class NoteRecord
{
    public int Id { get; set; }
    public NoteSnapshot Data { get; set; } = new();
    public decimal Total { get; set; }
    public bool IsSettled { get; set; }
    public string SettledDate { get; set; } = "";
    public int SchemaVersion { get; set; }
    public bool NeedsManualReview { get; set; }
    public string ReviewReason { get; set; } = "";
    public string FinancialYear { get; set; } = "";
    public string DocumentStatus { get; set; } = "Issued";
    public decimal PrincipalOutstanding { get; set; }
    public decimal AmountReceived { get; set; }
    public decimal AccruedInterest { get; set; }
    public decimal PreviouslyChargedAdjustment { get; set; }
    public decimal NetTaxableInterest { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal RoundOffAdjustment { get; set; }
    public decimal DebitNoteValue { get; set; }
    public decimal CombinedOutstanding { get; set; }
    public string CalculationPeriod { get; set; } = "";
    public string CalculatedThroughDate { get; set; } = "";
    public string CancellationReason { get; set; } = "";
    public List<InterestPaymentReceipt> InterestPayments { get; set; } = [];
    public List<string> AuditTrail { get; set; } = [];
    public List<NoteRevisionRecord> Revisions { get; set; } = [];
    [JsonIgnore] public string EffectiveCalculatedThrough
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CalculatedThroughDate)) return CalculatedThroughDate.Trim();
            if (Data?.Fields is not null && Data.Fields.TryGetValue("asOf", out var asOf) && !string.IsNullOrWhiteSpace(asOf))
                return asOf.Trim();
            if (!string.IsNullOrWhiteSpace(CalculationPeriod))
            {
                var idx = CalculationPeriod.LastIndexOf(" to ", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var tail = CalculationPeriod[(idx + 4)..].Trim();
                    if (Format.TryParseDate(tail, out var pd)) return Format.Date(pd);
                    return tail;
                }
            }
            return Date;
        }
    }
    [JsonIgnore] public string Number =>
        Data.Fields.TryGetValue("noteNo", out var custom) && !string.IsNullOrWhiteSpace(custom)
            ? custom.Trim()
            : $"PDN/{Id}";
    [JsonIgnore] public string Buyer => Data.Fields.GetValueOrDefault("buyer", "");
    [JsonIgnore] public string Date => Data.Fields.GetValueOrDefault("noteDate", "");
    [JsonIgnore] public bool IsCancelled => string.Equals(DocumentStatus, "Cancelled", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public decimal EffectiveDebitNoteValue => DebitNoteValue > 0m ? DebitNoteValue : (SchemaVersion >= 2 ? 0m : Total);
    [JsonIgnore] public decimal OutstandingInterestBalance => IsCancelled || IsSettled ? 0m : Math.Max(0m, EffectiveDebitNoteValue - AmountReceived);
    [JsonIgnore] public string EffectiveStatus
    {
        get
        {
            if (IsCancelled) return "Cancelled";
            if (IsSettled || (EffectiveDebitNoteValue > 0m && AmountReceived >= EffectiveDebitNoteValue)) return "Paid";
            if (AmountReceived > 0m) return "Partially Paid";
            return "Unpaid";
        }
    }
}

public sealed class DeletedNoteRecord : NoteRecord
{
    public string TrashId { get; set; } = Guid.NewGuid().ToString("N");
    public string DeletedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
}

public sealed record BillInput(string Number, DateOnly Date, decimal Amount, decimal? GstPercent = null, string? TaxTreatment = null);
public sealed record PaymentInput(DateOnly Date, decimal Amount, string Reference = "", string Mode = "", bool IsAdvance = false);
public sealed record BreakdownRow(DateOnly From, DateOnly To, int Days, decimal Opening, decimal Payment, decimal Interest, decimal Closing, string Bill = "", string Reference = "", string Mode = "");
public sealed record TaxRateBreakdown(decimal GstPercent, string TaxTreatment, decimal TaxableInterest, decimal CgstRate, decimal CgstAmount, decimal SgstRate, decimal SgstAmount, decimal IgstRate, decimal IgstAmount, decimal TotalTax);

public sealed class CalculationInput
{
    public bool MultipleBills { get; init; }
    public decimal Gross { get; init; }
    public decimal GstPercent { get; init; }
    public DateOnly BillDate { get; init; }
    public DateOnly? CalculationDate { get; init; }
    public int GraceDays { get; init; }
    public decimal AnnualRatePercent { get; init; }
    public bool ExcludeInvoiceGst { get; init; }
    public bool ApplyInterestGst { get; init; }
    public string TaxTreatment { get; init; } = TaxTreatments.CgstSgst;
    public decimal PreviouslyChargedInterest { get; init; }
    public bool AllowAdvanceAllocation { get; init; }
    public List<BillInput> Bills { get; init; } = [];
    public List<PaymentInput> Payments { get; init; } = [];
}

public sealed class BillResult
{
    public string Number { get; init; } = "";
    public DateOnly Date { get; init; }
    public DateOnly Due { get; init; }
    public DateOnly LastPayment { get; set; }
    public decimal Amount { get; init; }
    public decimal PrincipalDue { get; set; }
    public decimal Interest { get; set; }
    public decimal GstPercent { get; set; }
    public string TaxTreatment { get; set; } = TaxTreatments.CgstSgst;
    public decimal TaxAmount { get; set; }
    public int? TotalDays => PrincipalDue == 0 ? LastPayment.DayNumber - Date.DayNumber : null;
    public int InterestDays => Math.Max(0, LastPayment.DayNumber - Due.DayNumber);
}

public sealed class CalculationResult
{
    public DateOnly CalculatedUpTo { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Gross { get; set; }
    public decimal GstPercent { get; set; }
    public int GraceDays { get; set; }
    public decimal AnnualRatePercent { get; set; }
    public decimal TotalPayments { get; set; }
    public decimal PrincipalDue { get; set; }
    public decimal InterestUpToLastPayment { get; set; }
    public decimal AdditionalInterestOnPrincipal { get; set; }
    public decimal PreviouslyChargedInterest { get; set; }
    public decimal InterestBeforeGst { get; set; }
    public string TaxTreatment { get; set; } = TaxTreatments.CgstSgst;
    public decimal CgstRate { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstRate { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstRate { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal GstOnInterest { get; set; }
    public decimal InterestRoundOff { get; set; }
    public decimal InterestIncludingGst { get; set; }
    public decimal ExtraPayment { get; set; }
    public decimal InterestReceived { get; set; }
    public decimal InterestDue { get; set; }
    public decimal ExcessCredit { get; set; }
    public decimal NetRoundOff { get; set; }
    public decimal NetPayable { get; set; }
    public DateOnly? ClearedOn { get; set; }
    public int? TotalDays { get; set; }
    public int? InterestDays { get; set; }
    public List<BreakdownRow> Rows { get; set; } = [];
    public List<BillResult> Bills { get; set; } = [];
    public List<TaxRateBreakdown> TaxBreakdowns { get; set; } = [];
}

public static class Format
{
    public static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    public static string Money(decimal amount) => amount.ToString("C2", India);
    public static string Date(DateOnly date) => date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    public static string PdfDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string FinancialYear(DateOnly date)
    {
        var startYear = date.Month >= 4 ? date.Year : date.Year - 1;
        return $"{startYear}-{(startYear + 1) % 100:D2}";
    }
    public static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value?.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static bool IsIncompleteDateInput(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var trimmed = value.Trim();
        if (TryParseDate(trimmed, out _)) return false;
        return trimmed.Length < 10 && trimmed.All(c => char.IsDigit(c) || c == '-' || c == '/');
    }

    public static DateOnly ParseDate(string? value)
    {
        if (TryParseDate(value, out var date)) return date;
        throw new ArgumentException("Enter a real date as dd-mm-yyyy.");
    }
    public static bool TryParseMoney(string? value, out decimal number)
    {
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number) && number >= 0;
    }
    public static decimal ParseMoney(string? value, string label)
    {
        if (TryParseMoney(value, out var number)) return number;
        throw new ArgumentException($"Enter a valid {label}.");
    }
}
