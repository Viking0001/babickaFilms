using Foundation;
using UIKit;
using WebKit;
using static Filmy.Settings;

namespace Filmy;

sealed partial class Library
{
    void Alert(string text)
    {
        var alert = UIAlertController.Create("Filmy", text, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        PresentViewController(alert, true, null);
    }

    async void Start(Film film)
    {
        if (settings.Mock) { Alert("Ukázkový režim nestahuje skutečné filmy."); return; }
        var movie = new Movie(film);
        library.Items.Insert(0, movie);
        movie.Work = library.Run(movie, settings);
        tabs.SelectedSegment = 1;
        tabs.SendActionForControlEvents(UIControlEvent.ValueChanged);
        await movie.Work;
        Render(false);
    }

    void Play(Movie movie, UIView source)
    {
        if (movie.Video == null || !File.Exists(movie.Video)) { Alert("Soubor se nenašel."); return; }
        var share = new UIActivityViewController(new NSObject[] { NSUrl.FromFilename(movie.Video) }, null);
        if (share.PopoverPresentationController is { } pop)
        {
            pop.SourceView = source;
            pop.SourceRect = source.Bounds;
        }
        PresentViewController(share, true, null);
    }

    void ConfirmDelete(Movie movie)
    {
        var dialog = UIAlertController.Create("Smazat film i se soubory?", movie.Film.Name, UIAlertControllerStyle.Alert);
        dialog.AddAction(UIAlertAction.Create("Zrušit", UIAlertActionStyle.Cancel, null));
        dialog.AddAction(UIAlertAction.Create("Smazat", UIAlertActionStyle.Destructive, async _ => {
            try { await library.Remove(movie); Render(false); }
            catch { Alert("Film se nepodařilo smazat."); }
        }));
        PresentViewController(dialog, true, null);
    }

    void Login()
    {
        var screen = new UIViewController();
        var web = new WKWebView(CoreGraphics.CGRect.Empty, new WKWebViewConfiguration());
        screen.View = web;
        var nav = new UINavigationController(screen);
        screen.NavigationItem.LeftBarButtonItem = new UIBarButtonItem("Zrušit", UIBarButtonItemStyle.Plain,
            (_, _) => nav.DismissViewController(true, null));
        screen.NavigationItem.RightBarButtonItem = new UIBarButtonItem("Hotovo", UIBarButtonItemStyle.Done,
            async (_, _) => {
                if (web.Url?.Host == "sktorrent.eu")
                {
                    try {
                        var agent = await web.EvaluateJavaScriptAsync("navigator.userAgent");
                        Pref.SetString(agent.ToString(), "agent");
                    } catch { /* Search validates the login. */ }
                }
                nav.DismissViewController(true, Search);
            });
        web.LoadRequest(new NSUrlRequest(new NSUrl("https://sktorrent.eu/torrent/login.php")));
        PresentViewController(nav, true, null);
    }

    void Options()
    {
        var dialog = UIAlertController.Create("Nastavení", "Sdílení po stažení spotřebovává data i na mobilní síti.", UIAlertControllerStyle.Alert);
        dialog.AddTextField(f => { f.Placeholder = "Limit KB/s (0 bez omezení)"; f.Text = settings.LimitKB.ToString();
            f.KeyboardType = UIKeyboardType.NumberPad; });
        dialog.AddTextField(f => { f.Placeholder = "Volitelná adresa Torznab (HTTPS)"; f.Text = Pref.StringForKey("endpoint");
            f.KeyboardType = UIKeyboardType.Url; f.AutocapitalizationType = UITextAutocapitalizationType.None; });
        dialog.AddTextField(f => { f.Placeholder = "Klíč Torznab"; f.SecureTextEntry = true; f.Text = Pref.StringForKey("key"); });
        void Option(string caption, Action handler) =>
            dialog.AddAction(UIAlertAction.Create(caption, UIAlertActionStyle.Default, _ => handler()));
        Option("Uložit", () => {
            var fields = dialog.TextFields!;
            var url = fields[1].Text?.Trim() ?? "";
            var key = fields[2].Text?.Trim() ?? "";
            try {
                if (!int.TryParse(fields[0].Text, out int limit) || limit < 0 || limit > int.MaxValue / 1024 ||
                    (url != "" && (Torznab.Validate(url).Scheme != "https" || key == ""))) throw new ArgumentException();
                Pref.SetInt(limit, "limit");
                Pref.SetString(url, "endpoint");
                Pref.SetString(url == "" ? "" : key, "key");
                Search();
            } catch { Alert("Zkontrolujte limit, adresu HTTPS a klíč."); }
        });
        Option(settings.SeedAfterDownload ? "Vypnout sdílení po stažení" : "Zapnout sdílení po stažení", () => {
            Pref.SetBool(settings.SeedAfterDownload, "noSeed");
            library.Resume(settings);
        });
        Option(settings.Mock ? "Ukončit ukázku" : "Ukázkový režim", () => {
            Pref.SetBool(!settings.Mock, "demo");
            library.Resume(settings);
            Search();
        });
        Option("Zapomenout přihlášení", async () => {
            await site.LoadCookies(true);
            Pref.RemoveObject("agent");
            Search();
        });
        dialog.AddAction(UIAlertAction.Create("Zavřít", UIAlertActionStyle.Cancel, null));
        PresentViewController(dialog, true, null);
    }
}
