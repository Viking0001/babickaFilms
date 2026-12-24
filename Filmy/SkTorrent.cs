using AngleSharp.Html.Parser;
using Microsoft.Playwright;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]

namespace Filmy;

public sealed class SkTorrent : ICatalog, IDisposable
{
    static readonly Uri Site = new("https://sktorrent.eu/torrent/");
    readonly string sessionPath;
    public SkTorrent() : this(Settings.Root) { }
    internal SkTorrent(string root) => sessionPath = Path.Combine(root, "sktorrent.session");
    public void Forget() => File.Delete(sessionPath);
    const string Categories = "1;5;14;15;20;31;3;19;28;29;43;";
    public bool Connected => File.Exists(sessionPath);
    readonly HttpClient http = new(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(35) };

    record SessionData(string UserAgent, Dictionary<string, string> Cookies);

    public async Task Login(Action<string> status, CancellationToken token)
    {
        using var playwright = await Playwright.CreateAsync();
        var chromium = playwright.Chromium;
        string? executable = OperatingSystem.IsWindows()
            ? new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.LocalApplicationData }
                .Select(p => Path.Combine(Environment.GetFolderPath(p), "Microsoft", "Edge", "Application", "msedge.exe"))
                .FirstOrDefault(File.Exists)
            : new[] { "/usr/bin/chromium", "/usr/bin/google-chrome", "/usr/bin/chromium-browser" }.FirstOrDefault(File.Exists);
        if (executable == null && !File.Exists(chromium.ExecutablePath))
        {
            status("Připravuji prohlížeč pro první přihlášení. Stahování může chvíli trvat…");
            if (await Task.Run(() => Microsoft.Playwright.Program.Main(["install", "chromium", "--no-shell"])) != 0)
                throw new IOException();
        }
        token.ThrowIfCancellationRequested();
        status("Přihlaste se na sktorrent.eu. Po přihlášení se okno samo zavře.");
        await using var browser = await chromium.LaunchAsync(new() {
            Headless = false, ExecutablePath = executable, ChromiumSandbox = true
        });
        var page = await browser.NewPageAsync(new() { AcceptDownloads = false, ViewportSize = ViewportSize.NoViewport });
        await SignIn(page, token);
    }

    internal async Task SignIn(IPage page, CancellationToken token)
    {
        try
        {
            await page.GotoAsync(new Uri(Site, "login.php").AbsoluteUri,
                new() { WaitUntil = WaitUntilState.DOMContentLoaded }).WaitAsync(token);
            await page.Locator("a[href^='usercp.php']").First.WaitForAsync(new() {
                State = WaitForSelectorState.Attached, Timeout = 0
            }).WaitAsync(token);
            if (!Site.IsBaseOf(new Uri(page.Url))) throw new InvalidDataException();
            var cookies = await page.Context.CookiesAsync(new Uri(Site, "torrents.php").AbsoluteUri);
            var session = new SessionData(await page.EvaluateAsync<string>("navigator.userAgent"),
                cookies.ToDictionary(c => c.Name, c => c.Value));
            if (session.Cookies.Count == 0) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            var data = JsonSerializer.SerializeToUtf8Bytes(session);
            if (OperatingSystem.IsWindows()) data = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
            Settings.Prepare(Path.GetDirectoryName(sessionPath)!);
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = File.Open(sessionPath + ".tmp", options)) file.Write(data);
            File.Move(sessionPath + ".tmp", sessionPath, true);
        }
        catch (PlaywrightException) when (page.IsClosed || page.Context.Browser?.IsConnected == false)
        {
            throw new OperationCanceledException();
        }
    }

    internal static bool IsDownload(Uri url) => url.GetLeftPart(UriPartial.Path) == new Uri(Site, "download.php").AbsoluteUri
        && url.Query.StartsWith("?id=", StringComparison.Ordinal);

    internal async Task<HttpResponseMessage> Get(Uri url, CancellationToken token)
    {
        if (!IsDownload(url) && url.GetLeftPart(UriPartial.Path) != new Uri(Site, "torrents.php").AbsoluteUri)
            throw new ArgumentException(nameof(url));
        var data = File.ReadAllBytes(sessionPath);
        if (OperatingSystem.IsWindows()) data = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
        var session = JsonSerializer.Deserialize<SessionData>(data) ?? throw new InvalidDataException();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("User-Agent", session.UserAgent);
        request.Headers.Add("Cookie", string.Join("; ", session.Cookies.Select(c => $"{c.Key}={c.Value}")));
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

    internal const string LoginRequired = "SKTorrent vyžaduje nové přihlášení. V nastavení (Ctrl + ,) zapomeňte přihlášení a přihlaste se znovu.";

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
