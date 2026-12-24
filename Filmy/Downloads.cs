using Microsoft.Data.Sqlite;
using MonoTorrent;
using MonoTorrent.Client;

namespace Filmy;

public sealed class Downloads(string root, HttpClient http)
{
    readonly SqliteConnection db = new(new SqliteConnectionStringBuilder {
        DataSource = Path.Combine(root, "library.db"), Pooling = false }.ToString());
    readonly Lazy<ClientEngine> client = new(() => new ClientEngine(new EngineSettingsBuilder {
        CacheDirectory = Path.Combine(root, "cache"), AutoSaveLoadFastResume = true
    }.ToSettings()));
    public List<Movie> Items { get; } = [];
    string Metadata(Movie m) => Path.Combine(root, m.Id + ".torrent");

    public void Open()
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS films(id TEXT PRIMARY KEY, title TEXT, details TEXT, folder TEXT, video TEXT);
            SELECT id,title,details,folder,video FROM films ORDER BY rowid DESC
            """;
        using var rows = cmd.ExecuteReader();
        while (rows.Read())
        {
            var id = Guid.ParseExact(rows.GetString(0), "N").ToString("N");
            var m = new Movie(new(rows.GetString(1), rows.GetString(2), "")) { Id = id, Folder = rows.GetString(3) };
            if (!rows.IsDBNull(4) && File.Exists(rows.GetString(4)))
            {
                m.Video = rows.GetString(4);
                m.Percent = 100;
            }
            Items.Add(m);
        }
    }

    void Record(Movie m, bool delete = false)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = delete ? "DELETE FROM films WHERE id=$id" :
            "INSERT OR REPLACE INTO films VALUES($id,$name,$details,$folder,$video)";
        cmd.Parameters.AddWithValue("$id", m.Id);
        cmd.Parameters.AddWithValue("$name", m.Film.Name);
        cmd.Parameters.AddWithValue("$details", m.Film.Details);
        cmd.Parameters.AddWithValue("$folder", m.Folder);
        cmd.Parameters.AddWithValue("$video", (object?)m.Video ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public async Task Run(Movie m, Settings settings)
    {
        var token = m.Cancel.Token;
        try
        {
            if (m.Folder == "")
            {
                m.Folder = Path.Combine(settings.Destination, m.Id);
                Settings.Prepare(m.Folder);
                var url = new Uri(m.Film.Source);
                if (url.Scheme == "magnet")
                    await File.WriteAllTextAsync(Metadata(m), url.AbsoluteUri, token);
                else
                {
                    using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                    if (response.Headers.Location is { IsAbsoluteUri: true, Scheme: "magnet" } magnet)
                    {
                        await File.WriteAllTextAsync(Metadata(m), magnet.AbsoluteUri, token);
                    }
                    else
                    {
                    response.EnsureSuccessStatusCode();
                    await response.Content.LoadIntoBufferAsync(16_000_000, token);
                    var bytes = await response.Content.ReadAsByteArrayAsync(token);
                    Torrent.Load(bytes);
                    await File.WriteAllBytesAsync(Metadata(m), bytes, token);
                    }
                }
                token.ThrowIfCancellationRequested();
                Record(m);
            }
            var engine = client.Value;
            var options = new EngineSettingsBuilder(engine.Settings) { MaximumDownloadRate = checked(settings.LimitKB * 1024) };
            await engine.UpdateSettingsAsync(options.ToSettings());
            var bytesOnDisk = await File.ReadAllBytesAsync(Metadata(m), token);
            var manager = m.Manager = bytesOnDisk.AsSpan().StartsWith("magnet:"u8)
                ? await engine.AddStreamingAsync(MagnetLink.Parse(System.Text.Encoding.UTF8.GetString(bytesOnDisk)), m.Folder)
                : await engine.AddStreamingAsync(Torrent.Load(bytesOnDisk), m.Folder);
            token.ThrowIfCancellationRequested();
            await manager.StartAsync();
            await manager.WaitForMetadataAsync(token);
            m.Track = manager.Files.Where(f => IsVideo(f.FullPath)).MaxBy(f => f.Length)
                ?? throw new InvalidDataException();
            while (!manager.Complete)
            {
                token.ThrowIfCancellationRequested();
                if (manager.State == TorrentState.Error) throw new IOException();
                m.Percent = Math.Min(99.9, manager.Progress);
                var speed = manager.Monitor.DownloadRate;
                var minutes = speed <= 0 ? 0 : (int)Math.Ceiling(manager.Files.Sum(f => f.Length) * (1-m.Percent/100) / speed / 60);
                m.Message = $"Stahuje se… {Math.Floor(m.Percent)} %" +
                    (minutes <= 0 ? "" : minutes == 1 ? " • zbývá asi minuta" : $" • zbývá asi {minutes} min");
                await Task.Delay(1000, token);
            }
            m.Video = m.Track.FullPath;
            Record(m);
            m.Percent = 100;
            m.Message = "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch
        {
            m.Failed = true;
            m.AutoPlay = false;
            m.Message = "Film se nepodařilo stáhnout. Zkuste to znovu nebo zavolejte vnukovi.";
            if (m.Manager != null) try { await m.Manager.StopAsync(TimeSpan.FromSeconds(3)); } catch { }
        }
    }

    public static bool IsVideo(string file) =>
        Path.GetExtension(file).ToLowerInvariant() is ".mkv" or ".avi" or ".mp4" or ".webm" or ".mov" or ".m4v";

    public async Task Detach(Movie m)
    {
        if (m.Manager == null) return;
        await m.Manager.StopAsync(TimeSpan.FromSeconds(4));
        await client.Value.RemoveAsync(m.Manager);
        m.Manager = null;
        m.Track = null;
    }

    public async Task Remove(Movie m)
    {
        m.Cancel.Cancel();
        if (m.Work != null) await m.Work;
        if (!m.Mock)
        {
            await Detach(m);
            if (Directory.Exists(m.Folder) && Path.GetFileName(m.Folder) == m.Id &&
                !File.GetAttributes(m.Folder).HasFlag(FileAttributes.ReparsePoint))
                Directory.Delete(m.Folder, true);
            File.Delete(Metadata(m));
            Record(m, true);
        }
        Items.Remove(m);
    }

    public async Task Close()
    {
        foreach (var m in Items) m.Cancel.Cancel();
        await Task.WhenAll(Items.Select(m => m.Work ?? Task.CompletedTask));
        if (client.IsValueCreated)
        {
            try { await client.Value.StopAllAsync(TimeSpan.FromSeconds(5)); }
            finally { client.Value.Dispose(); }
        }
        db.Dispose();
    }
}
