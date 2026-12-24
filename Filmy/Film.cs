namespace Filmy;

public record Film(string Name, string Details, string Source, int? Seeders = null, long? SizeBytes = null)
{
    public bool Unavailable => Seeders == 0;
    internal string? TorrentKey
    {
        get
        {
            if (!Uri.TryCreate(Source, UriKind.Absolute, out var url) || !SkTorrent.IsDownload(url)) return null;
            var id = url.Query[4..].Split('&', 2)[0];
            return id.Length == 0 ? null : Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)));
        }
    }
}
public interface ICatalog
{
    Task<List<Film>> Search(string query, CancellationToken token);
}

public class Demo : ICatalog
{
    public Task<List<Film>> Search(string query, CancellationToken token) =>
        Task.FromResult(new List<Film> {
            new("Prázdniny u řeky", "2024   •   HD   •   Český dabing", "demo:1", 3, 3221225472L),
            new("Zahrada plná snů", "2019   •   HD   •   České titulky", "demo:2", 11, 1610612736L),
            new("Výlet do hor", "2022   •   4K   •   Česky", "demo:3", 8, 8589934592L)
        }.Where(x => x.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList());
}

public class Movie(Film film)
{
    public Film Film { get; } = film;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    internal string? TorrentKey { get; init; } = film.TorrentKey;

    internal bool Matches(Film candidate, string? key)
    {
        if (TorrentKey != null && key != null) return TorrentKey == key;
        if (Film.Source != "") return Film.Source == candidate.Source;
        if (candidate.Source.StartsWith("demo:") || Film.Name != candidate.Name || Film.Details != candidate.Details)
            return false;
        // Older entries have no torrent ID. Allow for rounded sizes from the catalog.
        return SizeBytes is not long actual || candidate.SizeBytes is not long listed ||
            Math.Abs(actual - listed) <= Math.Max(1, listed / 20);
    }

    public string Folder { get; set; } = "";
    public string? Video { get; set; }
    public MonoTorrent.Client.TorrentManager? Manager;
    public MonoTorrent.ITorrentManagerFile? Track;
    public CancellationTokenSource Cancel = new();
    public Task? Work;
    public bool Failed, AutoPlay;
    public double Percent;
    public long? SizeBytes = film.SizeBytes;
    public int ConnectedSeeds;
    public string Message = "";
    public bool Ready => Percent >= 100;
    public bool Mock => Film.Source.StartsWith("demo:");
}
