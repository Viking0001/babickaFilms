using Avalonia;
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
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
}
