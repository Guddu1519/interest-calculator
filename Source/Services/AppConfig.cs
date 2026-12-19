using System.Text.Json;

namespace InterestCalculatorNative;

public sealed class AppConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public string? DataFolder { get; set; }
    public bool SetupCompleted { get; set; }
    public string Theme { get; set; } = "System";

    public static string DefaultDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Interest Calculator Data");

    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InterestCalculator");

    public static string ConfigFilePath => Path.Combine(ConfigDirectory, "app-config.json");

    public static bool IsPackaged
    {
        get
        {
            try
            {
                return Windows.ApplicationModel.Package.Current is not null;
            }
            catch
            {
                return false;
            }
        }
    }

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigFilePath), JsonOptions);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Fall back to fresh default config if corrupted.
        }

        // Seamless EXE -> Microsoft Store (MSIX) migration:
        // Documents\Interest Calculator Data is shared outside the MSIX LocalAppData container.
        if (IsPackaged)
        {
            var sharedDataFile = Path.Combine(DefaultDataFolder, "interest-calculator-data.json");
            if (File.Exists(sharedDataFile))
            {
                var migrated = new AppConfig
                {
                    DataFolder = DefaultDataFolder,
                    SetupCompleted = true
                };
                try { migrated.Save(); } catch { }
                return migrated;
            }
        }

        return new AppConfig();
    }

    public void Save()
    {
        Directory.CreateDirectory(ConfigDirectory);
        var temp = Path.Combine(ConfigDirectory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temp, ConfigFilePath, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public string ResolveDataFolder()
    {
        var envOverride = Environment.GetEnvironmentVariable("INTEREST_CALCULATOR_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envOverride))
            return envOverride;

        return string.IsNullOrWhiteSpace(DataFolder) ? DefaultDataFolder : DataFolder;
    }
}
