using Avalonia;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Filmy;

foreach (var (minutes, expected) in new[] { (1, "1 min"), (59, "59 min"), (60, "1 h"),
    (1000, "16 h 40 min"), (1440, "1 den"), (3000, "2 dny 2 h"), (7200, "5 dní") })
    if (Transfer.Remaining(minutes * 60) != expected) throw new Exception("Odhad času " + minutes);
if (!Transfer.Status(50, 120000, 1, 2).Contains("16 h 40 min") ||
    !Transfer.Status(0, 100000, 0, 0).Contains("Hledám zdroje") ||
    Transfer.Status(10, 100000, 0, 1).Contains("zbývá") ||
    !Transfer.Status(10, 100000, 100, 0).Contains("Stahuje se"))
    throw new Exception("Stav přenosu a připojených seederů");
Console.WriteLine("OK: připojené zdroje a odhad v minutách, hodinách a dnech");
var livePosters = args.Contains("--posters");
var builder = AppBuilder.Configure<App>();
if (livePosters) builder.UseSkia();
builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !livePosters }).SetupWithoutStarting();
var catalogJson = """
{"metas":[
    {"name":"Million Dollar Baby","releaseInfo":"1941","poster":"https://images.metahub.space/poster/small/tt0033910/img"},
    {"name":"Million Dollar Baby","releaseInfo":"2004","poster":"https://images.metahub.space/poster/small/tt0405159/img"},
    {"name":"Million Dollar Baby","releaseInfo":"2024","poster":"https://example.invalid/poster"}
]}
"""u8.ToArray();
if (PosterCatalog.SelectPoster("Million Dollar Baby", "2004", catalogJson) != "https://images.metahub.space/poster/small/tt0405159/img"
    || PosterCatalog.SelectPoster("Million Dollar Baby", "2024", catalogJson) != null
    || PosterCatalog.SelectPoster("Million Dollar Baby", "2001", catalogJson) != null)
    throw new Exception("Výběr plakátu podle roku a adresy");
Console.WriteLine("OK: plakáty a rozlišení stejnojmenných filmů");
using (var fallback = new Posters())
{
    var label = new TextBlock { Text = "Bez plakátu" };
    var window = new Window { Width = 480, Height = 240,
        Content = fallback.WithPoster(new Film("", "", ""), label) };
    window.Show();
    window.UpdateLayout();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var icon = window.GetVisualDescendants().OfType<PathIcon>().Single();
    if (!icon.IsEffectivelyVisible || icon.Data == null || label.Bounds.X != 106)
        throw new Exception("Chybí náhradní plakát nebo se změnilo rozložení karty");
    Console.WriteLine("OK: náhradní plakát při chybějícím obrázku");
    window.Close();
}
if (livePosters)
{
    using var posters = new Posters();
    foreach (var film in new[] { new Film("Million Dollar Baby", "2004 • HD", ""), new Film("Pelíšky", "1999", "") })
    {
        var task = posters.Get(film);
        if (task != posters.Get(film with { Details = film.Details + " • CZ" }) ||
            task.GetAwaiter().GetResult()?.PixelSize.Width != 180)
            throw new Exception("Načtení plakátu pro " + film.Name);
        var window = new Window { Width = 480, Height = 240,
            Content = posters.WithPoster(film, new TextBlock { Text = film.Name }) };
        window.Show();
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (window.GetVisualDescendants().OfType<Image>().Single().Source == null)
            throw new Exception("Plakát na kartě " + film.Name);
        window.Close();
        Console.WriteLine("OK: plakát " + film.Name);
    }
}
var home = new Home(true);
home.Show();
Button Find(string text) => home.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);
void Click(string text) => Find(text).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
home.Width = home.MinWidth;
var order = home.GetVisualDescendants().OfType<ComboBox>().Single();
foreach (var (index, expected) in new[] { (1, "11,3,8"), (2, "8,3,11"), (3, "3,8,11"), (4, "11,8,3"), (0, "3,11,8") })
{
    order.SelectedIndex = index;
    var labels = home.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => t.Text?.StartsWith("Dostupnost: ") == true).ToArray();
    if (string.Join(",", labels.Select(t => t.Text!.Split(' ').Last())) != expected)
        throw new Exception("Řazení " + index);
    foreach (var label in labels)
    {
        var bars = ((StackPanel)label.Parent!).GetVisualDescendants().OfType<Border>().ToArray();
        var (color, count) = label.Text switch {
            "Dostupnost: 3" => ("#C52D39", 1), "Dostupnost: 8" => ("#E4AC00", 3), _ => ("#16824C", 4)
        };
        if (bars.Length != 4 || bars.Count(b => b.Background is Avalonia.Media.ISolidColorBrush brush &&
            brush.Color == Avalonia.Media.Color.Parse(color)) != count)
            throw new Exception("Barva nebo počet sloupků");
    }
}
Console.WriteLine("OK: řazení podle velikosti, seederů a barvy dostupnosti");
foreach (var tab in new[] { "Moje filmy", "Hledat film" })
{
    Click(tab);
    home.UpdateLayout();
    var settings = home.GetVisualDescendants().OfType<Button>().Single(b =>
        b.Content is PathIcon && Avalonia.Automation.AutomationProperties.GetName(b) == "Nastavení");
    var header = ((DockPanel)home.Content!).Children[0];
    var left = Find("Hledat film");
    var right = Find("Moje filmy");
    foreach (var button in new[] { left, right })
    {
        home.MouseMove(button.TranslatePoint(new Point(20, 20), home)!.Value);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var presenter = button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
        if (!button.IsPointerOver || !Equals(presenter.Background, button.Background) ||
            !Equals(presenter.Foreground, button.Foreground))
            throw new Exception($"Barva záložky při najetí: {button.IsPointerOver} {presenter.Background} {presenter.Foreground}");
        var origin = button.TranslatePoint(default, header)!.Value;
        if (origin.Y + button.Bounds.Height != header.Bounds.Height + 1 || button.CornerRadius.BottomLeft != 0 ||
            button.BorderThickness.Bottom != 0 ||
            button.Background is not Avalonia.Media.ISolidColorBrush fill ||
            (fill.Color == ((Avalonia.Media.ISolidColorBrush)home.Background!).Color) != (button.Content as string == tab))
            throw new Exception("Zarovnání nebo barva záložky");
    }
    if (left.TranslatePoint(default, header)!.Value.X != 32 ||
        right.TranslatePoint(default, header)!.Value.X <= left.Bounds.Width)
        throw new Exception("Poloha záložek v liště");
    var pos = settings.TranslatePoint(default, home);
    if (!settings.IsEffectivelyVisible || pos == null || pos.Value.X + settings.Bounds.Width > home.Bounds.Width)
        throw new Exception("Tlačítko nastavení není vidět");
    settings.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    var dialog = home.OwnedWindows.Single(w => w.Title == "Nastavení správce");
    dialog.Close();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
}
Console.WriteLine("OK: otevření nastavení z obou záložek");
home.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "FilmQuery").Text = "řeky";
Click("Hledat");
if (home.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Stáhnout a pustit") != 1)
    throw new Exception("Filtr");
Click("Stáhnout a pustit");
Find("Smazat");
for (int i = 0; i < 3; i++)
{
    Click("Hledat film");
    Click("Hledat film");
    if (home.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "FilmQuery").Text != "řeky")
        throw new Exception("Po návratu se ztratil název filmu");
    CheckCard("Stahuje se", "#DCEFFF");
    Click("Moje filmy");
    Find("Smazat");
}
void CheckCard(string text, string hex)
{
    var status = home.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);
    var card = status.GetVisualAncestors().OfType<Border>().First();
    if (card.Background is not Avalonia.Media.ISolidColorBrush brush || brush.Color != Avalonia.Media.Color.Parse(hex))
        throw new Exception("Barva karty " + text);
}
Click("Hledat film");
for (int tick = 0; tick < 10; tick++) home.Tick();
CheckCard("Staženo", "#DCF7E7");
Find("Přehrát");
Click("Moje filmy");
if (home.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Staženo"))
    throw new Exception("Změněná karta v knihovně");
home.Close();
Console.WriteLine("OK: přechod z modré na zelenou při dokončení a nezměněná knihovna");
home = new Home(true, new LoginRequired());
home.Show();
Find("Přihlásit se na SKTorrent");
home.Close();
using var feed = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
<rss><channel><item><title>Výlet.2023.1080p.CZ.DAB</title><enclosure url="/download/1" length="3221225472"/></item>
<item><title>Jiný</title><link>http://localhost:9000/private</link></item></channel></rss>
"""));
var result = Torznab.Parse(feed, new Uri("http://localhost:9117/api")).Single();
if (result.SizeBytes != 3221225472L || result.Name != "Výlet" || !result.Details.Contains("Český dabing") || !result.Details.Contains("HD"))
    throw new Exception("Torznab");
Console.WriteLine("OK: Torznab");

var source = new Fixture(System.Text.Encoding.UTF8.GetBytes("""
<rss><channel>
<item><title>Starší.2022.HD</title><torznab:attr xmlns:torznab="http://torznab.com/schemas/2015/feed" name="seeders" value="0"/><link>/1</link><pubDate>Mon, 01 Jan 2024 10:00:00 GMT</pubDate></item>
<item><title>Novinka.2020.HD</title><size>1610612736</size><link>/2</link><pubDate>Tue, 02 Jan 2024 10:00:00 GMT</pubDate></item>
</channel></rss>
"""));
using var client = new HttpClient(source);
var catalog = new Torznab(new Uri("https://example.invalid/api/v2.0/indexers/sktorrent/results/torznab/api"), "", client);
home = new Home(true, catalog);
home.Show();
if (!source.Query.Contains("cat=2000") || source.Query.Contains("&q="))
    throw new Exception("Při spuštění chybí dotaz na nové filmy");
var titles = home.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
    .Where(t => t is "Novinka" or "Starší").ToArray();
if (!titles.SequenceEqual(new[] { "Novinka", "Starší" })) throw new Exception("Řazení filmů podle přidání");
var remoteSort = home.GetVisualDescendants().OfType<ComboBox>().Single();
foreach (var index in new[] { 3, 4 })
{
    remoteSort.SelectedIndex = index;
    var seedLabels = home.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
        .Where(t => t is "Dostupnost: 0" or "Dostupnost neznámá");
    if (!seedLabels.SequenceEqual(new[] { "Dostupnost: 0", "Dostupnost neznámá" }))
        throw new Exception("Neznámá dostupnost má být poslední");
}
remoteSort.SelectedIndex = 0;
Find("Zkusit stáhnout");
if (!home.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("1,5 GB") == true)) throw new Exception("Velikost na kartě");
var badge = home.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Nedostupný");
if (home.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Stáhnout a pustit") != 1 ||
    badge.GetVisualAncestors().OfType<StackPanel>().First().VerticalAlignment != Avalonia.Layout.VerticalAlignment.Top)
    throw new Exception("Označení nedostupného filmu nebo neznámý počet seederů");
Console.WriteLine("OK: štítek Nedostupný a zachování tlačítka při chybějícím počtu seederů");
var field = home.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "FilmQuery");
field.Focus();
field.Text = "Výlet";
home.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
home.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
if (!home.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Výlet na kole"))
    throw new Exception("Enter nezobrazil odpověď na nový dotaz");
if (!source.Query.Contains("&cache=false") || !source.Query.Contains("&q=" + Uri.EscapeDataString("Výlet"))) throw new Exception("Hledání filmu");
field.Text = "   ";
Click("Hledat");
if (source.Query.Contains("&q=")) throw new Exception("Návrat k novinkám");
home.Close();
Console.WriteLine("OK: novinky ze SKTorrentu přes testovací Torznab");

Task.Run(async () => {
    var root = Directory.CreateTempSubdirectory("filmy-tests").FullName;
    try
    {
        using (var old = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(root, "library.db")};Pooling=False"))
        {
            old.Open();
            using var create = old.CreateCommand();
            create.CommandText = "CREATE TABLE films(id TEXT PRIMARY KEY, title TEXT, details TEXT, folder TEXT, video TEXT)";
            create.ExecuteNonQuery();
        }
        foreach (var (body, expected) in new[] {
            ("<html>Chyba: na tento torrent nemate <b>postacujuce Ratio</b>. privateToken</html>", "vyšší ratio"),
            ("<html>Ratio: 2.0 <input name='pwd' type='password'></html>", "přihlášení"),
            ("<html>Ratio: 2.0 <a href='?key=privateToken'>privateToken</a></html>", "webovou stránku"),
            ("invalid", "platný torrent")
        })
        {
            using var testHttp = new HttpClient(new Fixture(System.Text.Encoding.UTF8.GetBytes(body)));
            var rejected = new Downloads(root, testHttp);
            rejected.Open();
            var failed = new Movie(new Film("Test", "", "https://sktorrent.eu/torrent/download.php?id=1&key=privateToken")) { AutoPlay = true };
            await rejected.Run(failed, new Settings { Folder = root });
            if (!failed.Failed || failed.AutoPlay || !failed.Message.Contains(expected) || failed.Message.Contains("privateToken")
                || File.Exists(Path.Combine(root, failed.Id + ".torrent")))
                throw new Exception("Nesprávné hlášení při odmítnutí torrentu");
            await rejected.Close();
        }
        Console.WriteLine("OK: nízké ratio, přihlášení a neplatné odpovědi bez soukromých údajů");
        var video = Path.Combine(root, "test.mkv");
        var sample = Environment.GetEnvironmentVariable("FILMY_TEST_MKV");
        if (sample == null) File.WriteAllBytes(video, new byte[65536]);
        else File.Copy(sample, video);
        File.WriteAllText(Path.Combine(root, "test.en.srt"), "1\n00:00:00,100 --> 00:00:01,500\nTest\n\n");
        File.WriteAllText(Path.Combine(root, "test.cz.srt"), "1\n00:00:00,100 --> 00:00:01,500\nČeské titulky\n\n");
        if (!Cinema.Subtitle(video)!.EndsWith("test.cz.srt")) throw new Exception("Titulky");
        var fixture = new MonoTorrent.TorrentCreator().Create(new MonoTorrent.TorrentFileSource(video)).Encode();
        using var http = new HttpClient(new Fixture(fixture));
        var downloads = new Downloads(root, http);
        downloads.Open();
        var movie = new Movie(new Film("Test", "HD", "https://sktorrent.eu/torrent/download.php?id=42&key=test"));
        downloads.Items.Add(movie);
        movie.Folder = Path.Combine(root, movie.Id);
        Directory.CreateDirectory(movie.Folder);
        File.Copy(video, Path.Combine(movie.Folder, "test.mkv"));
        movie.Folder = "";
        movie.Work = downloads.Run(movie, new Settings { Folder = root });
        await movie.Work.WaitAsync(TimeSpan.FromSeconds(25));
        if (!movie.Ready || !File.Exists(movie.Video)) throw new Exception("Kontrola souboru torrentu");
        var local = Cinema.Command(video, null);
        if (!local.ArgumentList.Contains("--sub-file=" + Path.Combine(root, "test.cz.srt")) ||
            new Uri(local.ArgumentList.Last()).LocalPath != video)
            throw new Exception("Soubor a titulky VLC");
        if (sample != null)
        {
            using var stream = await movie.Manager!.StreamProvider!.CreateHttpStreamAsync(movie.Track!);
            if (!new Uri(stream.FullUri).IsLoopback) throw new Exception("Vzdálený stream");
            foreach (var command in new[] { local, Cinema.Command(video, stream.FullUri) })
            {
                foreach (var option in new[] { "--intf=dummy", "--vout=dummy", "--aout=dummy", "--no-dbus", "--no-audio" })
                    command.ArgumentList.Insert(0, option);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                using var process = System.Diagnostics.Process.Start(command)!;
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
                finally { if (!process.HasExited) process.Kill(); }
                if (process.ExitCode != 0 || elapsed.Elapsed < TimeSpan.FromSeconds(1))
                    throw new Exception("VLC nedokončilo přehrávání");
            }
            Console.WriteLine("OK: přehrání videa ve VLC ze souboru a přes MonoTorrent");
        }
        await downloads.Close();
        var restored = new Downloads(root, http);
        restored.Open();
        var saved = restored.Items.Single();
        if (saved.SizeBytes != new FileInfo(video).Length || !saved.Ready) throw new Exception("Obnova knihovny");
        var same = movie.Film with { Source = "https://sktorrent.eu/torrent/download.php?id=42&key=changed" };
        var other = movie.Film with { Source = "https://sktorrent.eu/torrent/download.php?id=43" };
        if (saved.Film.Source != "" || !saved.Matches(same, same.TorrentKey) || saved.Matches(other, other.TorrentKey))
            throw new Exception("Rozlišení vydání po restartu");
        var on = new Settings { Folder = root };
        var off = on with { SeedAfterDownload = false };
        if (!System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!.SeedAfterDownload ||
            System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(off))!.SeedAfterDownload)
            throw new Exception("Výchozí nebo uložená volba sdílení");
        async Task Sharing(bool enabled)
        {
            restored.Resume(enabled ? on : off);
            await saved.Work!.WaitAsync(TimeSpan.FromSeconds(15));
            for (int i = 0; enabled && i < 50 && saved.Manager?.State != MonoTorrent.Client.TorrentState.Seeding; i++)
                await Task.Delay(100);
            if (!saved.Ready || !File.Exists(saved.Video) || (enabled
                ? saved.Manager?.State != MonoTorrent.Client.TorrentState.Seeding
                : saved.Manager != null && saved.Manager.State != MonoTorrent.Client.TorrentState.Stopped))
                throw new Exception($"Sdílení {enabled}: {saved.Manager?.State} {saved.Message}");
        }
        await Sharing(false);
        if (saved.Manager != null) throw new Exception("Vypnuté sdílení při spuštění");
        await Sharing(true);
        await Sharing(false);
        await Sharing(true);
        Console.WriteLine("OK: obnova seedování a přepnutí za běhu");
        await restored.Remove(saved);
        if (!File.Exists(video) || Directory.Exists(saved.Folder)) throw new Exception("Smazání");
        await restored.Close();

        var changed = new Downloads(root, http);
        changed.Open();
        var next = new Movie(movie.Film);
        changed.Items.Add(next);
        var nextFolder = Directory.CreateDirectory(Path.Combine(root, next.Id));
        File.Copy(video, Path.Combine(nextFolder.FullName, "test.mkv"));
        next.Work = changed.Run(next, on);
        changed.Resume(off);
        await next.Work.WaitAsync(TimeSpan.FromSeconds(25));
        if (!next.Ready || next.Manager?.State != MonoTorrent.Client.TorrentState.Stopped)
            throw new Exception("Vypnutí sdílení během stahování");
        await changed.Close();

        var relocated = Directory.CreateDirectory(Path.Combine(root, "new-container")).FullName;
        var movedFolder = Path.Combine(relocated, next.Id);
        Directory.Move(nextFolder.FullName, movedFolder);
        var mobile = new Downloads(root, http);
        mobile.Open(relocated);
        var moved = mobile.Items.Single();
        if (!moved.Ready || moved.Folder != movedFolder || moved.Video != Path.Combine(movedFolder, "test.mkv"))
            throw new Exception("Přesun knihovny po aktualizaci iOS");
        await mobile.Close();
        Directory.Move(movedFolder, nextFolder.FullName);
        Console.WriteLine("OK: přesun knihovny po aktualizaci iOS");

        File.Delete(Path.Combine(root, next.Id + ".torrent"));
        var missing = new Downloads(root, http);
        missing.Open();
        missing.Resume(on);
        var playable = missing.Items.Single();
        await playable.Work!.WaitAsync(TimeSpan.FromSeconds(5));
        if (!playable.Ready || playable.Failed || !File.Exists(playable.Video) || playable.Manager != null ||
            !playable.Message.Contains("nepodařilo"))
            throw new Exception("Chybějící metadata nesmí zablokovat přehrávání");
        await missing.Close();
        Console.WriteLine("OK: vypnutí před dokončením a obnova bez metadat");
        Console.WriteLine("OK: české titulky, lokální torrent, obnova knihovny a smazání");
    }
    finally { Directory.Delete(root, true); }
}).GetAwaiter().GetResult();

var loginPage = "<form><input name='uid'></form>";
try
{
    SkTorrent.Parse(loginPage);
    throw new Exception("Chybí výzva k přihlášení");
}
catch (MissingIndexerException) { }
foreach (var value in new[] { "0", "12", "–", "" })
{
    var entry = SkTorrent.Parse($"""
        <a href="usercp.php">Profil</a><table><tr>
        <td><a href="details.php?id=1" title="Film.2024">Film</a></td>
        <td><a href="download.php?id=1">Stáhnout</a></td>
        <td>Velkost 3.1 GB | Pridany</td><td>4</td><td><b>{value}</b></td><td>0</td><td>100</td>
        </tr></table>
        """).Single();
    if (entry.SizeBytes is not long size || Transfer.Size(size) != "3,1 GB") throw new Exception("Velikost SKTorrentu");
    if (entry.Unavailable != (value == "0")) throw new Exception("Počet seederů SKTorrentu");
}
Console.WriteLine("OK: SKTorrent rozlišuje seedery, zájemce a neznámé hodnoty");
var films = SkTorrent.Parse("""
<a href="usercp.php">Profil</a>
<table>
<tr><td><a href="torrents.php?category=19">HD</a><a href="details.php?id=1" title="Výlet.2024.HD">Film</a>
<a href="download.php?id=1&amp;x=2">Stáhnout</a></td></tr>
<tr><td><a href="torrents.php?category=9">Jiné</a><a href="details.php?id=2" title="Jiné">Jiné</a>
<a href="download.php?id=2">Stáhnout</a></td></tr>
</table>
""");
if (films.Single().Source != "https://sktorrent.eu/torrent/download.php?id=1&x=2" ||
    SkTorrent.IsDownload(new Uri("https://example.invalid/torrent/download.php?id=1")))
    throw new Exception("Odkazy SKTorrentu");
Console.WriteLine("OK: přihlášení, kategorie a odkazy SKTorrentu");

if (args.Contains("--browser"))
    Task.Run(async () => {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using var sk = new SkTorrent(root);
            using var pw = await Microsoft.Playwright.Playwright.CreateAsync();
            await using var browser = await pw.Chromium.LaunchAsync(new() { Channel = "chromium", ChromiumSandbox = true });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var page = await browser.NewPageAsync();
            await page.RouteAsync("**/*", route => route.FulfillAsync(new() {
                ContentType = "text/html", Body = loginPage
            }));
            var login = sk.SignIn(page, timeout.Token);
            await page.WaitForSelectorAsync("input[name=uid]");
            await page.CloseAsync();
            try { await login; throw new Exception("Zavřené okno"); }
            catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { }
            if (sk.Connected) throw new Exception("Zrušené přihlášení");
            page = await browser.NewPageAsync();
            await page.RouteAsync("**/*", route => route.FulfillAsync(new() {
                ContentType = "text/html",
                Body = "<script>document.cookie='test=ok;path=/torrent/'</script><a href='usercp.php'>Profil</a>"
            }));
            await sk.SignIn(page, timeout.Token);
            if (!sk.Connected) throw new Exception("Uložení relace");
            sk.Forget();
            if (sk.Connected) throw new Exception("Smazání relace");
            Console.WriteLine("OK: zrušení a dokončení přihlášení v prohlížeči");
        }
        finally { Directory.Delete(root, true); }
    }).GetAwaiter().GetResult();

class LoginRequired : ICatalog
{
    public Task<List<Film>> Search(string query, CancellationToken token) => throw new MissingIndexerException();
}

class Fixture(byte[] data) : HttpMessageHandler
{
    public string Query { get; private set; } = "";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Query = request.RequestUri!.Query;
        var body = Query.Contains("&q=")
            ? System.Text.Encoding.UTF8.GetBytes("<rss><channel><item><title>Výlet na kole.2023.HD</title><link>/3</link></item></channel></rss>")
            : data;
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
