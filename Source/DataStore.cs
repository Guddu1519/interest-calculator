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

    public NoteRecord SaveNote(int? existingId, NoteSnapshot snapshot, decimal total, int? desiredId = null)
    {
        var id = desiredId ?? existingId ?? NextAvailableNumber();
        if (id <= 0)
            throw new InvalidOperationException("Debit note number must be 1 or greater.");
        if (existingId is not null && !Data.Register.Notes.Any(n => n.Id == existingId.Value))
            throw new InvalidOperationException("This PDN has been deleted. Start a new PDN.");
        var prefix = Data.Company.NormalizedPrefix;
        var targetNumber = snapshot.Fields.TryGetValue("noteNo", out var customNo) && !string.IsNullOrWhiteSpace(customNo)
            ? customNo.Trim()
            : $"{prefix}{id}";
        if (Data.Register.Notes.Any(n => n.Id != existingId && (n.Id == id || string.Equals(n.Number, targetNumber, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException($"{targetNumber} already exists.");

        var existingSettled = existingId is not null ? Data.Register.Notes.FirstOrDefault(n => n.Id == existingId.Value) : null;
        var note = new NoteRecord
        {
            Id = id,
            Data = snapshot,
            Total = total,
            IsSettled = existingSettled?.IsSettled ?? false,
            SettledDate = existingSettled?.SettledDate ?? ""
        };
        if (existingId is not null)
            Data.Register.Notes.RemoveAll(n => n.Id == existingId.Value);
        Data.Register.Notes.RemoveAll(n => n.Id == id);
        Data.Register.Notes.Add(note);
        Data.Register.Next = Math.Max(Data.Register.Next, id + 1);
        Save();
        return note;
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
