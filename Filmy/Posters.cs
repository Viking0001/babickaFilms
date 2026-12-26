using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Filmy;

internal sealed class Posters : IDisposable
{
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 2_000_000 };
    readonly SemaphoreSlim slots = new(3);
    readonly CancellationTokenSource lifetime = new();
    readonly Dictionary<(string, string), Task<Bitmap?>> cache = new();
    readonly Queue<(string, string)> order = new();

    // Called on the UI thread. Cards for different releases share one request.
    public Task<Bitmap?> Get(Film film)
    {
        var title = film.Name.Split(" / ", 2)[0].Trim();
        if (title.Length is 0 or > 160 || title.Contains("://")) return Task.FromResult<Bitmap?>(null);
        var year = Regex.Match(film.Details, @"\b(?:19|20)\d{2}\b").Value;
        var key = (PosterCatalog.Normalize(title), year);
        if (cache.TryGetValue(key, out var existing)) return existing;
        if (cache.Count >= 120) cache.Remove(order.Dequeue());
        order.Enqueue(key);
        return cache[key] = Load(title, year, lifetime.Token);
    }

    async Task<Bitmap?> Load(string title, string year, CancellationToken token)
    {
        try
        {
            await slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var bytes = await PosterCatalog.Fetch(http, title, year, token).ConfigureAwait(false);
                if (bytes == null) return null;
                using var input = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(input, 180);
            }
            finally { slots.Release(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A missing or unreadable poster must not interrupt the movie list.
            return null;
        }
    }

    static readonly Geometry FilmStrip = Geometry.Parse(
        "M2,2 H38 V32 H2 Z M8,7 H32 V27 H8 Z M17,11 L26,17 L17,23 Z " +
        "M4,5 h2 v4 h-2 Z M4,12 h2 v4 h-2 Z M4,19 h2 v4 h-2 Z M4,26 h2 v4 h-2 Z " +
        "M34,5 h2 v4 h-2 Z M34,12 h2 v4 h-2 Z M34,19 h2 v4 h-2 Z M34,26 h2 v4 h-2 Z");

    internal Control WithPoster(Film film, Control info, bool dim = false)
    {
        if (film.Source.StartsWith("demo:")) return info;
        var placeholder = new PathIcon {
            Data = FilmStrip, Width = 42, Height = 35, Foreground = Brush.Parse("#E2EEFF"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var cover = new Border {
            Opacity = dim ? 0.6 : 1, Width = 88, Height = 132, CornerRadius = new(8), ClipToBounds = true,
            Background = new LinearGradientBrush {
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#47648C"), 0), new GradientStop(Color.Parse("#142741"), 1) }
            }, VerticalAlignment = VerticalAlignment.Center,
            Margin = new(0, 0, 18, 0), Child = placeholder
        };
        var row = new Grid { ColumnDefinitions = new("Auto,*") };
        Grid.SetColumn(info, 1);
        row.Children.Add(cover);
        row.Children.Add(info);
        cover.EffectiveViewportChanged += LoadVisible;
        async void LoadVisible(object? sender, EffectiveViewportChangedEventArgs e)
        {
            if (!e.EffectiveViewport.Intersects(new Rect(cover.Bounds.Size))) return;
            cover.EffectiveViewportChanged -= LoadVisible;
            var bitmap = await Get(film);
            if (lifetime.IsCancellationRequested) return;
            if (bitmap != null) cover.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        return row;
    }

    public void Dispose()
    {
        lifetime.Cancel();
        http.Dispose();
        foreach (var task in cache.Values)
            if (task.IsCompletedSuccessfully) task.Result?.Dispose();
        cache.Clear();
        lifetime.Dispose();
    }
}
