using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Xml.Linq;

namespace Filmy;

public class Jackett
{
    public const string Address = "http://127.0.0.1:9117/";
    Process? owned;
    readonly SemaphoreSlim gate = new(1);
    public static bool Local(string address) => new Uri(address) is { IsLoopback: true, Port: 9117 };
    public static bool Automatic(Uri endpoint) =>
        endpoint.AbsoluteUri == new Settings().Endpoint;

    static string? LocalKey()
    {
        var data = Environment.GetFolderPath(OperatingSystem.IsWindows() ?
            Environment.SpecialFolder.CommonApplicationData : Environment.SpecialFolder.ApplicationData);
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "Jackett", "ServerConfig.json")));
        return doc.RootElement.EnumerateObject().First(p => p.Name.Equals("apikey", StringComparison.OrdinalIgnoreCase)).Value.GetString();
    }

    public static async Task<Torznab> LocalCatalog(HttpClient http, CancellationToken token)
    {
        var key = LocalKey();
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidDataException();
        var url = Address + "api/v2.0/indexers/all/results/torznab/api?t=indexers&configured=true&apikey="
            + Uri.EscapeDataString(key);
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(4_000_000, token);
        using var data = await response.Content.ReadAsStreamAsync(token);
        var root = XElement.Load(data);
        if (root.Name != "indexers") throw new InvalidDataException();
        var ids = root.Elements("indexer").Select(e => (string?)e.Attribute("id")).ToHashSet();
        var id = ids.Contains("sktorrent") ? "sktorrent" :
            ids.Contains("sktorrent-org") ? "sktorrent-org" : throw new MissingIndexerException();
        return new Torznab(new Uri($"{Address}api/v2.0/indexers/{id}/results/torznab/api"), key, http);
    }

    static async Task<bool> Alive()
    {
        using var socket = new TcpClient();
        try { await socket.ConnectAsync("127.0.0.1", 9117); return true; }
        catch (SocketException) { return false; }
    }

    public async Task Start()
    {
        await gate.WaitAsync();
        try
        {
            if (await Alive()) return;
            var folder = Path.Combine(AppContext.BaseDirectory, "Jackett");
            var exe = Path.Combine(folder, OperatingSystem.IsWindows() ? "JackettConsole.exe" : "jackett");
            if (owned == null || owned.HasExited)
                owned = Process.Start(new ProcessStartInfo(exe, "--ListenPrivate --NoUpdates --NoRestart") {
                    WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true
                }) ?? throw new IOException();
            for (int i = 0; i < 80 && !owned.HasExited; i++)
            {
                if (await Alive()) return;
                await Task.Delay(250);
            }
            throw new IOException();
        }
        finally { gate.Release(); }
    }

    public async Task Stop()
    {
        await gate.WaitAsync();
        try
        {
            if (owned == null || owned.HasExited) return;
            try
            {
                var localKey = LocalKey();
                if (localKey != null && !owned.HasExited)
                {
                    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(3) };
                    using var response = await http.PostAsync(Address + "api/v2.0/server/shutdown?apikey=" + Uri.EscapeDataString(localKey), null);
                    await owned.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
            catch { }
            if (!owned.HasExited) owned.Kill(true);
            owned.Dispose();
            owned = null;
        }
        finally { gate.Release(); }
    }
}

public sealed class MissingIndexerException : Exception { }
