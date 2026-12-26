using Foundation;
using UIKit;
using WebKit;
using System.Text.RegularExpressions;
using static Filmy.Settings;

namespace Filmy;

sealed partial class Library : UIViewController
{
    readonly Settings settings = new();
    readonly SkTorrent site = new();
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(40) };
    readonly UITextField query = new() { Placeholder = "Název filmu", BorderStyle = UITextBorderStyle.RoundedRect,
        ReturnKeyType = UIReturnKeyType.Search, ClearButtonMode = UITextFieldViewMode.Always };
    readonly UISegmentedControl tabs = new(new string[] { "Hledat film", "Moje filmy" });
    readonly UISegmentedControl sort = new(new string[] { "Výchozí", "Dostupnost", "Velikost" });
    readonly UIStackView cards = Stack();
    readonly UIScrollView scroll = new() { KeyboardDismissMode = UIScrollViewKeyboardDismissMode.OnDrag };
    readonly Dictionary<Movie, UILabel> updates = new();
    Downloads library = null!;
    NSTimer? timer;
    List<Film> results = [];
    string status = "";
    bool login;
    CancellationTokenSource search = new();
    bool Mine => tabs.SelectedSegment == 1;

    static UIStackView Stack(bool row = false) => new() {
        Axis = row ? UILayoutConstraintAxis.Horizontal : UILayoutConstraintAxis.Vertical, Spacing = 10 };
    static UILabel Text(string value, int size = 16) => new() {
        Text = value, Lines = 0, Font = UIFont.SystemFontOfSize(size, size > 16 ? UIFontWeight.Bold : UIFontWeight.Regular) };
    static UIButton Button(string title, Action action)
    {
        var b = new UIButton(UIButtonType.System) { BackgroundColor = UIColor.SystemBlue };
        b.SetTitle(title, UIControlState.Normal);
        b.SetTitleColor(UIColor.White, UIControlState.Normal);
        b.TitleLabel!.Font = UIFont.BoldSystemFontOfSize(16);
        b.HeightAnchor.ConstraintGreaterThanOrEqualTo(46).Active = true;
        b.Layer.CornerRadius = 11;
        b.TouchUpInside += (_, _) => action();
        return b;
    }

    static void Fill(UIView view, UILayoutGuide guide, int margin)
    {
        view.TranslatesAutoresizingMaskIntoConstraints = false;
        view.TopAnchor.ConstraintEqualTo(guide.TopAnchor, margin).Active = true;
        view.BottomAnchor.ConstraintEqualTo(guide.BottomAnchor, -margin).Active = true;
        view.LeadingAnchor.ConstraintEqualTo(guide.LeadingAnchor, margin).Active = true;
        view.TrailingAnchor.ConstraintEqualTo(guide.TrailingAnchor, -margin).Active = true;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        OverrideUserInterfaceStyle = UIUserInterfaceStyle.Light;
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        var page = Stack();
        View.AddSubview(page);
        Fill(page, View.SafeAreaLayoutGuide, 12);
        var header = Stack(true);
        var gear = Button("", Options);
        gear.SetImage(UIImage.GetSystemImage("gearshape.fill"), UIControlState.Normal);
        gear.TintColor = UIColor.White;
        gear.AccessibilityLabel = "Nastavení";
        gear.WidthAnchor.ConstraintEqualTo(46).Active = true;
        header.AddArrangedSubview(tabs);
        header.AddArrangedSubview(gear);
        var bar = Stack(true);
        bar.AddArrangedSubview(query);
        var find = Button("Hledat", Search);
        find.WidthAnchor.ConstraintEqualTo(82).Active = true;
        bar.AddArrangedSubview(find);
        foreach (var child in new UIView[] { header, bar, sort, scroll }) page.AddArrangedSubview(child);
        scroll.AddSubview(cards);
        Fill(cards, scroll.ContentLayoutGuide, 0);
        cards.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor).Active = true;
        tabs.SelectedSegment = sort.SelectedSegment = 0;
        tabs.ValueChanged += (_, _) => { bar.Hidden = sort.Hidden = Mine; View.EndEditing(true); Render(); };
        sort.ValueChanged += (_, _) => Render();
        query.ShouldReturn = _ => { Search(); return true; };
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Filmy");
        Prepare(root);
        library = new(root, http, site);
        library.Open(settings.Destination);
        library.Resume(settings);
        var completed = library.Items.Count(m => m.Ready);
        timer = NSTimer.CreateRepeatingScheduledTimer(1.0, _ => {
            var count = library.Items.Count(m => m.Ready);
            if (count != completed)
            {
                completed = count;
                Render(false);
            }
            foreach (var (movie, label) in updates) label.Text = Progress(movie);
        });
        Search();
    }

    async void Search()
    {
        View!.EndEditing(true);
        search.Cancel();
        var token = (search = new()).Token;
        results = [];
        status = "Hledám…";
        login = false;
        Render();
        try
        {
            var endpoint = Pref.StringForKey("endpoint") ?? "";
            ICatalog catalog = settings.Mock ? new Demo() : endpoint != "" ?
                new Torznab(Torznab.Validate(endpoint), Pref.StringForKey("key") ?? "", http) : site;
            if (catalog == site) await site.LoadCookies();
            var list = await catalog.Search(query.Text ?? "", token);
            if (token.IsCancellationRequested) return;
            results = list;
            status = list.Count == 0 ? "Nic se nenašlo." : "";
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            login = ex is MissingIndexerException;
            status = login ? "Přihlaste se na sktorrent.eu" : "Hledání selhalo. Zkontrolujte připojení a zdroj.";
        }
        catch (Exception) when (token.IsCancellationRequested) { return; }
        Render();
    }

    static string Progress(Movie m) => (m.Ready ? "Staženo  " : "") + m.Message;
    void Render(bool reset = true)
    {
        if (reset) scroll.SetContentOffset(CoreGraphics.CGPoint.Empty, false);
        foreach (var child in cards.ArrangedSubviews) child.RemoveFromSuperview();
        updates.Clear();
        if (Mine)
        {
            if (library.Items.Count == 0) cards.AddArrangedSubview(Text("Zatím tu nemáte žádné filmy."));
            foreach (var m in library.Items) Card(m.Film, m);
            return;
        }
        if (status != "") cards.AddArrangedSubview(Text(status));
        if (login) cards.AddArrangedSubview(Button("Přihlásit se na SKTorrent", Login));
        IEnumerable<Film> list = sort.SelectedSegment switch {
            1 => results.OrderByDescending(f => f.Seeders), 2 => results.OrderByDescending(f => f.SizeBytes), _ => results };
        foreach (var film in list)
            Card(film, library.Items.FirstOrDefault(m => m.Matches(film, film.TorrentKey)));
    }

    void Card(Film f, Movie? m)
    {
        var card = Stack();
        cards.AddArrangedSubview(card);
        card.LayoutMargins = new UIEdgeInsets(14,14,14,14);
        card.LayoutMarginsRelativeArrangement = true;
        card.Layer.CornerRadius = 16;
        card.BackgroundColor = m != null ? (m.Ready ? UIColor.FromRGB(213,247,224) : UIColor.FromRGB(217,238,255))
            : f.Unavailable ? UIColor.SystemGray5 : UIColor.White;
        var row = Stack(true);
        var poster = new UIImageView(UIImage.FromBundle("Placeholder.png")) { ContentMode = UIViewContentMode.ScaleAspectFit };
        poster.WidthAnchor.ConstraintEqualTo(74).Active = true;
        poster.HeightAnchor.ConstraintGreaterThanOrEqualTo(110).Active = true;
        row.AddArrangedSubview(poster);
        if (!settings.Mock) Poster(poster, f);
        var info = Stack();
        row.AddArrangedSubview(info);
        card.AddArrangedSubview(row);
        if (m == null && f.Unavailable) {
            var tag = Text("Nedostupný");
            tag.TextAlignment = UITextAlignment.Right;
            info.AddArrangedSubview(tag);
            card.Alpha = .65f;
        }
        info.AddArrangedSubview(Text(f.Name, 19));
        info.AddArrangedSubview(Text(f.Details));
        if ((m?.SizeBytes ?? f.SizeBytes) is long size) info.AddArrangedSubview(Text(Transfer.Size(size)));
        if (!Mine)
        {
            var signal = Text(f.Seeders is int n ? $"Dostupnost  {(n <= 3 ? "▂" : n < 10 ? "▂▄" : "▂▄▆")}  {n}" : "Dostupnost neznámá");
            signal.TextColor = f.Seeders switch { null => UIColor.DarkGray, <= 3 => UIColor.SystemRed,
                < 10 => UIColor.FromRGB(155,113,0), _ => UIColor.FromRGB(18,115,53) };
            info.AddArrangedSubview(signal);
        }
        if (m == null)
        {
            if (!f.Unavailable) card.AddArrangedSubview(Button("Stáhnout", () => Start(f)));
            return;
        }
        card.AddArrangedSubview(updates[m] = Text(Progress(m)));
        if (m.Ready) card.AddArrangedSubview(Button("Otevřít ve VLC…", () => Play(m, card)));
        if (Mine)
        {
            var remove = Button("Smazat", () => ConfirmDelete(m));
            remove.BackgroundColor = UIColor.DarkGray;
            card.AddArrangedSubview(remove);
        }
    }

    readonly Dictionary<string, UIImage?> posters = new();
    readonly SemaphoreSlim slots = new(4);
    async void Poster(UIImageView view, Film film)
    {
        var year = Regex.Match(film.Details, @"(19|20)d{2}").Value;
        var key = film.Name + year;
        await slots.WaitAsync();
        try
        {
            if (!posters.TryGetValue(key, out var image))
            {
                var bytes = await PosterCatalog.Fetch(http, film.Name, year, search.Token);
                image = bytes == null ? null : UIImage.LoadFromData(NSData.FromArray(bytes));
                if (posters.Count >= 100) posters.Clear();
                posters[key] = image;
            }
            if (image != null) view.Image = image;
        }
        catch (Exception) { /* Keep the application icon. */ }
        finally { slots.Release(); }
    }
}
