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
    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Company.Name) ? "Untitled Company" : Company.Name;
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
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public string Logo { get; set; } = "";
    public string SignatureImage { get; set; } = "";
    public string VoucherPrefix { get; set; } = "PDN/";
    [JsonIgnore] public string NormalizedPrefix => string.IsNullOrWhiteSpace(VoucherPrefix) ? "PDN/" : VoucherPrefix.Trim();
    public string HsnCode { get; set; } = "";
    public bool PrintBankDetails { get; set; } = true;
    public List<BankAccountData> BankAccounts { get; set; } = [];
}

public sealed class BankAccountData
{
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string IfscCode { get; set; } = "";
}

public sealed class NoteSnapshot
{
    public Dictionary<string, string> Fields { get; set; } = [];
    public List<List<string>> Bills { get; set; } = [];
    public List<List<string>> Payments { get; set; } = [];
}

public class NoteRecord
{
    public int Id { get; set; }
    public NoteSnapshot Data { get; set; } = new();
    public decimal Total { get; set; }
    public bool IsSettled { get; set; }
    public string SettledDate { get; set; } = "";
    [JsonIgnore] public string Number =>
        Data.Fields.TryGetValue("noteNo", out var custom) && !string.IsNullOrWhiteSpace(custom)
            ? custom.Trim()
            : $"PDN/{Id}";
    [JsonIgnore] public string Buyer => Data.Fields.GetValueOrDefault("buyer", "");
    [JsonIgnore] public string Date => Data.Fields.GetValueOrDefault("noteDate", "");
}

public sealed class DeletedNoteRecord : NoteRecord
{
    public string TrashId { get; set; } = Guid.NewGuid().ToString("N");
    public string DeletedAt { get; set; } = DateTimeOffset.UtcNow.ToString("O");
}

public sealed record BillInput(string Number, DateOnly Date, decimal Amount);
public sealed record PaymentInput(DateOnly Date, decimal Amount);
public sealed record BreakdownRow(DateOnly From, DateOnly To, int Days, decimal Opening, decimal Payment, decimal Interest, decimal Closing, string Bill = "");

public sealed class CalculationInput
{
    public bool MultipleBills { get; init; }
    public decimal Gross { get; init; }
    public decimal GstPercent { get; init; }
    public DateOnly BillDate { get; init; }
    public int GraceDays { get; init; }
    public decimal AnnualRatePercent { get; init; }
    public bool ExcludeInvoiceGst { get; init; }
    public bool ApplyInterestGst { get; init; }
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
    public decimal InterestBeforeGst { get; set; }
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
}

public static class Format
{
    public static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    public static string Money(decimal amount) => amount.ToString("C2", India);
    public static string Date(DateOnly date) => date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    public static DateOnly ParseDate(string? value)
    {
        if (DateOnly.TryParseExact(value, ["dd-MM-yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        throw new ArgumentException("Enter a real date as dd-mm-yyyy.");
    }
    public static decimal ParseMoney(string? value, string label)
    {
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) && number >= 0) return number;
        throw new ArgumentException($"Enter a valid {label}.");
    }
}
