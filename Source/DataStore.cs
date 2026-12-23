using System.Text.Json;

namespace InterestCalculatorNative;

public sealed class DataStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public string Folder { get; private set; }
    public string FilePath => Path.Combine(Folder, "interest-calculator-data.json");
    public CalculatorData Data { get; private set; }
    public CompanyProfile ActiveProfile { get; private set; } = new();
    public List<string> MigrationLog { get; } = [];
    public int Version { get; private set; }

    public DataStore(string? folder = null)
    {
        Folder = folder ?? AppConfig.Load().ResolveDataFolder();
        Directory.CreateDirectory(Folder);
        if (!File.Exists(FilePath))
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new CalculatorData(), Options));
        Data = Load(FilePath);
        SyncActiveProfile();
    }

    private static CalculatorData Load(string path)
    {
        var result = JsonSerializer.Deserialize<CalculatorData>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("Data file is empty.");
        if (result.Version != 1 || result.Register is null || result.Company is null || result.Register.Notes is null)
            throw new InvalidDataException("Data file is not a supported calculator file.");
        result.Register.Deleted ??= [];
        result.Companies ??= [];
        return result;
    }

    private void SyncActiveProfile()
    {
        if (Data.Companies.Count == 0)
        {
            Data.Companies.Add(new CompanyProfile
            {
                Id = "default",
                Company = Data.Company,
                Register = Data.Register
            });
            Data.ActiveCompanyId = "default";
        }

        foreach (var profile in Data.Companies)
        {
            profile.Company ??= new CompanyData();
            profile.Company.BankAccounts ??= [];
            profile.Register ??= new RegisterData();
            profile.Register.Notes ??= [];
            profile.Register.Deleted ??= [];
            profile.Customers ??= [];
            MigrateLegacyNotes(profile);
        }

        var active = Data.Companies.FirstOrDefault(c => c.Id == Data.ActiveCompanyId) ?? Data.Companies[0];
        Data.ActiveCompanyId = active.Id;
        Data.Company = active.Company;
        Data.Register = active.Register;
        ActiveProfile = active;
        MigrateActiveDesignC();
    }

    private void MigrateActiveDesignC()
    {
        var c = ActiveProfile.Company;
        var changed = false;
        if (c.CustomA4Layout is { SchemaVersion: < 9 } a4)
        {
            c.CustomA4LayoutBackup ??= JsonSerializer.Deserialize<PrintLayoutTemplate>(JsonSerializer.Serialize(a4));
            PdfRenderer.EnsureTemplateDefaults(a4, false);
            changed = true;
        }
        if (c.CustomA5Layout is { SchemaVersion: < 9 } a5)
        {
            c.CustomA5LayoutBackup ??= JsonSerializer.Deserialize<PrintLayoutTemplate>(JsonSerializer.Serialize(a5));
            PdfRenderer.EnsureTemplateDefaults(a5, true);
            changed = true;
        }
        if (changed) Save();
    }

    public void SwitchCompany(string companyId)
    {
        if (Data.Companies.All(c => c.Id != companyId))
            throw new InvalidOperationException("Selected company was not found.");
        Data.ActiveCompanyId = companyId;
        SyncActiveProfile();
        Save();
    }

    public CompanyProfile AddCompany(string name)
    {
        var profile = new CompanyProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Company = new CompanyData { Name = name.Trim() },
            Register = new RegisterData()
        };
        Data.Companies.Add(profile);
        Data.ActiveCompanyId = profile.Id;
        SyncActiveProfile();
        Save();
        return profile;
    }

    public void UpdateActiveCompany(CompanyData company)
    {
        ActiveProfile.Company = company;
        Data.Company = company;
        Save();
    }

    public void DeleteCompany(string companyId)
    {
        if (Data.Companies.Count <= 1)
            throw new InvalidOperationException("At least one company profile must remain.");
        var target = Data.Companies.FirstOrDefault(c => c.Id == companyId)
            ?? throw new InvalidOperationException("Company not found.");
        Data.Companies.Remove(target);
        if (Data.ActiveCompanyId == companyId)
            Data.ActiveCompanyId = Data.Companies[0].Id;
        SyncActiveProfile();
        Save();
    }

    public void Save()
    {
        Version++;
        Directory.CreateDirectory(Folder);
        var temp = Path.Combine(Folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(Data, Options));
            File.Move(temp, FilePath, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public void ChangeFolder(string newFolder, bool copyExistingData)
    {
        if (string.IsNullOrWhiteSpace(newFolder))
            throw new ArgumentException("Select a valid folder.");

        var normalizedNew = Path.GetFullPath(newFolder);
        var normalizedOld = Path.GetFullPath(Folder);
        Directory.CreateDirectory(normalizedNew);

        var targetFile = Path.Combine(normalizedNew, "interest-calculator-data.json");
        if (!string.Equals(normalizedNew, normalizedOld, StringComparison.OrdinalIgnoreCase))
        {
            if (copyExistingData && File.Exists(FilePath))
            {
                File.Copy(FilePath, targetFile, overwrite: true);
            }
            else if (!File.Exists(targetFile))
            {
                File.WriteAllText(targetFile, JsonSerializer.Serialize(new CalculatorData(), Options));
            }
        }

        Folder = normalizedNew;
        Data = Load(FilePath);
        SyncActiveProfile();

        var config = AppConfig.Load();
        config.DataFolder = normalizedNew;
        config.SetupCompleted = true;
        config.Save();
    }

    private void MigrateLegacyNotes(CompanyProfile profile)
    {
        var changed = false;
        foreach (var note in profile.Register.Notes)
        {
            note.InterestPayments ??= [];
            note.AuditTrail ??= [];
            if (note.SchemaVersion >= 2) continue;

            changed = true;
            try
            {
                var calc = RecalculateFromSnapshot(note.Data);
                note.PrincipalOutstanding = calc.PrincipalDue;
                note.AccruedInterest = calc.InterestBeforeGst;
                note.PreviouslyChargedAdjustment = calc.PreviouslyChargedInterest;
                note.NetTaxableInterest = Math.Max(0m, calc.InterestBeforeGst - calc.PreviouslyChargedInterest);
                note.TaxAmount = calc.GstOnInterest;
                note.RoundOffAdjustment = calc.InterestRoundOff;
                note.DebitNoteValue = calc.InterestIncludingGst;
                note.CombinedOutstanding = calc.NetPayable;
                if (string.IsNullOrWhiteSpace(note.FinancialYear))
                {
                    var dt = note.Data.Fields.TryGetValue("noteDate", out var rawDt) && DateOnly.TryParseExact(rawDt.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var pDt)
                        ? pDt
                        : DateOnly.FromDateTime(DateTime.Now);
                    note.FinancialYear = Format.FinancialYear(dt);
                }
                if (note.IsSettled && note.AmountReceived == 0m)
                    note.AmountReceived = calc.InterestIncludingGst;
                var oldTotal = note.Total;
                note.Total = calc.InterestIncludingGst;
                note.SchemaVersion = 2;
                note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Migrated v1->v2: Total {Format.Money(oldTotal)} -> DN Value {Format.Money(note.DebitNoteValue)}");
                MigrationLog.Add($"[{profile.DisplayName}] {note.Number}: migrated DN Value={Format.Money(note.DebitNoteValue)}, Principal={Format.Money(note.PrincipalOutstanding)}");
            }
            catch (Exception ex)
            {
                note.NeedsManualReview = true;
                note.ReviewReason = $"Legacy migration could not recalculate snapshot: {ex.Message}";
                note.SchemaVersion = 2;
                note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Migration flagged for manual review: {ex.Message}");
                MigrationLog.Add($"[{profile.DisplayName}] {note.Number}: FLAGGED FOR MANUAL REVIEW ({ex.Message})");
            }
        }
        if (changed) Save();
    }

    public static CalculationResult RecalculateFromSnapshot(NoteSnapshot snapshot)
    {
        var f = snapshot.Fields;
        var multi = f.GetValueOrDefault("mode") == "multi";
        var payments = snapshot.Payments
            .Where(p => p.Count >= 2 && (!string.IsNullOrWhiteSpace(p[0]) || !string.IsNullOrWhiteSpace(p[1])))
            .Select(p => new PaymentInput(
                Format.ParseDate(p[0]),
                Format.ParseMoney(p[1], "payment amount"),
                p.ElementAtOrDefault(2) ?? "",
                p.ElementAtOrDefault(3) ?? "",
                string.Equals(p.ElementAtOrDefault(4), "advance", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var bills = multi
            ? snapshot.Bills.Select(b => new BillInput(
                b.ElementAtOrDefault(0)?.Trim() ?? "",
                Format.ParseDate(b.ElementAtOrDefault(1)),
                Format.ParseMoney(b.ElementAtOrDefault(2), "bill amount"),
                decimal.TryParse(b.ElementAtOrDefault(3), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var bGst) ? bGst : null,
                string.IsNullOrWhiteSpace(b.ElementAtOrDefault(4)) ? null : b[4])).ToList()
            : [];

        return InterestEngine.Calculate(new CalculationInput
        {
            MultipleBills = multi,
            Gross = multi ? bills.Sum(b => b.Amount) : Format.ParseMoney(f.GetValueOrDefault("amount"), "bill amount"),
            GstPercent = Format.ParseMoney(f.GetValueOrDefault("gst", "5"), "GST rate"),
            BillDate = multi ? bills.MinBy(b => b.Date)?.Date ?? default : Format.ParseDate(f.GetValueOrDefault("bill")),
            CalculationDate = !string.IsNullOrWhiteSpace(f.GetValueOrDefault("asOf")) ? Format.ParseDate(f["asOf"]) : null,
            GraceDays = int.TryParse(f.GetValueOrDefault("grace"), out var grace) ? grace : 0,
            AnnualRatePercent = Format.ParseMoney(f.GetValueOrDefault("rate"), "annual interest rate"),
            ExcludeInvoiceGst = f.GetValueOrDefault("basis") == "net",
            ApplyInterestGst = f.GetValueOrDefault("tax", "yes") != "no",
            TaxTreatment = f.GetValueOrDefault("taxTreatment", TaxTreatments.CgstSgst),
            AllowAdvanceAllocation = payments.Any(p => p.IsAdvance),
            Bills = bills,
            Payments = payments
        });
    }

    public int NextAvailableNumber(string? financialYear = null) =>
        NextAvailableNumberFor(ActiveProfile, financialYear);

    public static int NextAvailableNumberFor(CompanyProfile profile, string? financialYear = null)
    {
        if (profile.Company.UseFinancialYearReset && !string.IsNullOrWhiteSpace(financialYear))
        {
            var maxFy = profile.Register.Notes
                .Where(n => string.Equals(n.FinancialYear, financialYear, StringComparison.OrdinalIgnoreCase))
                .Select(n => n.Id)
                .DefaultIfEmpty(0)
                .Max();
            return maxFy + 1;
        }

        var maxExisting = profile.Register.Notes
            .Select(note => note.Id)
            .DefaultIfEmpty(0)
            .Max();
        return maxExisting + 1;
    }

    public static (int Id, string FinancialYear, string FormattedNumber) PreviewNextNumberFor(CompanyProfile profile, string? existingFy, NoteSnapshot snapshot)
    {
        var issueDate = snapshot.Fields.TryGetValue("noteDate", out var rawDate) && DateOnly.TryParseExact(rawDate.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDate)
            ? parsedDate
            : DateOnly.FromDateTime(DateTime.Now);
        var fy = string.IsNullOrWhiteSpace(existingFy) ? Format.FinancialYear(issueDate) : existingFy;
        var nextId = NextAvailableNumberFor(profile, fy);
        var prefix = profile.Company.NormalizedPrefix;
        var formatted = profile.Company.UseFinancialYearReset ? $"{prefix}{fy}/{nextId}" : $"{prefix}{nextId}";
        return (nextId, fy, formatted);
    }

    public (string OldNumber, string NewNumber, string TargetCompanyName) TransferNoteToCompany(int noteId, string targetCompanyId)
    {
        var note = ActiveProfile.Register.Notes.FirstOrDefault(n => n.Id == noteId)
            ?? throw new InvalidOperationException("Debit note not found.");
        var target = Data.Companies.FirstOrDefault(c => c.Id == targetCompanyId)
            ?? throw new InvalidOperationException("Selected company was not found.");
        if (target.Id == ActiveProfile.Id)
            throw new InvalidOperationException("Please select a different company.");

        var oldId = note.Id;
        var oldNumber = note.Number;
        var (newId, fy, newNumber) = PreviewNextNumberFor(target, note.FinancialYear, note.Data);

        note.Id = newId;
        note.FinancialYear = fy;
        note.Data ??= new NoteSnapshot();
        note.Data.Fields["noteNo"] = newNumber;
        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Transferred from {ActiveProfile.DisplayName} ({oldNumber}) to {target.DisplayName} ({newNumber})");

        ActiveProfile.Register.Notes.Remove(note);
        if (!ActiveProfile.Company.UseFinancialYearReset && ActiveProfile.Register.Next == oldId + 1)
        {
            var maxRemaining = ActiveProfile.Register.Notes.Select(n => n.Id)
                .Concat(ActiveProfile.Register.Deleted.Select(d => d.Id))
                .DefaultIfEmpty(0)
                .Max();
            ActiveProfile.Register.Next = Math.Max(1, maxRemaining + 1);
        }

        target.Register.Notes.Add(note);
        if (!target.Company.UseFinancialYearReset)
            target.Register.Next = Math.Max(target.Register.Next, newId + 1);

        Save();
        return (oldNumber, newNumber, target.DisplayName);
    }

    public NoteRecord SaveNote(int? existingId, NoteSnapshot snapshot, decimal debitNoteValue, int? desiredId = null, CalculationResult? result = null)
    {
        var issueDate = snapshot.Fields.TryGetValue("noteDate", out var rawDate) && DateOnly.TryParseExact(rawDate.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDate)
            ? parsedDate
            : DateOnly.FromDateTime(DateTime.Now);
        var existing = existingId is not null ? Data.Register.Notes.FirstOrDefault(n => n.Id == existingId.Value) : null;
        var fy = string.IsNullOrWhiteSpace(existing?.FinancialYear) ? Format.FinancialYear(issueDate) : existing.FinancialYear;

        var id = desiredId ?? existingId ?? NextAvailableNumber(fy);
        if (id <= 0)
            throw new InvalidOperationException("Debit note number must be 1 or greater.");
        if (existingId is not null && existing is null)
            throw new InvalidOperationException("This debit note has been deleted. Start a new debit note.");

        var prefix = Data.Company.NormalizedPrefix;
        var defaultNumber = Data.Company.UseFinancialYearReset ? $"{prefix}{fy}/{id}" : $"{prefix}{id}";
        var targetNumber = snapshot.Fields.TryGetValue("noteNo", out var customNo) && !string.IsNullOrWhiteSpace(customNo)
            ? customNo.Trim()
            : defaultNumber;

        if (Data.Register.Notes.Any(n => n.Id != existingId &&
            (string.Equals(n.Number, targetNumber, StringComparison.OrdinalIgnoreCase) ||
             (!Data.Company.UseFinancialYearReset && n.Id == id) ||
             (Data.Company.UseFinancialYearReset && n.Id == id && string.Equals(n.FinancialYear, fy, StringComparison.OrdinalIgnoreCase)))))
            throw new InvalidOperationException($"{targetNumber} already exists.");

        var dnValue = result?.InterestIncludingGst ?? debitNoteValue;
        var trail = existing?.AuditTrail is { Count: > 0 } ? new List<string>(existing.AuditTrail) : new List<string>();
        trail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — {(existing is null ? "Issued" : "Revised")} ({targetNumber}, DN Value: {Format.Money(dnValue)})");

        var note = new NoteRecord
        {
            Id = id,
            SchemaVersion = 2,
            Data = snapshot,
            Total = dnValue,
            DebitNoteValue = dnValue,
            PrincipalOutstanding = result?.PrincipalDue ?? existing?.PrincipalOutstanding ?? 0m,
            AccruedInterest = result?.InterestBeforeGst ?? existing?.AccruedInterest ?? 0m,
            PreviouslyChargedAdjustment = result?.PreviouslyChargedInterest ?? existing?.PreviouslyChargedAdjustment ?? 0m,
            NetTaxableInterest = result is not null ? Math.Max(0m, result.InterestBeforeGst - result.PreviouslyChargedInterest) : (existing?.NetTaxableInterest ?? 0m),
            TaxAmount = result?.GstOnInterest ?? existing?.TaxAmount ?? 0m,
            RoundOffAdjustment = result?.InterestRoundOff ?? existing?.RoundOffAdjustment ?? 0m,
            CombinedOutstanding = result?.NetPayable ?? existing?.CombinedOutstanding ?? dnValue,
            IsSettled = existing?.IsSettled ?? false,
            SettledDate = existing?.SettledDate ?? "",
            FinancialYear = fy,
            DocumentStatus = existing?.DocumentStatus ?? "Issued",
            AmountReceived = existing?.AmountReceived ?? 0m,
            InterestPayments = existing?.InterestPayments ?? [],
            CalculationPeriod = result is not null ? $"{Format.PdfDate(result.DueDate)} to {Format.PdfDate(result.CalculatedUpTo)}" : (existing?.CalculationPeriod ?? ""),
            CancellationReason = existing?.CancellationReason ?? "",
            AuditTrail = trail
        };
        if (existingId is not null)
            Data.Register.Notes.RemoveAll(n => n.Id == existingId.Value);
        Data.Register.Notes.Add(note);
        if (!Data.Company.UseFinancialYearReset)
            Data.Register.Next = NextAvailableNumber();
        Save();
        return note;
    }

    public void RecordInterestPayment(int id, DateOnly date, decimal amount, string reference = "", string mode = "")
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        if (note.IsCancelled)
            throw new InvalidOperationException("Cannot record payment against a cancelled debit note.");
        if (amount <= 0m)
            throw new ArgumentException("Payment amount must be greater than zero.");
        if (amount > note.OutstandingInterestBalance)
            throw new ArgumentException($"Payment ({Format.Money(amount)}) exceeds outstanding interest balance ({Format.Money(note.OutstandingInterestBalance)}).");

        note.InterestPayments ??= [];
        note.InterestPayments.Add(new InterestPaymentReceipt
        {
            Date = Format.Date(date),
            Amount = amount,
            Reference = reference.Trim(),
            Mode = mode.Trim()
        });
        RecalculateNoteReceipts(note);
        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Interest receipt recorded: {Format.Money(amount)} on {Format.PdfDate(date)} ({mode} {reference})".Trim());
        Save();
    }

    public void DeleteInterestPayment(int id, string receiptId)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        if (note.IsCancelled)
            throw new InvalidOperationException("Cannot modify payments on a cancelled debit note.");
        var receipt = note.InterestPayments?.FirstOrDefault(r => r.Id == receiptId && !r.IsReversed)
            ?? throw new InvalidOperationException("Interest payment transaction not found.");

        note.InterestPayments!.Remove(receipt);
        RecalculateNoteReceipts(note);
        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Interest receipt deleted: {Format.Money(receipt.Amount)} on {receipt.Date}");
        Save();
    }

    public void ReverseInterestPayment(int id, string receiptId, string reason)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        var receipt = note.InterestPayments?.FirstOrDefault(r => r.Id == receiptId && !r.IsReversed)
            ?? throw new InvalidOperationException("Receipt not found or already reversed.");
        receipt.IsReversed = true;
        receipt.ReversalReason = reason.Trim();
        RecalculateNoteReceipts(note);
        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Interest receipt reversed ({Format.Money(receipt.Amount)}): {receipt.ReversalReason}");
        Save();
    }

    private static void RecalculateNoteReceipts(NoteRecord note)
    {
        var received = note.InterestPayments.Where(r => !r.IsReversed).Sum(r => r.Amount);
        note.AmountReceived = Math.Max(0m, Math.Round(received, 2, MidpointRounding.AwayFromZero));
        note.IsSettled = note.EffectiveDebitNoteValue > 0m && note.AmountReceived >= note.EffectiveDebitNoteValue;
        note.SettledDate = note.IsSettled
            ? (note.InterestPayments.Where(r => !r.IsReversed).LastOrDefault()?.Date ?? Format.Date(DateOnly.FromDateTime(DateTime.Now)))
            : "";
    }

    public void CancelNote(int id, string reason)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        note.DocumentStatus = "Cancelled";
        note.CancellationReason = reason.Trim();
        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Cancelled: {note.CancellationReason}");
        Save();
    }

    public CustomerData? FindCustomer(string name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : ActiveProfile.Customers.FirstOrDefault(c => string.Equals(c.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    public CustomerData UpsertCustomer(CustomerData customer)
    {
        var existing = ActiveProfile.Customers.FirstOrDefault(c =>
            c.Id == customer.Id || string.Equals(c.Name.Trim(), customer.Name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            customer.Id = existing.Id;
            ActiveProfile.Customers.Remove(existing);
        }
        ActiveProfile.Customers.Add(customer);
        Save();
        return customer;
    }

    public (decimal PreviouslyChargedInterest, decimal PreviouslyReceivedInterest, decimal UnpaidPreviousDebitNotes, List<string> MatchingNoteNumbers) GetPreviousChargesForInvoices(
        string buyer, IEnumerable<string> invoiceNumbers, int? excludeNoteId = null)
    {
        var invSet = invoiceNumbers.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(buyer) || invSet.Count == 0) return (0m, 0m, 0m, []);

        decimal charged = 0m;
        decimal received = 0m;
        decimal unpaid = 0m;
        var numbers = new List<string>();
        foreach (var note in Data.Register.Notes)
        {
            if (excludeNoteId is not null && note.Id == excludeNoteId.Value) continue;
            if (note.IsCancelled) continue;
            if (!string.Equals(note.Buyer.Trim(), buyer.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

            var noteInvoices = note.Data.Fields.GetValueOrDefault("mode") == "multi"
                ? note.Data.Bills.Select(b => b.ElementAtOrDefault(0)?.Trim() ?? "")
                : [note.Data.Fields.GetValueOrDefault("invoice", "").Trim()];

            if (noteInvoices.Any(inv => invSet.Contains(inv)))
            {
                charged += note.NetTaxableInterest > 0m ? note.NetTaxableInterest : note.AccruedInterest;
                received += note.AmountReceived;
                unpaid += note.OutstandingInterestBalance;
                numbers.Add(note.Number);
            }
        }
        return (charged, received, unpaid, numbers);
    }

    public void ToggleSettled(int id, bool isSettled)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        if (note.IsCancelled)
            throw new InvalidOperationException("Cannot change payment status of a cancelled debit note.");

        if (isSettled)
        {
            note.IsSettled = true;
            note.SettledDate = Format.Date(DateOnly.FromDateTime(DateTime.Now));
            if (note.AmountReceived < note.EffectiveDebitNoteValue)
                note.AmountReceived = note.EffectiveDebitNoteValue;
        }
        else
        {
            RecalculateNoteReceipts(note);
        }

        note.AuditTrail ??= [];
        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Marked {note.EffectiveStatus}");
        Save();
    }

    public sealed record InterestUpdatePreview(
        DateOnly PreviousAsOf,
        DateOnly NewAsOf,
        int AdditionalElapsedDays,
        decimal OutstandingPrincipal,
        decimal PreviouslyChargedUnpaidInterest,
        decimal TotalCalculationBase,
        decimal AnnualRatePercent,
        decimal GstRatePercent,
        bool ApplyGst,
        decimal PreviousDebitNoteValue,
        decimal AdditionalInterest,
        decimal AdditionalGst,
        decimal RevisedAccruedInterest,
        decimal RevisedGst,
        decimal RevisedRoundOff,
        decimal DeltaRoundOff,
        decimal RevisedDebitNoteValue,
        decimal InterestPaymentsReceived,
        decimal RevisedOutstandingInterest,
        decimal CombinedOutstanding,
        NoteSnapshot UpdatedSnapshot,
        DateOnly DueDate);

    public static InterestUpdatePreview PreviewInterestUpdate(NoteRecord note, DateOnly newAsOf)
    {
        var prevAsOfStr = note.EffectiveCalculatedThrough;
        if (!Format.TryParseDate(prevAsOfStr, out var prevAsOf))
            prevAsOf = newAsOf;

        var clonedSnap = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(note.Data, Options), Options) ?? new NoteSnapshot();
        clonedSnap.Fields["asOf"] = Format.Date(newAsOf);

        var baseCalc = RecalculateFromSnapshot(clonedSnap);
        var f = clonedSnap.Fields;
        var rate = Format.ParseMoney(f.GetValueOrDefault("rate", "0"), "annual interest rate");
        var gstRate = Format.ParseMoney(f.GetValueOrDefault("gst", "5"), "GST rate");
        var applyGst = f.GetValueOrDefault("tax", "yes") != "no";

        var elapsedDays = Math.Max(0, newAsOf.DayNumber - prevAsOf.DayNumber);
        var closingPrincipal = Math.Max(0m, baseCalc.PrincipalDue);

        // Compute opening principal as of prevAsOf using existing calculation rules
        // Exclude invoice payments dated strictly after prevAsOf so InterestEngine doesn't reject asOf < paymentDate
        var openingSnap = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(note.Data, Options), Options) ?? new NoteSnapshot();
        openingSnap.Fields["asOf"] = Format.Date(prevAsOf);
        if (openingSnap.Payments is not null)
        {
            openingSnap.Payments = openingSnap.Payments
                .Where(p => p.Count >= 2 && Format.TryParseDate(p[0], out var pd) && pd <= prevAsOf)
                .ToList();
        }
        var openingPrincipal = Math.Max(0m, RecalculateFromSnapshot(openingSnap).PrincipalDue);

        // Exclude separately recorded GST from the interest-bearing balance.
        var prevAccrued = note.AccruedInterest > 0m ? note.AccruedInterest : baseCalc.InterestBeforeGst;
        var prevGst = note.TaxAmount > 0m || note.AccruedInterest > 0m ? note.TaxAmount : baseCalc.GstOnInterest;
        var prevDn = note.EffectiveDebitNoteValue > 0m ? note.EffectiveDebitNoteValue : baseCalc.InterestIncludingGst;

        // Parse dated invoice principal payments inside (prevAsOf, newAsOf]
        var principalEvents = new Dictionary<DateOnly, decimal>();
        if (note.Data?.Payments is not null)
        {
            foreach (var p in note.Data.Payments)
            {
                if (p.Count < 2 || string.IsNullOrWhiteSpace(p[0]) || string.IsNullOrWhiteSpace(p[1])) continue;
                if (!Format.TryParseDate(p[0], out var pd) || pd <= prevAsOf || pd > newAsOf) continue;
                if (!Format.TryParseMoney(p[1], out var pa) || pa <= 0m) continue;
                principalEvents[pd] = principalEvents.GetValueOrDefault(pd) + pa;
            }
        }

        // Parse dated non-reversed interest payment receipts
        var datedReceipts = new List<(DateOnly Date, decimal Amount)>();
        if (note.InterestPayments is not null)
        {
            foreach (var r in note.InterestPayments)
            {
                if (r.IsReversed || r.Amount <= 0m) continue;
                if (Format.TryParseDate(r.Date, out var rd))
                    datedReceipts.Add((rd, r.Amount));
            }
        }

        decimal openingIntPaid;
        var interestEvents = new Dictionary<DateOnly, decimal>();
        if (datedReceipts.Count > 0)
        {
            openingIntPaid = datedReceipts.Where(x => x.Date <= prevAsOf).Sum(x => x.Amount);
            foreach (var (rd, amt) in datedReceipts.Where(x => x.Date > prevAsOf && x.Date <= newAsOf))
                interestEvents[rd] = interestEvents.GetValueOrDefault(rd) + amt;
        }
        else
        {
            openingIntPaid = note.AmountReceived;
        }

        var openingUnpaidInterest = Math.Max(0m, prevAccrued - Math.Min(prevAccrued, openingIntPaid));
        var openingBase = openingPrincipal + openingUnpaidInterest;

        // Split (prevAsOf, newAsOf] at every recorded principal or interest payment date
        var addInterest = 0m;
        if (elapsedDays > 0 && rate > 0m)
        {
            var eventDates = principalEvents.Keys
                .Concat(interestEvents.Keys)
                .Append(newAsOf)
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            var cursor = prevAsOf;
            var curPrincipal = openingPrincipal;
            var curIntPaid = openingIntPaid;
            decimal rawAddInterest = 0m;

            foreach (var segEnd in eventDates)
            {
                var segDays = segEnd.DayNumber - cursor.DayNumber;
                if (segDays > 0)
                {
                    var curUnpaidInt = Math.Max(0m, prevAccrued - Math.Min(prevAccrued, curIntPaid));
                    var segBase = curPrincipal + curUnpaidInt;
                    if (segBase > 0m)
                        rawAddInterest += segBase * (rate / 100m) * segDays / 365m;
                }

                if (principalEvents.TryGetValue(segEnd, out var pPay))
                    curPrincipal = Math.Max(0m, curPrincipal - pPay);
                if (interestEvents.TryGetValue(segEnd, out var iPay))
                    curIntPaid += iPay;

                cursor = segEnd;
            }

            addInterest = Math.Round(rawAddInterest, 2, MidpointRounding.AwayFromZero);
        }

        var addGst = applyGst && addInterest > 0m && gstRate > 0m
            ? Math.Round(addInterest * (gstRate / 100m), 2, MidpointRounding.AwayFromZero)
            : 0m;

        var revAccrued = prevAccrued + addInterest;
        var revGst = prevGst + addGst;
        var revRaw = revAccrued + revGst;
        var revDn = Math.Round(revRaw, 0, MidpointRounding.AwayFromZero);
        var revRoundOff = revDn - revRaw;
        var deltaRoundOff = revRoundOff - note.RoundOffAdjustment;
        var revOutstanding = Math.Max(0m, revDn - note.AmountReceived);
        var combined = Math.Round(closingPrincipal + revDn, 0, MidpointRounding.AwayFromZero);

        return new InterestUpdatePreview(
            prevAsOf, newAsOf, elapsedDays,
            openingPrincipal, openingUnpaidInterest, openingBase,
            rate, gstRate, applyGst,
            prevDn, addInterest, addGst,
            revAccrued, revGst, revRoundOff, deltaRoundOff,
            revDn, note.AmountReceived, revOutstanding, combined,
            clonedSnap, baseCalc.DueDate);
    }

    public NoteRecord ApplyInterestUpdate(int noteId, InterestUpdatePreview preview)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == noteId)
            ?? throw new InvalidOperationException("Debit note not found.");
        if (note.IsCancelled)
            throw new InvalidOperationException("Cannot update a cancelled debit note.");
        if (note.IsSettled)
            throw new InvalidOperationException("Cannot update a fully settled debit note.");

        note.Revisions ??= [];
        note.AuditTrail ??= [];

        var prevAsOfStr = Format.Date(preview.PreviousAsOf);
        var newAsOfStr = Format.Date(preview.NewAsOf);

        if (note.Revisions.Count == 0)
        {
            var origSnap = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(note.Data, Options), Options) ?? new NoteSnapshot();
            note.Revisions.Add(new NoteRevisionRecord
            {
                RevisionNumber = 0,
                Label = "Original",
                SavedAt = DateTimeOffset.UtcNow.ToString("O"),
                PreviousCalculatedThrough = prevAsOfStr,
                UpdatedCalculatedThrough = prevAsOfStr,
                PreviousDebitNoteValue = preview.PreviousDebitNoteValue,
                UpdatedDebitNoteValue = preview.PreviousDebitNoteValue,
                AdditionalInterest = 0m,
                AdditionalGst = 0m,
                RoundOffAdjustment = note.RoundOffAdjustment,
                InterestReceivedAtRevision = note.AmountReceived,
                OutstandingAtRevision = Math.Max(0m, preview.PreviousDebitNoteValue - note.AmountReceived),
                Snapshot = origSnap
            });
        }

        // Update SAME NoteRecord in place (preserving Id, Number, issue date, InterestPayments, AmountReceived, remarks)
        note.Data = preview.UpdatedSnapshot;
        note.CalculatedThroughDate = newAsOfStr;
        note.PrincipalOutstanding = Math.Max(0m, RecalculateFromSnapshot(preview.UpdatedSnapshot).PrincipalDue);
        note.AccruedInterest = preview.RevisedAccruedInterest;
        note.NetTaxableInterest = Math.Max(0m, preview.RevisedAccruedInterest - note.PreviouslyChargedAdjustment);
        note.TaxAmount = preview.RevisedGst;
        note.RoundOffAdjustment = preview.RevisedRoundOff;
        note.DebitNoteValue = preview.RevisedDebitNoteValue;
        note.Total = preview.RevisedDebitNoteValue;
        note.CombinedOutstanding = preview.CombinedOutstanding;
        note.CalculationPeriod = $"{Format.PdfDate(preview.DueDate)} to {Format.PdfDate(preview.NewAsOf)}";

        var revNum = note.Revisions.Max(r => r.RevisionNumber) + 1;
        var snapCopy = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(preview.UpdatedSnapshot, Options), Options) ?? new NoteSnapshot();
        note.Revisions.Add(new NoteRevisionRecord
        {
            RevisionNumber = revNum,
            Label = $"Revision {revNum}",
            SavedAt = DateTimeOffset.UtcNow.ToString("O"),
            PreviousCalculatedThrough = prevAsOfStr,
            UpdatedCalculatedThrough = newAsOfStr,
            PreviousDebitNoteValue = preview.PreviousDebitNoteValue,
            UpdatedDebitNoteValue = preview.RevisedDebitNoteValue,
            AdditionalInterest = preview.AdditionalInterest,
            AdditionalGst = preview.AdditionalGst,
            RoundOffAdjustment = preview.RevisedRoundOff,
            InterestReceivedAtRevision = note.AmountReceived,
            OutstandingAtRevision = preview.RevisedOutstandingInterest,
            Snapshot = snapCopy
        });

        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Updated interest through {newAsOfStr} on base {Format.Money(preview.TotalCalculationBase)} ({Format.Money(preview.PreviousDebitNoteValue)} -> {Format.Money(preview.RevisedDebitNoteValue)}, +{Format.Money(preview.AdditionalInterest)} excl. GST)");
        Save();
        return note;
    }

    public NoteRecord ApplyInterestUpdate(
        int noteId,
        DateOnly newAsOf,
        CalculationResult updatedCalc,
        NoteSnapshot updatedSnapshot,
        string previousAsOf,
        decimal previousDnValue)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == noteId)
            ?? throw new InvalidOperationException("Debit note not found.");
        if (note.IsCancelled)
            throw new InvalidOperationException("Cannot update a cancelled debit note.");
        if (note.IsSettled)
            throw new InvalidOperationException("Cannot update a fully settled debit note.");

        note.Revisions ??= [];
        note.AuditTrail ??= [];

        // Preserve original issued snapshot before the first revision
        if (note.Revisions.Count == 0)
        {
            var origSnap = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(note.Data, Options), Options) ?? new NoteSnapshot();
            note.Revisions.Add(new NoteRevisionRecord
            {
                RevisionNumber = 0,
                Label = "Original",
                SavedAt = DateTimeOffset.UtcNow.ToString("O"),
                PreviousCalculatedThrough = previousAsOf,
                UpdatedCalculatedThrough = previousAsOf,
                PreviousDebitNoteValue = previousDnValue,
                UpdatedDebitNoteValue = previousDnValue,
                AdditionalInterest = 0m,
                AdditionalGst = 0m,
                RoundOffAdjustment = note.RoundOffAdjustment,
                InterestReceivedAtRevision = note.AmountReceived,
                OutstandingAtRevision = Math.Max(0m, previousDnValue - note.AmountReceived),
                Snapshot = origSnap
            });
        }

        var prevAccrued = note.AccruedInterest;
        var prevGst = note.TaxAmount;
        var addInterest = updatedCalc.InterestBeforeGst - prevAccrued;
        var addGst = updatedCalc.GstOnInterest - prevGst;
        var newAsOfStr = Format.Date(newAsOf);

        // Update the SAME record in place (preserving Id, Number, issue date, InterestPayments, AmountReceived, remarks)
        note.Data = updatedSnapshot;
        note.CalculatedThroughDate = newAsOfStr;
        note.PrincipalOutstanding = updatedCalc.PrincipalDue;
        note.AccruedInterest = updatedCalc.InterestBeforeGst;
        note.PreviouslyChargedAdjustment = updatedCalc.PreviouslyChargedInterest;
        note.NetTaxableInterest = Math.Max(0m, updatedCalc.InterestBeforeGst - updatedCalc.PreviouslyChargedInterest);
        note.TaxAmount = updatedCalc.GstOnInterest;
        note.RoundOffAdjustment = updatedCalc.InterestRoundOff;
        note.DebitNoteValue = updatedCalc.InterestIncludingGst;
        note.Total = updatedCalc.InterestIncludingGst;
        note.CombinedOutstanding = updatedCalc.NetPayable;
        note.CalculationPeriod = $"{Format.PdfDate(updatedCalc.DueDate)} to {Format.PdfDate(updatedCalc.CalculatedUpTo)}";

        var revNum = note.Revisions.Max(r => r.RevisionNumber) + 1;
        var snapCopy = JsonSerializer.Deserialize<NoteSnapshot>(JsonSerializer.Serialize(updatedSnapshot, Options), Options) ?? new NoteSnapshot();
        note.Revisions.Add(new NoteRevisionRecord
        {
            RevisionNumber = revNum,
            Label = $"Revision {revNum}",
            SavedAt = DateTimeOffset.UtcNow.ToString("O"),
            PreviousCalculatedThrough = previousAsOf,
            UpdatedCalculatedThrough = newAsOfStr,
            PreviousDebitNoteValue = previousDnValue,
            UpdatedDebitNoteValue = updatedCalc.InterestIncludingGst,
            AdditionalInterest = addInterest,
            AdditionalGst = addGst,
            RoundOffAdjustment = updatedCalc.InterestRoundOff,
            InterestReceivedAtRevision = note.AmountReceived,
            OutstandingAtRevision = Math.Max(0m, updatedCalc.InterestIncludingGst - note.AmountReceived),
            Snapshot = snapCopy
        });

        note.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Updated interest through {newAsOfStr} ({Format.Money(previousDnValue)} -> {Format.Money(updatedCalc.InterestIncludingGst)}, {Format.Money(addInterest)} excl. GST)");
        Save();
        return note;
    }

    public void Delete(int id)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("PDN not found.");
        Data.Register.Notes.Remove(note);
        Data.Register.Deleted.Add(new DeletedNoteRecord
        {
            Id = note.Id,
            SchemaVersion = note.SchemaVersion,
            Data = note.Data,
            Total = note.Total,
            DebitNoteValue = note.DebitNoteValue,
            PrincipalOutstanding = note.PrincipalOutstanding,
            AccruedInterest = note.AccruedInterest,
            PreviouslyChargedAdjustment = note.PreviouslyChargedAdjustment,
            NetTaxableInterest = note.NetTaxableInterest,
            TaxAmount = note.TaxAmount,
            RoundOffAdjustment = note.RoundOffAdjustment,
            CombinedOutstanding = note.CombinedOutstanding,
            IsSettled = note.IsSettled,
            SettledDate = note.SettledDate,
            FinancialYear = note.FinancialYear,
            DocumentStatus = note.DocumentStatus,
            AmountReceived = note.AmountReceived,
            CalculationPeriod = note.CalculationPeriod,
            CancellationReason = note.CancellationReason,
            InterestPayments = note.InterestPayments ?? [],
            AuditTrail = note.AuditTrail ?? []
        });
        if (!Data.Company.UseFinancialYearReset)
            Data.Register.Next = NextAvailableNumber();
        Save();
    }

    public NoteRecord Restore(string trashId)
    {
        var note = Data.Register.Deleted.FirstOrDefault(n => n.TrashId == trashId)
            ?? throw new InvalidOperationException("Deleted PDN not found.");
        var fy = note.FinancialYear;
        var idExists = Data.Register.Notes.Any(n =>
            n.Id == note.Id &&
            (!Data.Company.UseFinancialYearReset || string.Equals(n.FinancialYear, fy, StringComparison.OrdinalIgnoreCase)));
        var id = idExists ? NextAvailableNumber(fy) : note.Id;
        var restored = new NoteRecord
        {
            Id = id,
            SchemaVersion = note.SchemaVersion,
            Data = note.Data,
            Total = note.Total,
            DebitNoteValue = note.DebitNoteValue,
            PrincipalOutstanding = note.PrincipalOutstanding,
            AccruedInterest = note.AccruedInterest,
            PreviouslyChargedAdjustment = note.PreviouslyChargedAdjustment,
            NetTaxableInterest = note.NetTaxableInterest,
            TaxAmount = note.TaxAmount,
            RoundOffAdjustment = note.RoundOffAdjustment,
            CombinedOutstanding = note.CombinedOutstanding,
            IsSettled = note.IsSettled,
            SettledDate = note.SettledDate,
            FinancialYear = fy,
            DocumentStatus = note.DocumentStatus,
            AmountReceived = note.AmountReceived,
            CalculationPeriod = note.CalculationPeriod,
            CancellationReason = note.CancellationReason,
            InterestPayments = note.InterestPayments ?? [],
            AuditTrail = note.AuditTrail ?? []
        };
        if (idExists && restored.Data?.Fields is not null)
        {
            var prefix = Data.Company.NormalizedPrefix;
            restored.Data.Fields["noteNo"] = Data.Company.UseFinancialYearReset ? $"{prefix}{fy}/{id}" : $"{prefix}{id}";
            restored.AuditTrail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — Restored from Trash; reassigned from {note.Number} to {restored.Number} to avoid duplicate");
        }
        Data.Register.Deleted.Remove(note);
        Data.Register.Notes.Add(restored);
        if (!Data.Company.UseFinancialYearReset)
            Data.Register.Next = NextAvailableNumber();
        Save();
        return restored;
    }

    public void ExportBackup(string target) => File.Copy(FilePath, target, true);

    public void RestoreBackup(string source)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(source));
        if (document.RootElement.TryGetProperty("version", out _))
        {
            Data = Load(source);
        }
        else
        {
            var register = JsonSerializer.Deserialize<RegisterData>(document.RootElement.GetRawText(), Options)
                ?? throw new InvalidDataException("Backup is invalid.");
            register.Deleted ??= [];
            ActiveProfile.Register = register;
            Data.Register = register;
        }
        SyncActiveProfile();
        Save();
    }
}
