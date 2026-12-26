using AngleSharp.Html.Parser;
using System.Net;

namespace Filmy;

public sealed partial class SkTorrent : ICatalog, IDisposable
{
    static readonly Uri Site = new("https://sktorrent.eu/torrent/");
    const string Categories = "1;5;14;15;20;31;3;19;28;29;43;";
    readonly HttpClient http = new(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(35) };

    internal static bool IsDownload(Uri url) => url.GetLeftPart(UriPartial.Path) == new Uri(Site, "download.php").AbsoluteUri
        && url.Query.StartsWith("?id=", StringComparison.Ordinal);

    internal async Task<HttpResponseMessage> Get(Uri url, CancellationToken token)
    {
        if (!IsDownload(url) && url.GetLeftPart(UriPartial.Path) != new Uri(Site, "torrents.php").AbsoluteUri)
            throw new ArgumentException(nameof(url));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        Authorize(request);
        request.Headers.Referrer = Site;
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
    }

    public async Task<List<Film>> Search(string query, CancellationToken token)
    {
        var url = new Uri(Site, $"torrents.php?search={Uri.EscapeDataString(query)}&category={Uri.EscapeDataString(Categories)}&active=0");
        using var response = await Get(url, token);
        if ((int)response.StatusCode is 401 or 403 or >= 300 and < 400) throw new MissingIndexerException();
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(4_000_000, token);
        var html = await response.Content.ReadAsStringAsync(token);
        return await Task.Run(() => Parse(html), token);
    }

    internal const string LoginRequired = "SKTorrent vyžaduje nové přihlášení. V nastavení zapomeňte přihlášení a přihlaste se znovu.";

    internal static string PageError(string html)
    {
        using var doc = new HtmlParser().ParseDocument(html);
        if (doc.QuerySelector("input[name=pwd], input[type=password]") != null)
            return LoginRequired;
        // The account header also contains “Ratio”. Only match an explicit denial.
        var text = System.Text.RegularExpressions.Regex.Replace(doc.Body?.TextContent ?? "", @"\s+", " ");
        if (System.Text.RegularExpressions.Regex.IsMatch(text,
            @"(?:nem[aá]te\s+posta[cč]uj[uú]ce|nedostato[cč]n[eé]|n[ií]zke)\s+ratio\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return "SKTorrent vyžaduje vyšší ratio. Nechte stažené soubory dál sdílet a potom zkuste stahování znovu.";
        return "SKTorrent místo torrentu vrátil webovou stránku. Zkontrolujte hlášení u tohoto torrentu na sktorrent.eu.";
    }

    internal static List<Film> Parse(string html)
    {
        using var doc = new HtmlParser().ParseDocument(html);
        if (doc.QuerySelector("a[href^='usercp.php']") == null) throw new MissingIndexerException();
        var films = new List<Film>();
        var categories = Categories.Split(';');
        foreach (var link in doc.QuerySelectorAll("a[href^='download.php?id=']"))
        {
            var row = link.Closest("tr");
            var title = row?.QuerySelector("a[href^='details.php?id=']")?.GetAttribute("title");
            var category = row?.QuerySelector("a[href^='torrents.php?category=']")?.GetAttribute("href")?.Split('=', '&')[1];
            if (category != null && !categories.Contains(category)) continue;
            if (string.IsNullOrWhiteSpace(title) || !Uri.TryCreate(Site, link.GetAttribute("href"), out var url)
                || !IsDownload(url)) continue;
            var seeders = row?.Children.ElementAtOrDefault(4)?.TextContent;
            var size = Transfer.ParseSize(row?.Children.ElementAtOrDefault(2)?.TextContent);
            films.Add(Torznab.Describe(title, url.AbsoluteUri, seeders) with { SizeBytes = size });
        }
        return films.DistinctBy(f => f.Source).Take(50).ToList();
    }

    public void Dispose() => http.Dispose();
}
