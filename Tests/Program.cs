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
