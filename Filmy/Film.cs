namespace Filmy;

public record Film(string Name, string Details, string Source);
public interface ICatalog
{
    Task<List<Film>> Search(string query, CancellationToken token);
}

public class Demo : ICatalog
{
    public Task<List<Film>> Search(string query, CancellationToken token) =>
        Task.FromResult(new List<Film> {
            new("Prázdniny u řeky", "2024   •   HD   •   Český dabing", "demo:1"),
            new("Zahrada plná snů", "2019   •   HD   •   České titulky", "demo:2"),
            new("Výlet do hor", "2022   •   4K   •   Česky", "demo:3")
        }.Where(x => x.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList());
}

public class Movie(Film film)
{
    public Film Film { get; } = film;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Folder { get; set; } = "";
    public string? Video { get; set; }
    public MonoTorrent.Client.TorrentManager? Manager;
    public MonoTorrent.ITorrentManagerFile? Track;
    public CancellationTokenSource Cancel = new();
    public Task? Work;
    public bool Failed, AutoPlay;
    public double Percent;
    public string Message = "";
    public bool Ready => Percent >= 100;
    public bool Mock => Film.Source.StartsWith("demo:");
}
