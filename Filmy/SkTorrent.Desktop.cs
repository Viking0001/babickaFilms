using Microsoft.Playwright;
using System.Security.Cryptography;
using System.Text.Json;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]

namespace Filmy;

public sealed partial class SkTorrent
{
    readonly string sessionPath;
    public SkTorrent() : this(Settings.Root) { }
    internal SkTorrent(string root) => sessionPath = Path.Combine(root, "sktorrent.session");
    public void Forget() => File.Delete(sessionPath);
    public bool Connected => File.Exists(sessionPath);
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
            : OperatingSystem.IsMacOS() ? new[] { "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                "/Applications/Chromium.app/Contents/MacOS/Chromium" }.FirstOrDefault(File.Exists)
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

    void Authorize(HttpRequestMessage request)
    {
        var data = File.ReadAllBytes(sessionPath);
        if (OperatingSystem.IsWindows()) data = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
        var session = JsonSerializer.Deserialize<SessionData>(data) ?? throw new InvalidDataException();
        request.Headers.Add("User-Agent", session.UserAgent);
        request.Headers.Add("Cookie", string.Join("; ", session.Cookies.Select(c => $"{c.Key}={c.Value}")));
    }
}
