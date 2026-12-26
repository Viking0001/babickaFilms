using Microsoft.Data.Sqlite;
using MonoTorrent;
using MonoTorrent.Client;

namespace Filmy;

public sealed class Downloads(string root, HttpClient http, SkTorrent? sk = null)
{
    readonly SqliteConnection db = new(new SqliteConnectionStringBuilder {
        DataSource = Path.Combine(root, "library.db"), Pooling = false }.ToString());
    readonly Lazy<ClientEngine> client = new(() => new ClientEngine(new EngineSettingsBuilder {
        CacheDirectory = Path.Combine(root, "cache"), AutoSaveLoadFastResume = true
    }.ToSettings()));
    public List<Movie> Items { get; } = [];
    string Metadata(Movie m) => Path.Combine(root, m.Id + ".torrent");

    public void Open(string? mobileRoot = null)
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS films(id TEXT PRIMARY KEY, title TEXT, details TEXT, folder TEXT, video TEXT, size_bytes INTEGER, torrent_key TEXT)";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('films') WHERE name='size_bytes'";
        if ((long)cmd.ExecuteScalar()! == 0)
        {
            cmd.CommandText = "ALTER TABLE films ADD COLUMN size_bytes INTEGER";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('films') WHERE name='torrent_key'";
        if ((long)cmd.ExecuteScalar()! == 0)
        {
            cmd.CommandText = "ALTER TABLE films ADD COLUMN torrent_key TEXT";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = "SELECT id,title,details,folder,video,size_bytes,torrent_key FROM films ORDER BY rowid DESC";
        using var rows = cmd.ExecuteReader();
        while (rows.Read())
        {
            var id = Guid.ParseExact(rows.GetString(0), "N").ToString("N");
            var m = new Movie(new(rows.GetString(1), rows.GetString(2), "")) { Id = id, Folder = rows.GetString(3),
                TorrentKey = rows.IsDBNull(6) ? null : rows.GetString(6) };
            if (!rows.IsDBNull(5)) m.SizeBytes = rows.GetInt64(5);
            // iOS may move the application's container when installing an update.
            var video = rows.IsDBNull(4) ? null : rows.GetString(4);
            if (mobileRoot != null)
            {
                var oldFolder = m.Folder;
                m.Folder = Path.Combine(mobileRoot, id);
                if (video != null)
                {
                    var path = Path.GetFullPath(Path.GetRelativePath(oldFolder, video), m.Folder);
                    video = path.StartsWith(m.Folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : null;
                }
            }
            if (video != null && File.Exists(video))
            {
                m.Video = video;
                m.Percent = 100;
                if (m.SizeBytes == null)
                {
                    try { m.SizeBytes = new FileInfo(m.Video).Length; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            Items.Add(m);
        }
    }

    void Record(Movie m, bool delete = false)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = delete ? "DELETE FROM films WHERE id=$id" :
            "INSERT OR REPLACE INTO films(id,title,details,folder,video,size_bytes,torrent_key) VALUES($id,$name,$details,$folder,$video,$size,$key)";
        cmd.Parameters.AddWithValue("$id", m.Id);
        cmd.Parameters.AddWithValue("$name", m.Film.Name);
        cmd.Parameters.AddWithValue("$details", m.Film.Details);
        cmd.Parameters.AddWithValue("$folder", m.Folder);
        cmd.Parameters.AddWithValue("$key", (object?)m.TorrentKey ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$size", (object?)m.SizeBytes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$video", (object?)m.Video ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    // Only messages created here are safe to display. Network exceptions may contain private URLs.
    sealed class DownloadProblem(string message) : Exception(message);

    async Task FetchMetadata(Uri url, string path, CancellationToken token)
    {
        var direct = SkTorrent.IsDownload(url);
        using var response = direct && sk != null
            ? await sk.Get(url, token)
            : await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.Headers.Location is { IsAbsoluteUri: true, Scheme: "magnet" } magnet)
        {
            await File.WriteAllTextAsync(path, magnet.AbsoluteUri, token);
            return;
        }
        if (direct && ((int)response.StatusCode == 401 ||
            response.Headers.Location?.OriginalString.Contains("login.php", StringComparison.OrdinalIgnoreCase) == true))
            throw new DownloadProblem(SkTorrent.LoginRequired);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(16_000_000, token);
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        if (!bytes.AsSpan().StartsWith("d"u8))
        {
            if (bytes.Length == 0) throw new DownloadProblem("Server vrátil prázdný soubor torrentu.");
            var prefix = System.Text.Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            if (prefix.StartsWith('<') || response.Content.Headers.ContentType?.MediaType == "text/html")
                throw new DownloadProblem(direct ? SkTorrent.PageError(System.Text.Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256_000)))
                    : "Server místo torrentu vrátil webovou stránku. Zkontrolujte přihlášení ke zdroji.");
            throw new DownloadProblem("Stažený soubor není platný torrent.");
        }
        try { Torrent.Load(bytes); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new DownloadProblem($"Torrent je poškozený nebo nepodporovaný ({ex.GetType().Name}).");
        }
        await File.WriteAllBytesAsync(path, bytes, token);
    }

    bool seedAfterDownload = true;

    public void Resume(Settings settings)
    {
        seedAfterDownload = settings.SeedAfterDownload && !settings.Mock;
        foreach (var m in Items.Where(m => !m.Mock && !m.Cancel.IsCancellationRequested))
        {
            if (m.Ready)
                m.Work = UpdateSharing(m, m.Work);
            else if (!settings.Mock && m.Work == null)
                m.Work = Run(m, settings);
        }
    }

    async Task<TorrentManager> Attach(Movie m, CancellationToken token)
    {
        var data = await File.ReadAllBytesAsync(Metadata(m), token);
        return m.Manager = data.AsSpan().StartsWith("magnet:"u8)
            ? await client.Value.AddStreamingAsync(MagnetLink.Parse(System.Text.Encoding.UTF8.GetString(data)), m.Folder)
            : await client.Value.AddStreamingAsync(Torrent.Load(data), m.Folder);
    }

    async Task UpdateSharing(Movie m, Task? previous)
    {
        var token = m.Cancel.Token;
        try
        {
            // Serialize changes with completion and earlier settings changes for this film.
            if (previous != null) await previous;
            token.ThrowIfCancellationRequested();
            if (!seedAfterDownload)
            {
                if (m.Manager != null && m.Manager.State != TorrentState.Stopped)
                    await m.Manager.StopAsync(TimeSpan.FromSeconds(4));
                m.Message = "";
                return;
            }

            m.Message = "Kontroluji soubory pro sdílení…";
            var manager = m.Manager ?? await Attach(m, token);
            token.ThrowIfCancellationRequested();
            if (manager.State == TorrentState.Stopped)
            {
                // Starting an incomplete torrent would download missing files again.
                if (!manager.HasMetadata) throw new InvalidDataException();
                if (!manager.HashChecked || !manager.Complete)
                    await manager.HashCheckAsync(false).WaitAsync(token);
                if (!manager.Complete) throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                if (!seedAfterDownload) return;
                await manager.StartAsync();
            }
            m.Message = "Sdílení zapnuto";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            m.Message = seedAfterDownload ? "Sdílení se nepodařilo spustit." : "Sdílení se nepodařilo zastavit.";
            Console.Error.WriteLine($"[Filmy] {m.Message} ({ex.GetType().Name})");
        }
    }

    public async Task Run(Movie m, Settings settings)
    {
        var token = m.Cancel.Token;
        seedAfterDownload = settings.SeedAfterDownload && !settings.Mock;
        var stage = "Vytvoření složky";
        try
        {
            if (m.Folder == "")
            {
                m.Folder = Path.Combine(settings.Destination, m.Id);
                Settings.Prepare(m.Folder);
                stage = "Stažení souboru torrentu";
                var url = new Uri(m.Film.Source);
                if (url.Scheme == "magnet")
                    await File.WriteAllTextAsync(Metadata(m), url.AbsoluteUri, token);
                else
                    await FetchMetadata(url, Metadata(m), token);
                token.ThrowIfCancellationRequested();
                Record(m);
            }
            stage = "Spuštění torrentu";
            var engine = client.Value;
            var options = new EngineSettingsBuilder(engine.Settings) { MaximumDownloadRate = checked(settings.LimitKB * 1024) };
            await engine.UpdateSettingsAsync(options.ToSettings());
            var manager = await Attach(m, token);
            token.ThrowIfCancellationRequested();
            await manager.StartAsync();
            stage = "Načtení seznamu souborů";
            await manager.WaitForMetadataAsync(token);
            m.Track = manager.Files.Where(f => IsVideo(f.FullPath)).MaxBy(f => f.Length)
                ?? throw new DownloadProblem("Torrent neobsahuje podporované video (MKV, AVI, MP4, WebM, MOV nebo M4V).");
            var total = manager.Files.Sum(f => f.Length);
            m.SizeBytes = total;
            stage = "Stahování filmu";
            while (!manager.Complete)
            {
                token.ThrowIfCancellationRequested();
                if (manager.State == TorrentState.Error) throw new DownloadProblem($"Chyba torrentu ({manager.Error?.Reason}).");
                m.Percent = Math.Min(99.9, manager.Progress);
                m.ConnectedSeeds = manager.Peers.Seeds;
                m.Message = Transfer.Status(m.Percent, total, manager.Monitor.DownloadRate, m.ConnectedSeeds);
                await Task.Delay(1000, token);
            }
            m.Video = m.Track.FullPath;
            Record(m);
            m.Percent = 100;
            await UpdateSharing(m, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            m.Failed = true;
            m.AutoPlay = false;
            m.Message = ex switch
            {
                DownloadProblem problem => problem.Message,
                HttpRequestException { StatusCode: { } code } => $"{stage} selhalo. Server vrátil HTTP {(int)code} ({code}).",
                HttpRequestException network => $"{stage} selhalo. Chyba spojení ({network.HttpRequestError}).",
                OperationCanceledException => $"{stage} trvalo příliš dlouho. Zkuste to znovu.",
                UnauthorizedAccessException => "Aplikace nemá oprávnění k souboru. Zkontrolujte složku pro stahování.",
                FileNotFoundException => $"{stage} selhalo. Chybí soubor. Vyhledejte film znovu.",
                IOException => $"{stage} selhalo. Zkontrolujte složku a volné místo na disku (0x{ex.HResult:X8}).",
                _ => $"{stage} selhalo ({ex.GetType().Name})."
            };
            Console.Error.WriteLine($"[Filmy] {stage} / {ex.GetType().Name}: {m.Message}");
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
