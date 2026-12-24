using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Filmy;

public class Home : Window
{
    const string Blue = "#174EBD", Green = "#116840", Ink = "#142741", Muted = "#425978";
    readonly TextBox query = new() { Watermark = "Napište název filmu", FontSize = 24, MinHeight = 66,
        VerticalContentAlignment = VerticalAlignment.Center, CornerRadius = new(12), Padding = new(18, 8) };
    readonly StackPanel cards = new() { Spacing = 14 };
    readonly StackPanel main = new() { Spacing = 20 };
    readonly TextBlock notice = Label("", 20, Muted);
    readonly Button searchTab, libraryTab;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly List<Movie> movies = [];
    ICatalog catalog = new Demo();
    List<Film> results = [];
    CancellationTokenSource? request;
    bool library;

    public Home()
    {
        Title = "Filmy";
        Width = 1040; Height = 760; MinWidth = 740; MinHeight = 520;
        Background = Brush.Parse("#F2F5FB");
        FontSize = 22;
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
        query.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Search(); };
        timer.Tick += (_, _) => Tick();
        Opened += (_, _) => { timer.Start(); _ = Search(); };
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
        if (!mine) main.Children.Add(Pair(query, ActionButton("Hledat", () => _ = Search())));
        main.Children.Add(notice);
        main.Children.Add(cards);
        RenderCards();
        if (!mine) query.Focus();
    }

    async Task Search()
    {
        request?.Cancel();
        var current = request = new();
        results.Clear(); cards.Children.Clear();
        notice.Text = "Hledám filmy…";
        try
        {
            var found = await catalog.Search(query.Text?.Trim() ?? "", current.Token);
            if (current.IsCancellationRequested) return;
            results = found;
            if (!library) RenderCards();
        }
        catch (Exception) when (current.IsCancellationRequested) { }
        catch { if (!library) notice.Text = "Filmy se nepodařilo najít. Zkontrolujte připojení nebo zavolejte vnukovi."; }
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
            foreach (var f in results) AddCard(f, null);
            if (results.Count == 0) cards.Children.Add(Label("Zkuste zadat jiný název filmu."));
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
            if (movie.Ready) actions.Children.Add(ActionButton("Přehrát", () => Play(movie), Green));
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
        if (await dialog.ShowDialog<bool>(this)) { movies.Remove(m); RenderCards(); }
    }

    void Start(Film f)
    {
        if (!movies.Any(m => m.Film == f)) movies.Insert(0, new(f));
        ShowPage(true);
    }

    void Tick()
    {
        if (!movies.Any(m => !m.Ready)) return;
        foreach (var m in movies) m.Percent = Math.Min(100, m.Percent + 10);
        if (library) RenderCards();
    }

    void Play(Movie movie) => notice.Text = "Ukázkový film nelze přehrát.";
}
