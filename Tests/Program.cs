using Avalonia;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Filmy;

AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
var home = new Home(true);
home.Show();
Button Find(string text) => home.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);
void Click(string text) => Find(text).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
home.GetVisualDescendants().OfType<TextBox>().Single().Text = "řeky";
Click("Hledat");
if (home.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Stáhnout a pustit") != 1)
    throw new Exception("Filtr");
Click("Stáhnout a pustit");
Find("Smazat");
for (int i = 0; i < 3; i++)
{
    Click("Hledat film");
    Click("Hledat film");
    if (home.GetVisualDescendants().OfType<TextBox>().Single().Text != "řeky")
        throw new Exception("Po návratu se ztratil název filmu");
    Find("Stáhnout a pustit");
    Click("Moje filmy");
    Find("Smazat");
}
home.Close();
Console.WriteLine("OK: hledání a knihovna");
using var feed = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
<rss><channel><item><title>Výlet.2023.1080p.CZ.DAB</title><enclosure url="/download/1"/></item>
<item><title>Jiný</title><link>http://localhost:9000/private</link></item></channel></rss>
"""));
var result = Torznab.Parse(feed, new Uri("http://localhost:9117/api")).Single();
if (result.Name != "Výlet" || !result.Details.Contains("Český dabing") || !result.Details.Contains("HD"))
    throw new Exception("Torznab");
Console.WriteLine("OK: Torznab");

var source = new Fixture(System.Text.Encoding.UTF8.GetBytes("""
<rss><channel>
<item><title>Starší.2022.HD</title><link>/1</link><pubDate>Mon, 01 Jan 2024 10:00:00 GMT</pubDate></item>
<item><title>Novinka.2020.HD</title><link>/2</link><pubDate>Tue, 02 Jan 2024 10:00:00 GMT</pubDate></item>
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
var field = home.GetVisualDescendants().OfType<TextBox>().Single();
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
        var video = Path.Combine(root, "test.mkv");
        File.WriteAllBytes(video, new byte[65536]);
        File.WriteAllText(Path.Combine(root, "test.en.srt"), "");
        File.WriteAllText(Path.Combine(root, "test.cz.srt"), "");
        if (!Cinema.Subtitle(video)!.EndsWith("test.cz.srt")) throw new Exception("Titulky");
        var fixture = new MonoTorrent.TorrentCreator().Create(new MonoTorrent.TorrentFileSource(video)).Encode();
        using var http = new HttpClient(new Fixture(fixture));
        var downloads = new Downloads(root, http);
        downloads.Open();
        var movie = new Movie(new Film("Test", "HD", "https://example.invalid/test"));
        downloads.Items.Add(movie);
        movie.Folder = Path.Combine(root, movie.Id);
        Directory.CreateDirectory(movie.Folder);
        File.Copy(video, Path.Combine(movie.Folder, "test.mkv"));
        movie.Folder = "";
        movie.Work = downloads.Run(movie, new Settings { Folder = root });
        await movie.Work.WaitAsync(TimeSpan.FromSeconds(25));
        if (!movie.Ready || !File.Exists(movie.Video)) throw new Exception("Kontrola souboru torrentu");
        await downloads.Close();
        var restored = new Downloads(root, http);
        restored.Open();
        var saved = restored.Items.Single();
        if (!saved.Ready) throw new Exception("Obnova knihovny");
        await restored.Remove(saved);
        if (!File.Exists(video) || Directory.Exists(saved.Folder)) throw new Exception("Smazání");
        await restored.Close();
        Console.WriteLine("OK: české titulky, lokální torrent, obnova knihovny a smazání");
    }
    finally { Directory.Delete(root, true); }
}).GetAwaiter().GetResult();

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
