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
        }

        var active = Data.Companies.FirstOrDefault(c => c.Id == Data.ActiveCompanyId) ?? Data.Companies[0];
        Data.ActiveCompanyId = active.Id;
        Data.Company = active.Company;
        Data.Register = active.Register;
        ActiveProfile = active;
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

    public int NextAvailableNumber()
    {
        var maxExisting = Data.Register.Notes.Select(note => note.Id)
            .Concat(Data.Register.Deleted.Select(deleted => deleted.Id))
            .DefaultIfEmpty(0)
            .Max();
        return Math.Max(Data.Register.Next, maxExisting + 1);
    }

    public NoteRecord SaveNote(int? existingId, NoteSnapshot snapshot, decimal total, int? desiredId = null, CalculationResult? result = null)
    {
        var id = desiredId ?? existingId ?? NextAvailableNumber();
        if (id <= 0)
            throw new InvalidOperationException("Debit note number must be 1 or greater.");
        if (existingId is not null && !Data.Register.Notes.Any(n => n.Id == existingId.Value))
            throw new InvalidOperationException("This debit note has been deleted. Start a new debit note.");
        var prefix = Data.Company.NormalizedPrefix;
        var targetNumber = snapshot.Fields.TryGetValue("noteNo", out var customNo) && !string.IsNullOrWhiteSpace(customNo)
            ? customNo.Trim()
            : $"{prefix}{id}";
        if (Data.Register.Notes.Any(n => n.Id != existingId && (n.Id == id || string.Equals(n.Number, targetNumber, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException($"{targetNumber} already exists.");

        var existing = existingId is not null ? Data.Register.Notes.FirstOrDefault(n => n.Id == existingId.Value) : null;
        var issueDate = snapshot.Fields.TryGetValue("noteDate", out var rawDate) && DateOnly.TryParseExact(rawDate.Trim(), ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDate)
            ? parsedDate
            : DateOnly.FromDateTime(DateTime.Now);
        var fy = Format.FinancialYear(issueDate);
        var trail = existing?.AuditTrail is { Count: > 0 } ? new List<string>(existing.AuditTrail) : new List<string>();
        trail.Add($"{DateTime.Now:dd/MM/yyyy HH:mm} — {(existing is null ? "Issued" : "Revised")} ({targetNumber}, {Format.Money(total)})");

        var note = new NoteRecord
        {
            Id = id,
            Data = snapshot,
            Total = total,
            IsSettled = existing?.IsSettled ?? false,
            SettledDate = existing?.SettledDate ?? "",
            FinancialYear = string.IsNullOrWhiteSpace(existing?.FinancialYear) ? fy : existing.FinancialYear,
            DocumentStatus = existing?.DocumentStatus ?? "Issued",
            AmountReceived = existing?.AmountReceived ?? 0m,
            AccruedInterest = result?.InterestBeforeGst ?? existing?.AccruedInterest ?? 0m,
            TaxAmount = result?.GstOnInterest ?? existing?.TaxAmount ?? 0m,
            CalculationPeriod = result is not null ? $"{Format.PdfDate(result.DueDate)} to {Format.PdfDate(result.CalculatedUpTo)}" : (existing?.CalculationPeriod ?? ""),
            CancellationReason = existing?.CancellationReason ?? "",
            AuditTrail = trail
        };
        if (existingId is not null)
            Data.Register.Notes.RemoveAll(n => n.Id == existingId.Value);
        Data.Register.Notes.RemoveAll(n => n.Id == id);
        Data.Register.Notes.Add(note);
        Data.Register.Next = Math.Max(Data.Register.Next, id + 1);
        Save();
        return note;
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

    public (decimal PreviouslyChargedInterest, decimal UnpaidPreviousDebitNotes, List<string> MatchingNoteNumbers) GetPreviousChargesForInvoices(
        string buyer, IEnumerable<string> invoiceNumbers, int? excludeNoteId = null)
    {
        var invSet = invoiceNumbers.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(buyer) || invSet.Count == 0) return (0m, 0m, []);

        decimal charged = 0m;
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
                charged += note.AccruedInterest;
                unpaid += note.OutstandingInterestBalance;
                numbers.Add(note.Number);
            }
        }
        return (charged, unpaid, numbers);
    }

    public void ToggleSettled(int id, bool isSettled)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("Debit note not found.");
        note.IsSettled = isSettled;
        note.SettledDate = isSettled ? Format.Date(DateOnly.FromDateTime(DateTime.Now)) : "";
        Save();
    }

    public void Delete(int id)
    {
        var note = Data.Register.Notes.FirstOrDefault(n => n.Id == id)
            ?? throw new InvalidOperationException("PDN not found.");
        Data.Register.Notes.Remove(note);
        Data.Register.Deleted.Add(new DeletedNoteRecord { Id = note.Id, Data = note.Data, Total = note.Total });
        Save();
    }

    public NoteRecord Restore(string trashId)
    {
        var note = Data.Register.Deleted.FirstOrDefault(n => n.TrashId == trashId)
            ?? throw new InvalidOperationException("Deleted PDN not found.");
        var id = Data.Register.Notes.Any(n => n.Id == note.Id) ? NextAvailableNumber() : note.Id;
        var restored = new NoteRecord { Id = id, Data = note.Data, Total = note.Total };
        Data.Register.Deleted.Remove(note);
        Data.Register.Notes.Add(restored);
        Data.Register.Next = Math.Max(Data.Register.Next, id + 1);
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
