using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Filmy;

public partial class Home : Window
{
    const string Blue = "#174EBD", Green = "#116840", Ink = "#142741", Muted = "#425978";
    readonly TextBox query = new() { Name = "FilmQuery", Watermark = "Napište název filmu", FontSize = 24, MinHeight = 66,
        VerticalContentAlignment = VerticalAlignment.Center, CornerRadius = new(12), Padding = new(18, 8) };
    readonly StackPanel cards = new() { Spacing = 14 };
    readonly StackPanel main = new() { Spacing = 20 };
    readonly TextBlock notice = Label("", 20, Muted);
    readonly Button searchTab, libraryTab, settingsButton;
    readonly Grid searchRow, statusRow;
    readonly StackPanel sortPanel;
    readonly ComboBox sort = new() {
        ItemsSource = new[] { "Původní pořadí", "Velikost od nejmenší", "Velikost od největší",
            "Nejnižší dostupnost", "Nejvyšší dostupnost" },
        SelectedIndex = 0, FontSize = 18, MinWidth = 248, MinHeight = 46,
        VerticalContentAlignment = VerticalAlignment.Center
    };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(35) };
    readonly Downloads? downloads;
    readonly List<Movie> movies;
    readonly Jackett jackett = new();
    readonly SkTorrent sk = new();
    readonly Posters posters = new();
    CancellationTokenSource? login;
    Settings config = new();
    bool closing, closed, playing, admin;
    Movie? preparing, watching;
    System.Diagnostics.Process? vlc;
    CancellationTokenSource? buffering;
    bool broken;
    ICatalog catalog = new Demo();
    List<Film> results = [];
    CancellationTokenSource? request;
    bool library, browsing, needsSetup;
    string searchStatus = "";

    public Home(bool preview = false, ICatalog? previewCatalog = null)
    {
        movies = [];
        if (preview) { catalog = previewCatalog ?? catalog; config = config with { Mock = true }; }
        else
        {
            try
            {
                config = Settings.Load();
                downloads = new(Settings.Root, http, sk);
                downloads.Open();
                movies = downloads.Items;
                Configure();
            }
            catch { broken = true; }
        }
        Title = "Filmy";
        using (var icon = typeof(Home).Assembly.GetManifestResourceStream("Filmy.Filmy.png")!)
            Icon = new WindowIcon(icon);
        Width = 1040; Height = 760; MinWidth = 740; MinHeight = 520;
        Background = Brush.Parse("#F2F5FB");
        FontSize = 22;
        searchRow = Pair(query, ActionButton("Hledat", () => _ = Search()));
        sortPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10,
            Children = { Label("Řazení", 18, Muted), sort } };
        statusRow = Pair(notice, sortPanel);
        sort.SelectionChanged += (_, _) => { if (!library) RenderCards(); };
        searchTab = ActionButton("Hledat film", () => ShowPage(false));
        libraryTab = ActionButton("Moje filmy", () => ShowPage(true));
        settingsButton = ActionButton(new PathIcon {
            Width = 30, Height = 30, Foreground = Brushes.White,
            Data = Geometry.Parse("M10,0 H14 L14.6,3 A9.4,9.4 0 0 1 16.5,3.8 L19,2.1 L21.9,5 L20.2,7.5 " +
                "A9.4,9.4 0 0 1 21,9.4 L24,10 V14 L21,14.6 A9.4,9.4 0 0 1 20.2,16.5 L21.9,19 " +
                "L19,21.9 L16.5,20.2 A9.4,9.4 0 0 1 14.6,21 L14,24 H10 L9.4,21 A9.4,9.4 0 0 1 7.5,20.2 " +
                "L5,21.9 L2.1,19 L3.8,16.5 A9.4,9.4 0 0 1 3,14.6 L0,14 V10 L3,9.4 A9.4,9.4 0 0 1 3.8,7.5 " +
                "L2.1,5 L5,2.1 L7.5,3.8 A9.4,9.4 0 0 1 9.4,3 Z M12,7.5 A4.5,4.5 0 1 0 12,16.5 A4.5,4.5 0 1 0 12,7.5 Z")
        }, Manage, Muted);
        settingsButton.Width = 60;
        settingsButton.Padding = new(0);
        settingsButton.VerticalContentAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(settingsButton, "Nastavení");
        ToolTip.SetTip(settingsButton, "Nastavení (Ctrl + ,)");
        searchTab.CornerRadius = libraryTab.CornerRadius = new(12, 12, 0, 0);
        searchTab.BorderThickness = libraryTab.BorderThickness = new(0);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            RenderTransform = new TranslateTransform(0, 1),
            VerticalAlignment = VerticalAlignment.Bottom, Children = { searchTab, libraryTab } };
        settingsButton.Margin = new(0, 12);
        var header = new Border { Background = Brush.Parse(Ink), Padding = new(32, 0),
            Child = Pair(tabs, settingsButton) };
        DockPanel.SetDock(header, Dock.Top);
        Content = new DockPanel { Children = { header, new ScrollViewer {
            Content = new Border { MaxWidth = 1120, Padding = new(32, 26), Child = main }
        } } };
        query.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = Search(); } };
        timer.Tick += (_, _) => Tick();
        KeyDown += (_, e) => {
            if (e.Key == Key.OemComma && e.KeyModifiers == KeyModifiers.Control) Manage();
        };
        Opened += async (_, _) => {
            if (broken) { notice.Text = "Nastavení se nepodařilo načíst. Zavolejte vnukovi."; return; }
            timer.Start();
            if (!preview) Resume();
            await Search();
        };
        if (!preview) Closing += async (_, e) => {
            if (closed) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            login?.Cancel();
            timer.Stop();
            request?.Cancel();
            buffering?.Cancel();
            try { vlc?.CloseMainWindow(); } catch { }
            IsEnabled = false;
            notice.Text = "Ukládám filmy…";
            try { if (downloads != null) await downloads.Close(); } catch { }
            try { await jackett.Stop(); } catch { }
            sk.Dispose();
            http.Dispose();
            closed = true;
            Dispatcher.UIThread.Post(Close);
        };
        Closed += (_, _) => { timer.Stop(); posters.Dispose(); };
        ShowPage(false);
    }

    static TextBlock Label(string text, double size = 22, string color = Ink, bool bold = false) =>
        new() { Text = text, FontSize = size, Foreground = Brush.Parse(color),
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? FontWeight.Bold : FontWeight.Normal };

    static Button ActionButton(object text, Action run, string color = Blue)
    {
        var b = new Button { Content = text, FontSize = 21, FontWeight = FontWeight.SemiBold,
            Background = Brush.Parse(color), Foreground = Brushes.White, MinHeight = 60,
            CornerRadius = new(12), Padding = new(22, 10), VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center };
        b.Click += (_, _) => run();
        return b;
    }

    static Grid Pair(Control left, Control right)
    {
        var grid = new Grid { ColumnDefinitions = new("*,16,Auto") };
        Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);
        return grid;
    }

    void ShowPage(bool mine)
    {
        library = mine;
        var active = mine ? libraryTab : searchTab;
        var inactive = mine ? searchTab : libraryTab;
        active.Background = Background;
        active.Foreground = Brush.Parse(Ink);
        inactive.Background = Brush.Parse(Muted);
        inactive.Foreground = Brushes.White;
        foreach (var tab in new[] { active, inactive })
        {
            tab.Resources["ButtonBackgroundPointerOver"] = tab.Background;
            tab.Resources["ButtonForegroundPointerOver"] = tab.Foreground;
        }
        main.Children.Clear();
        main.Children.Add(Label(mine ? "Moje filmy" : "Na co se dnes podíváme?", 32, Ink, true));
        if (!mine) main.Children.Add(searchRow);
        main.Children.Add(statusRow);
        main.Children.Add(cards);
        RenderCards();
        if (!mine) query.Focus();
    }

    async Task Login()
    {
        if (login != null || closing) return;
        using var current = login = new();
        settingsButton.IsEnabled = searchRow.IsEnabled = false;
        needsSetup = false;
        void Status(string text)
        {
            searchStatus = text;
            if (!library && !closing) RenderCards();
        }
        try
        {
            Status("Otevírám SKTorrent…");
            await sk.Login(Status, current.Token);
            if (!closing) await Search();
        }
        catch (OperationCanceledException)
        {
            needsSetup = true;
            Status("Přihlášení bylo zrušeno.");
        }
        catch
        {
            needsSetup = true;
            Status("Přihlášení se nezdařilo. Zkontrolujte připojení a zkuste to znovu.");
        }
        finally
        {
            login = null;
            settingsButton.IsEnabled = searchRow.IsEnabled = true;
        }
    }

    async Task Search()
    {
        request?.Cancel();
        var current = request = new();
        var term = query.Text?.Trim() ?? "";
        browsing = term.Length == 0;
        needsSetup = false;
        results.Clear();
        searchStatus = browsing ? "Načítám filmy…" : "Hledám filmy…";
        if (!library) RenderCards();
        var automatic = !config.Mock && config.Key.Length == 0 && Jackett.Automatic(new Uri(config.Endpoint));
        try
        {
            ICatalog source = catalog;
            if (automatic && sk.Connected) source = sk;
            else if (!config.Mock && Jackett.Local(config.Endpoint))
            {
                try { await jackett.Start(); }
                catch when (automatic) { throw new MissingIndexerException(); }
                if (automatic)
                {
                    try { source = await Jackett.LocalCatalog(http, current.Token); }
                    catch when (!current.IsCancellationRequested) { throw new MissingIndexerException(); }
                }
            }
            current.Token.ThrowIfCancellationRequested();
            current.CancelAfter(TimeSpan.FromSeconds(45));
            var found = await source.Search(term, current.Token);
            current.Token.ThrowIfCancellationRequested();
            searchStatus = "";
            results = found;
            if (!library) RenderCards();
        }
        catch (MissingIndexerException)
        {
            if (current != request || closing) return;
            needsSetup = true;
            searchStatus = "Pro zobrazení filmů se přihlaste na sktorrent.eu.";
            if (!library) RenderCards();
        }
        catch
        {
            if (current != request || closing) return;
            needsSetup = automatic;
            searchStatus = "Filmy se nepodařilo načíst. Zkuste znovu tlačítko Hledat nebo zavolejte vnukovi.";
            if (!library) RenderCards();
        }
        finally
        {
            if (request == current) request = null;
            current.Dispose();
        }
    }

    void RenderCards()
    {
        cards.Children.Clear();
        sortPanel.IsVisible = !library && results.Count > 0 && searchStatus == "";
        notice.Text = catalog is Demo ? "Ukázkový režim • Filmy a stahování jsou na zkoušku." : "";
        if (library)
        {
            foreach (var m in movies) AddCard(m.Film, m);
            if (movies.Count == 0) cards.Children.Add(Label("Zatím tu nic není. Vyberte si film přes Hledat film."));
        }
        else
        {
            if (searchStatus != "")
            {
                notice.Text = searchStatus;
                if (needsSetup)
                {
                    cards.Children.Add(ActionButton("Přihlásit se na SKTorrent", () => _ = Login()));
                }
                return;
            }
            if (browsing && catalog is Torznab)
                notice.Text = config.Endpoint.Contains("/indexers/sktorrent", StringComparison.OrdinalIgnoreCase)
                    ? "Nově přidané filmy ze SKTorrentu" : "Nově přidané filmy";
            if (!browsing && catalog is Torznab && results.Count > 0)
                notice.Text = $"Počet nalezených filmů: {results.Count}";
            foreach (var (film, match) in SortedResults()) AddCard(film, null, match);
            if (results.Count == 0) cards.Children.Add(Label(browsing ? "Nové filmy teď nejsou k dispozici. Zkuste vyhledat film podle názvu." : "Zkuste zadat jiný název filmu."));
        }
    }

    Movie? FindMovie(Film film)
    {
        var key = film.TorrentKey;
        return movies.FirstOrDefault(m => m.Matches(film, key));
    }

    static Control Signal(int? seeds, bool connected)
    {
        var (bars, color) = seeds switch
        {
            null => (0, "#8793A5"),
            0 => (0, "#C52D39"),
            <= 3 => (1, "#C52D39"),
            <= 6 => (2, "#E4AC00"),
            <= 10 => (3, "#E4AC00"),
            _ => (4, "#16824C")
        };
        var signal = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
            signal.Children.Add(new Border {
                Width = 6, Height = 6 + 5 * i, CornerRadius = new(1.5),
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = Brush.Parse(i < bars ? color : seeds == 0 ? "#E9B5BA" : "#CBD4E0")
            });
        var text = seeds.HasValue ? $"Dostupnost: {seeds}" : "Dostupnost neznámá";
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9,
            Children = { signal, Label(text, 17, seeds == 0 ? color : Ink, true) } };
        ToolTip.SetTip(row, connected ? "Počet připojených uživatelů s celým filmem." :
            "Počet uživatelů s celým filmem podle zdroje. Červená 0–3, žlutá 4–10, zelená 11 a více.");
        return row;
    }

    static int? SeedCount(Film film, Movie? match) =>
        match is { Ready: false, Failed: false, Track: not null } ? match.ConnectedSeeds : film.Seeders;

    IEnumerable<(Film Film, Movie? Match)> SortedResults()
    {
        var rows = results.Select(f => (Film: f, Match: FindMovie(f)));
        long? Value((Film Film, Movie? Match) row) => sort.SelectedIndex is 1 or 2
            ? row.Match?.SizeBytes ?? row.Film.SizeBytes : SeedCount(row.Film, row.Match);
        return sort.SelectedIndex switch
        {
            1 or 3 => rows.OrderBy(r => Value(r) ?? long.MaxValue),
            2 or 4 => rows.OrderByDescending(Value),
            _ => rows
        };
    }

    void AddCard(Film film, Movie? movie, Movie? match = null)
    {
        var downloaded = match?.Ready == true;
        var downloading = match is { Ready: false, Failed: false } && (match.Mock || match.Work != null);
        var unavailable = movie == null && film.Unavailable && !downloading && !downloaded;
        var size = movie?.SizeBytes ?? match?.SizeBytes ?? film.SizeBytes;
        var details = film.Details;
        if (size is > 0) details += (details.Length > 0 ? "   •   " : "") + Transfer.Size(size.Value);
        var title = Label(film.Name, 25, Ink, true);
        var description = Label(details, 19, Muted);
        if (unavailable) title.Opacity = description.Opacity = 0.6;
        var info = new StackPanel { Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children = { title, description } };
        if (movie == null) info.Children.Add(Signal(SeedCount(film, match), downloading && match?.Track != null));
        var actions = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (downloaded)
        {
            info.Children.Add(Label("Staženo", 18, Green, true));
            actions.Children.Add(ActionButton("Přehrát", () => Start(film), Green));
        }
        else if (downloading)
        {
            info.Children.Add(Label("Stahuje se", 18, Blue, true));
            actions.Children.Add(ActionButton("Moje filmy", () => ShowPage(true)));
        }
        else if (unavailable)
        {
            actions.VerticalAlignment = VerticalAlignment.Top;
            var badge = new Border {
                Background = Brush.Parse("#DDE2E9"), CornerRadius = new(8), Padding = new(12, 6),
                Child = Label("Nedostupný", 18, "#3D4859", true)
            };
            ToolTip.SetTip(badge, "Podle zdroje teď nikdo nesdílí celý film. Skutečnou dostupnost ověříte při stahování.");
            badge.HorizontalAlignment = HorizontalAlignment.Right;
            actions.Children.Add(badge);
            actions.Children.Add(ActionButton("Zkusit stáhnout", () => Start(film), Muted));
        }
        else if (movie == null)
            actions.Children.Add(ActionButton("Stáhnout a pustit", () => Start(film)));
        else
        {
            if (movie.Ready && movie.Message.Length > 0) info.Children.Add(Label(movie.Message, 18, Muted));
            if (!movie.Ready)
            {
                if (!movie.Failed) info.Children.Add(new ProgressBar { Value = movie.Percent, Height = 16, Foreground = Brush.Parse(Blue) });
                info.Children.Add(Label(Status(movie), 20, movie.Failed ? "#92232A" : Ink));
            }
            if (!playing && (movie.Ready || movie.Track != null && !movie.Failed))
                actions.Children.Add(ActionButton("Přehrát", () => Play(movie), Green));
            if (watching == movie) info.Children.Add(Label("Přehrává se ve VLC", 20));
            if (movie.Failed && watching != movie)
                actions.Children.Add(ActionButton("Zkusit znovu", () => Retry(movie)));
            if (preparing == movie)
                actions.Children.Add(ActionButton("Pustit později", () => buffering?.Cancel()));
            var remove = ActionButton("Smazat", () => Confirm(movie), "#EBEFF6");
            remove.Foreground = Brush.Parse(Muted); remove.MinHeight = 44; remove.FontSize = 18;
            if (watching != movie) actions.Children.Add(remove);
        }
        var content = config.Mock ? info : posters.WithPoster(film, info, unavailable);
        var background = downloaded ? "#DCF7E7" : downloading ? "#DCEFFF" : unavailable ? "#E9EDF2" : "#FFFFFF";
        var outline = downloaded ? "#92D4AF" : downloading ? "#99CCF6" : "#D9E1EF";
        cards.Children.Add(new Border { Background = Brush.Parse(background), BorderBrush = Brush.Parse(outline),
            BorderThickness = new(1), CornerRadius = new(16), Padding = new(22, 18), Child = Pair(content, actions) });
    }

    static string Status(Movie m) => m.Message.Length > 0 ? m.Message : $"Stahuje se… {Math.Floor(m.Percent)} %";

    async void Confirm(Movie m)
    {
        var dialog = new Window { Title = "Smazat film", Width = 520, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        dialog.Content = new StackPanel { Margin = new(26), Spacing = 18, Children = {
            Label("Opravdu smazat tento film?", 26, Ink, true), Label(m.Film.Name),
            Pair(ActionButton("Ne, ponechat", () => dialog.Close(false)), ActionButton("Ano, smazat", () => dialog.Close(true), "#9B2830"))
        } };
        if (await dialog.ShowDialog<bool>(this))
        {
            try
            {
                if (preparing == m) buffering?.Cancel();
                if (downloads != null) await downloads.Remove(m);
                else movies.Remove(m);
                RenderCards();
            }
            catch { notice.Text = "Smazání se nezdařilo. Zavřete přehrávač a zkuste to znovu."; }
        }
    }

    void Configure()
    {
        catalog = config.Mock ? new Demo() : new Torznab(Torznab.Validate(config.Endpoint), config.Key, http);
    }

    void Resume() => downloads?.Resume(config);

    void Start(Film f)
    {
        if (broken) return;
        var existing = FindMovie(f);
        foreach (var old in movies) old.AutoPlay = false;
        buffering?.Cancel();
        var movie = existing ?? new Movie(f);
        if (existing == null)
        {
            movies.Insert(0, movie);
            if (!movie.Mock) movie.Work = downloads!.Run(movie, config);
        }
        movie.AutoPlay = !movie.Mock && !movie.Failed;
        ShowPage(true);
        if (movie.Ready) Play(movie);
    }

    async void Retry(Movie m)
    {
        if (config.Mock) { notice.Text = "Nejdřív vypněte ukázkový režim."; return; }
        try
        {
            m.Failed = false;
            m.Message = "Obnovuji stahování…";
            if (m.Work != null) await m.Work;
            await downloads!.Detach(m);
            if (m.Film.Source != "" && !File.Exists(Path.Combine(Settings.Root, m.Id + ".torrent")))
            {
                await downloads!.Remove(m);
                Start(m.Film);
                return;
            }
            m.Failed = false;
            m.Message = "";
            m.Work = downloads!.Run(m, config);
        }
        catch { m.Failed = true; m.Message = "Stahování se nepodařilo obnovit."; }
    }

    string lastState = "", lastSources = "";
    internal void Tick()
    {
        foreach (var m in movies.Where(x => x.Mock)) m.Percent = Math.Min(100, m.Percent + 10);
        var state = string.Join("|", movies.Select(m => $"{m.Id}:{m.SizeBytes}:{m.Percent}:{m.Message}:{m.Track != null}:{preparing == m}"));
        if (library && state != lastState)
        {
            RenderCards();
            if (preparing != null) notice.Text = "Připravuji přehrávání…";
        }
        lastState = state;
        var sources = string.Join("|", movies.Select(m =>
            $"{m.Id}:{m.Ready}:{m.Failed}:{m.Work != null}:{m.Track != null}:{m.ConnectedSeeds}:{m.SizeBytes}"));
        if (!library && lastSources != sources && results.Count != 0) RenderCards();
        lastSources = sources;
        var next = movies.FirstOrDefault(m => m.AutoPlay && (m.Ready || m.Track != null));
        if (next != null && !playing && !admin && !closing && OwnedWindows.Count == 0) Play(next);
    }

    async void Play(Movie movie)
    {
        if (movie.Mock) { notice.Text = "Ukázkový film nelze přehrát."; return; }
        if (playing) return;
        playing = true;
        movie.AutoPlay = false;
        MonoTorrent.Streaming.IHttpStream? stream = null;
        void Failure() => notice.Text = "Film se nepodařilo přehrát. Zkuste to po dokončení stahování.";
        try
        {
            var file = movie.Video ?? movie.Track!.FullPath;
            if (movie.Ready && config.Player == "System")
            {
                if (!Downloads.IsVideo(file) || !File.Exists(file)) throw new IOException();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
                return;
            }
            if (!movie.Ready)
            {
                preparing = movie;
                buffering = CancellationTokenSource.CreateLinkedTokenSource(movie.Cancel.Token);
                buffering.CancelAfter(TimeSpan.FromMinutes(2));
                stream = await movie.Manager!.StreamProvider!.CreateHttpStreamAsync(movie.Track!, buffering.Token);
                buffering.Token.ThrowIfCancellationRequested();
                preparing = null;
            }
            if (closing) return;
            watching = movie;
            if (library) RenderCards();
            using var process = System.Diagnostics.Process.Start(Cinema.Command(file, stream?.FullUri))
                ?? throw new IOException();
            vlc = process;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) Failure();
        }
        catch (OperationCanceledException) { notice.Text = "Film můžete pustit později."; }
        catch (System.ComponentModel.Win32Exception) { notice.Text = "VLC se nepodařilo spustit. Zkontrolujte instalaci."; }
        catch { Failure(); }
        finally
        {
            preparing = null;
            buffering?.Dispose();
            buffering = null;
            stream?.Dispose();
            vlc = null;
            watching = null;
            playing = false;
            if (library && !closing)
            {
                var message = notice.Text;
                RenderCards();
                if (message != "Připravuji přehrávání…") notice.Text = message;
            }
        }
    }
}
