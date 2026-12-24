using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Filmy;

public record Settings
{
    public bool SeedAfterDownload { get; init; } = true;
    public bool Mock { get; init; }
    public string Endpoint { get; init; } = "http://127.0.0.1:9117/api/v2.0/indexers/sktorrent/results/torznab/api";
    public string Folder { get; init; } = "";
    public string Player { get; init; } = "VLC";
    public int LimitKB { get; init; }
    public string Key { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Destination => string.IsNullOrWhiteSpace(Folder)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos", "Filmy") : Folder;

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BabickaFilms");
    static string Config => Path.Combine(Root, "config.json");

    public static void Prepare(string path)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public static Settings Load()
    {
        Prepare(Root);
        if (!File.Exists(Config)) new Settings().Save();
        var cfg = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Config)) ?? throw new InvalidDataException();
        // Starší instalátor vytvořil při prvním spuštění nevyplněný ukázkový profil.
        // Nastavení uložená správcem mají vždy vyplněnou složku.
        if (cfg == new Settings { Mock = true }) return cfg with { Mock = false };
        if (OperatingSystem.IsWindows() && cfg.Key != "")
            return cfg with { Key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(cfg.Key), null, DataProtectionScope.CurrentUser)) };
        return cfg;
    }

    public void Save()
    {
        var cfg = this;
        if (OperatingSystem.IsWindows() && Key != "")
            cfg = this with { Key = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Key), null, DataProtectionScope.CurrentUser)) };
        File.WriteAllText(Config + ".tmp", JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Config + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(Config + ".tmp", Config, true);
    }
}
