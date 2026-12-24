using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Filmy;

public partial class Home : Window
{
    const string Blue = "#174EBD", Green = "#116840", Ink = "#142741", Muted = "#425978";
    readonly TextBox query = new() { Watermark = "Napište název filmu", FontSize = 24, MinHeight = 66,
        VerticalContentAlignment = VerticalAlignment.Center, CornerRadius = new(12), Padding = new(18, 8) };
    readonly StackPanel cards = new() { Spacing = 14 };
    readonly StackPanel main = new() { Spacing = 20 };
    readonly TextBlock notice = Label("", 20, Muted);
    readonly Button searchTab, libraryTab;
    readonly Grid searchRow;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(35) };
    readonly Downloads? downloads;
    readonly List<Movie> movies;
    readonly Jackett jackett = new();
    Settings config = new();
    bool closing, closed, playing, admin;
    Movie? preparing;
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
                downloads = new(Settings.Root, http);
                downloads.Open();
                movies = downloads.Items;
                Configure();
            }
            catch { broken = true; }
        }
        Title = "Filmy";
        Width = 1040; Height = 760; MinWidth = 740; MinHeight = 520;
        Background = Brush.Parse("#F2F5FB");
        FontSize = 22;
        searchRow = Pair(query, ActionButton("Hledat", () => _ = Search()));
        searchTab = ActionButton("Hledat film", () => ShowPage(false));
        libraryTab = ActionButton("Moje filmy", () => ShowPage(true));
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { searchTab, libraryTab } };
        var header = new Border { Background = Brush.Parse(Ink), Padding = new(32, 18),
            Child = Pair(Label("Filmy", 34, "#FFFFFF", true), tabs) };
        DockPanel.SetDock(header, Dock.Top);
        Content = new DockPanel { Children = { header, new ScrollViewer {
            Content = new Border { MaxWidth = 1120, Padding = new(32, 26), Child = main }
        } } };
        query.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = Search(); } };
        timer.Tick += (_, _) => Tick();
        KeyDown += (_, e) => {
            if (e.Key == Key.OemComma && e.KeyModifiers == KeyModifiers.Control && !admin) Manage();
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
            timer.Stop();
            request?.Cancel();
            buffering?.Cancel();
            IsEnabled = false;
            notice.Text = "Ukládám filmy…";
            try { if (downloads != null) await downloads.Close(); } catch { }
            try { await jackett.Stop(); } catch { }
            http.Dispose();
            closed = true;
            Dispatcher.UIThread.Post(Close);
        };
        Closed += (_, _) => timer.Stop();
        ShowPage(false);
    }

    static TextBlock Label(string text, double size = 22, string color = Ink, bool bold = false) =>
        new() { Text = text, FontSize = size, Foreground = Brush.Parse(color),
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? FontWeight.Bold : FontWeight.Normal };

    static Button ActionButton(string text, Action run, string color = Blue)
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
        searchTab.Background = Brush.Parse(mine ? Ink : Blue);
        libraryTab.Background = Brush.Parse(mine ? Blue : Ink);
        main.Children.Clear();
        main.Children.Add(Label(mine ? "Moje filmy" : "Na co se dnes podíváme?", 32, Ink, true));
        if (!mine) main.Children.Add(searchRow);
        main.Children.Add(notice);
        main.Children.Add(cards);
        RenderCards();
        if (!mine) query.Focus();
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
        try
        {
            if (!config.Mock && Jackett.Local(config.Endpoint)) await jackett.Start();
            current.Token.ThrowIfCancellationRequested();
            current.CancelAfter(TimeSpan.FromSeconds(45));
            var source = !config.Mock && config.Key.Length == 0 && Jackett.Automatic(new Uri(config.Endpoint))
                ? await Jackett.LocalCatalog(http, current.Token) : catalog;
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
            searchStatus = "Nejdřív připojte účet SKTorrentu. Po přihlášení se sem vraťte a stiskněte Enter.";
            if (!library) RenderCards();
        }
        catch
        {
            if (current != request || closing) return;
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
                    cards.Children.Add(ActionButton("Připojit SKTorrent", () => OpenJackett(notice)));
                    cards.Children.Add(Label("V Jackettu klikněte na Add Indexer, vyberte Sk-CzTorrent pro sktorrent.eu nebo SkTorrent.org a uložte přihlášení.", 20));
                }
                return;
            }
            if (browsing && catalog is Torznab)
                notice.Text = config.Endpoint.Contains("/indexers/sktorrent", StringComparison.OrdinalIgnoreCase)
                    ? "Nově přidané filmy ze SKTorrentu" : "Nově přidané filmy";
            if (!browsing && catalog is Torznab && results.Count > 0)
                notice.Text = $"Počet nalezených filmů: {results.Count}";
            foreach (var f in results) AddCard(f, null);
            if (results.Count == 0) cards.Children.Add(Label(browsing ? "Nové filmy teď nejsou k dispozici. Zkuste vyhledat film podle názvu." : "Zkuste zadat jiný název filmu."));
        }
    }

    void AddCard(Film film, Movie? movie)
    {
        var info = new StackPanel { Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children = { Label(film.Name, 25, Ink, true), Label(film.Details, 19, Muted) } };
        var actions = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (movie == null)
            actions.Children.Add(ActionButton("Stáhnout a pustit", () => Start(film)));
        else
        {
            if (!movie.Ready)
            {
                info.Children.Add(new ProgressBar { Value = movie.Percent, Height = 16, Foreground = Brush.Parse(Blue) });
                info.Children.Add(Label(Status(movie), 20));
            }
            if ((movie.Ready && preparing != movie) || (movie.Track != null && !movie.Failed && preparing != movie))
                actions.Children.Add(ActionButton("Přehrát", () => Play(movie), Green));
            if (movie.Failed)
                actions.Children.Add(ActionButton("Zkusit znovu", () => Retry(movie)));
            if (preparing == movie)
                actions.Children.Add(ActionButton("Pustit později", () => buffering?.Cancel()));
            var remove = ActionButton("Smazat", () => Confirm(movie), "#EBEFF6");
            remove.Foreground = Brush.Parse(Muted); remove.MinHeight = 44; remove.FontSize = 18;
            actions.Children.Add(remove);
        }
        cards.Children.Add(new Border { Background = Brushes.White, BorderBrush = Brush.Parse("#D9E1EF"),
            BorderThickness = new(1), CornerRadius = new(16), Padding = new(22, 18), Child = Pair(info, actions) });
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

    void Resume()
    {
        if (config.Mock) return;
        foreach (var m in movies.Where(m => !m.Mock && !m.Ready && m.Work == null))
            m.Work = downloads!.Run(m, config);
    }

    void Start(Film f)
    {
        if (broken) return;
        var existing = movies.FirstOrDefault(m => m.Film == f ||
            (!m.Mock && m.Film.Name == f.Name && m.Film.Details == f.Details && m.Film.Source == ""));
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

    string lastState = "";
    void Tick()
    {
        foreach (var m in movies.Where(x => x.Mock)) m.Percent = Math.Min(100, m.Percent + 10);
        var state = string.Join("|", movies.Select(m => $"{m.Id}:{m.Percent}:{m.Message}:{m.Track != null}:{preparing == m}"));
        if (library && state != lastState)
        {
            RenderCards();
            if (preparing != null) notice.Text = "Připravuji přehrávání…";
        }
        lastState = state;
        var next = movies.FirstOrDefault(m => m.AutoPlay && (m.Ready || m.Track != null));
        if (next != null && !playing && !admin && !closing && OwnedWindows.Count == 0) Play(next);
    }

    async void Play(Movie movie)
    {
        if (movie.Mock) { notice.Text = "Ukázkový film nelze přehrát."; return; }
        if (playing) return;
        playing = true;
        movie.AutoPlay = false;
        Stream? stream = null;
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
                stream = await movie.Manager!.StreamProvider!.CreateStreamAsync(movie.Track!, buffering.Token);
                buffering.Token.ThrowIfCancellationRequested();
                preparing = null;
            }
            if (!closing) await new Cinema(movie.Film.Name, file, stream, Failure).ShowDialog(this);
        }
        catch (OperationCanceledException) { notice.Text = "Film můžete pustit později."; }
        catch { Failure(); }
        finally
        {
            preparing = null;
            buffering?.Dispose();
            buffering = null;
            stream?.Dispose();
            playing = false;
        }
    }
}
