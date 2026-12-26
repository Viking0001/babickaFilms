using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using System.Text.RegularExpressions;
using static Filmy.Phone;
using Color = Android.Graphics.Color;
using View = Android.Views.View;
using Orientation = Android.Widget.Orientation;

namespace Filmy;

[Activity(Label = "Filmy", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public sealed partial class MainActivity : Activity
{
    const string Ink = "#142741", Blue = "#174EBD", Green = "#116840", Muted = "#425978", White = "#FFFFFF";
    const int Fill = -1, Wrap = -2;
    LinearLayout cards = null!, controls = null!;
    ScrollView scroll = null!;
    Button searchTab = null!, libraryTab = null!, sort = null!;
    EditText query = null!;
    TextView notice = null!;
    List<Film> results = [];
    string status = "", last = "", term = "";
    bool mine, loginNeeded, visible, initialized;
    int order;
    readonly string[] orders = ["Původní pořadí", "Od nejmenších", "Od největších", "Nejnižší dostupnost", "Nejvyšší dostupnost"];
    readonly CancellationTokenSource life = new();
    CancellationTokenSource? search;
    int D(int value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);
    LinearLayout Box(bool row = false, int pad = 0)
    {
        var box = new LinearLayout(this) { Orientation = row ? Orientation.Horizontal : Orientation.Vertical };
        box.SetPadding(D(pad), D(pad), D(pad), D(pad));
        if (row) box.SetGravity(GravityFlags.CenterVertical);
        return box;
    }
    static LinearLayout.LayoutParams Flex() => new(0, Wrap, 1);
    void Paint(View view, string color, int radius = 12)
    {
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor(color));
        bg.SetCornerRadius(D(radius));
        view.Background = bg;
    }
    TextView Text(string value, int size = 15, string color = Ink, bool bold = false)
    {
        var t = new TextView(this) { Text = value, TextSize = size };
        t.SetTextColor(Color.ParseColor(color));
        if (bold) t.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        t.SetPadding(0, D(3), 0, D(3));
        return t;
    }
    Button Btn(string label, Action click, string color = Blue)
    {
        var b = new Button(this) { Text = label, TextSize = 16 };
        b.SetMinHeight(D(48));
        b.SetMinWidth(0);
        b.SetAllCaps(false);
        b.SetTextColor(Color.White);
        b.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        Paint(b, color, 10);
        b.SetPadding(D(10), D(7), D(10), D(7));
        b.Click += (_, _) => click();
        return b;
    }
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        var root = Box();
        root.SetBackgroundColor(Color.ParseColor("#F2F5FB"));
        root.SetOnApplyWindowInsetsListener(new Insets());
        var tabs = Box(true);
        tabs.SetGravity(GravityFlags.Bottom);
        tabs.SetBackgroundColor(Color.ParseColor(Ink));
        tabs.SetPadding(D(10), D(10), D(10), 0);
        searchTab = Btn("Hledat film", () => Page(false));
        libraryTab = Btn("Moje filmy", () => Page(true));
        var firstTab = Flex();
        firstTab.RightMargin = D(4);
        tabs.AddView(searchTab, firstTab);
        tabs.AddView(libraryTab, Flex());
        var gear = Btn("⚙", Manage, Ink);
        gear.TextSize = 23;
        gear.ContentDescription = "Nastavení";
        tabs.AddView(gear, D(52), D(52));
        root.AddView(tabs);
        controls = Box(false, 12);
        var row = Box(true);
        query = new EditText(this) { Hint = "Název filmu", TextSize = 18, ImeOptions = ImeAction.Search };
        query.SetSingleLine(true);
        query.EditorAction += (_, e) => { e.Handled = true; _ = Search(); };
        row.AddView(query, Flex());
        row.AddView(Btn("Hledat", () => _ = Search()));
        controls.AddView(row);
        var menu = Box(true);
        menu.AddView(Text("Řazení", 15, Muted), Flex());
        sort = Btn(orders[0] + " ▾", Sort, Muted);
        menu.AddView(sort);
        controls.AddView(menu);
        menu.Visibility = ViewStates.Gone;
        root.AddView(controls);
        scroll = new ScrollView(this);
        var content = Box(false, 12);
        notice = Text("", 16, Muted);
        content.AddView(notice);
        cards = Box();
        content.AddView(cards);
        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(Fill, 0, 1));
        SetContentView(root);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            Window?.InsetsController?.SetSystemBarsAppearance((int)WindowInsetsControllerAppearance.LightStatusBars, (int)WindowInsetsControllerAppearance.LightStatusBars);

        if (!Opened)
        {
            try { Library.Open(); Opened = true; Library.Resume(Config); }
            catch { notice.Text = "Knihovnu nelze otevřít. Zkontrolujte úložiště."; return; }
        }
        initialized = true;
        Page(state?.GetBoolean("mine") == true);
        _ = Search();
        _ = Poll();
    }

    sealed class Insets : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View? v, WindowInsets? insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var i = insets!.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime())!;
                v!.SetPadding(i.Left, i.Top, i.Right, i.Bottom);
            }
            return insets!;
        }
    }

    protected override void OnSaveInstanceState(Bundle state)
    {
        state.PutBoolean("mine", mine);
        base.OnSaveInstanceState(state);
    }
    protected override void OnResume()
    {
        base.OnResume();
        visible = true;
        if (Opened) SyncService(this);
        else if (initialized) Recreate();
    }
    protected override void OnPause() { visible = false; base.OnPause(); }
    protected override void OnDestroy() { life.Cancel(); search?.Cancel(); images.Dispose(); base.OnDestroy(); }

    void Page(bool library)
    {
        mine = library;
        foreach (var tab in new[] { searchTab, libraryTab })
        {
            bool active = (tab == libraryTab) == mine;
            var bg = new GradientDrawable();
            bg.SetColor(Color.ParseColor(active ? "#F2F5FB" : Muted));
            float r = D(11);
            bg.SetCornerRadii([r, r, r, r, 0, 0, 0, 0]);
            tab.Background = bg;
            tab.SetTextColor(active ? Color.ParseColor(Ink) : Color.White);
        }
        controls.Visibility = mine ? ViewStates.Gone : ViewStates.Visible;
        scroll.ScrollTo(0, 0);
        Render();
    }
    void Sort()
    {
        new AlertDialog.Builder(this)!.SetTitle("Řazení")!.SetItems(orders, (_, e) => {
            order = e.Which;
            sort.Text = orders[order] + " ▾";
            Render();
            scroll.ScrollTo(0, 0);
        })!.Show();
    }

    async Task Search()
    {
        search?.Cancel();
        var current = search = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        current.CancelAfter(TimeSpan.FromSeconds(45));
        term = query.Text?.Trim() ?? "";
        (GetSystemService(InputMethodService) as InputMethodManager)?.HideSoftInputFromWindow(query.WindowToken, 0);
        results.Clear();
        loginNeeded = false;
        status = "Hledám filmy…";
        if (!mine) { scroll.ScrollTo(0, 0); Render(); }
        try
        {
            ICatalog catalog = Config.Mock ? new Demo() :
                Config.Endpoint != "" ? new Torznab(Torznab.Validate(Config.Endpoint), Config.Key, Http) :
                Site.Connected ? Site : throw new MissingIndexerException();
            var found = await catalog.Search(term, current.Token);
            if (search != current || life.IsCancellationRequested) return;
            results = found;
            status = Config.Mock ? "Ukázkový režim" : found.Count == 0 ? "Žádné výsledky" :
                term == "" ? "Nově přidané filmy" : $"Nalezeno filmů: {found.Count}";
        }
        catch (MissingIndexerException) when (search == current)
        {
            loginNeeded = true;
            status = "Přihlaste se na sktorrent.eu";
        }
        catch { if (search == current) status = "Filmy se nepodařilo načíst. Zkuste hledat znovu."; }
        finally
        {
            if (search == current) { search = null; if (!mine && !life.IsCancellationRequested) Render(); }
            current.Dispose();
        }
    }

    Movie? Match(Film f)
    {
        var key = f.TorrentKey;
        return Movies.FirstOrDefault(m => m.Matches(f, key));
    }

    void Render()
    {
        cards.RemoveAllViews();
        controls.GetChildAt(1)!.Visibility = results.Count > 0 ? ViewStates.Visible : ViewStates.Gone;
        notice.Text = mine ? Movies.Count == 0 ? "Zatím tu nic není." : "Moje filmy" : status;
        if (mine) { foreach (var m in Movies) Card(m.Film, m); return; }
        if (loginNeeded) cards.AddView(Btn("Přihlásit se na SKTorrent", Login));
        long? SortValue(Film f)
        {
            var m = Match(f);
            if (order <= 2) return m?.SizeBytes ?? f.SizeBytes;
            return m is { Track: not null, Ready: false, Failed: false } ? m.ConnectedSeeds : f.Seeders;
        }
        IEnumerable<Film> ordered = order switch {
            1 or 3 => results.OrderBy(f => SortValue(f) ?? long.MaxValue),
            2 or 4 => results.OrderByDescending(SortValue),
            _ => results
        };
        foreach (var film in ordered) Card(film, Match(film));
    }

    void Card(Film f, Movie? m)
    {
        var downloading = m is { Ready: false, Failed: false };
        var unavailable = !mine && f.Unavailable && m == null;
        var card = Box(false, 13);
        Paint(card, mine ? White : m?.Ready == true ? "#DCF7E7" : downloading ? "#DCEFFF" : unavailable ? "#E3E8EF" : White, 16);
        cards.AddView(card, new LinearLayout.LayoutParams(Fill, Wrap) { TopMargin = D(10) });
        var top = Box(true);
        var poster = new ImageView(this);
        Paint(poster, Ink, 8);
        poster.ClipToOutline = true;
        poster.SetImageResource(Resource.Drawable.filmy);
        top.AddView(poster, D(74), D(111));
        if (!Config.Mock && !f.Source.StartsWith("demo:")) _ = Poster(poster, f);
        var info = Box();
        info.SetPadding(D(12), 0, 0, 0);
        top.AddView(info, Flex());
        if (unavailable) {
            var badge = Text("Nedostupný", 14, Muted, true);
            badge.Gravity = GravityFlags.End;
            info.AddView(badge);
            top.Alpha = .7f;
        }
        info.AddView(Text(f.Name, 19, Ink, true));
        info.AddView(Text(f.Details, 14, Muted));
        if ((m?.SizeBytes ?? f.SizeBytes) is long size) info.AddView(Text(Transfer.Size(size), 14, Muted));
        if (!mine)
        {
            int? seeds = downloading && m?.Track != null ? m.ConnectedSeeds : f.Seeders;
            var signal = Box(true);
            var bars = Box(true);
            bars.SetGravity(GravityFlags.Bottom);
            int count = seeds switch { null or 0 => 0, <= 3 => 1, <= 6 => 2, <= 10 => 3, _ => 4 };
            for (int i = 0; i < 4; i++) {
                var bar = new View(this);
                Paint(bar, i >= count ? "#B7C3D0" : count == 1 ? "#C52D39" : count == 4 ? Green : "#DFA400", 1);
                bars.AddView(bar, new LinearLayout.LayoutParams(D(5), D(5 + i * 4)) { RightMargin = D(2) });
            }
            signal.AddView(bars);
            signal.AddView(Text("  Dostupnost: " + (seeds?.ToString() ?? "—"), 14, seeds == 0 ? "#C52D39" : Ink));
            info.AddView(signal);
        }
        card.AddView(top);
        if (m != null && mine && !m.Ready && !m.Failed)
            card.AddView(new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Progress = (int)m.Percent });
        if (m != null && (mine || m.Failed) && m.Message != "") card.AddView(Text(m.Message, 14, m.Failed ? "#992432" : Muted));
        var actions = Box(true);
        actions.SetPadding(0, D(10), 0, 0);
        card.AddView(actions);
        if (m == null) actions.AddView(Btn(unavailable ? "Zkusit stáhnout" : "Stáhnout a pustit", () => Start(f), unavailable ? Muted : Blue), Flex());
        else if (m.Failed) actions.AddView(Btn("Zkusit znovu", () => Retry(m)), Flex());
        else if (m.Ready) actions.AddView(Btn("Přehrát ve VLC", () => Play(m), Green), Flex());
        else if (!mine) actions.AddView(Btn("Stahuje se • Moje filmy", () => Page(true)), Flex());
        else if (buffering != null && preparing == m) actions.AddView(Btn("Pustit později", () => buffering.Cancel()), Flex());
        else if (m.Track != null) actions.AddView(Btn("Přehrát ve VLC", () => Play(m), Green), Flex());
        else actions.AddView(Text(m.Mock ? "Ukázka" : "Připravuji…"), Flex());
        if (mine && Streaming != m)
            actions.AddView(Btn("Smazat", () => Remove(m), Muted), new LinearLayout.LayoutParams(Wrap, Wrap) { LeftMargin = D(8) });
    }
}
