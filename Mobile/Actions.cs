using Android.App;
using Android.Content;
using Bitmap = Android.Graphics.Bitmap;
using BitmapFactory = Android.Graphics.BitmapFactory;

using Android.Views;
using Android.Webkit;
using Android.Widget;
using System.Text.RegularExpressions;
using static Filmy.Phone;
using Uri = Android.Net.Uri;

namespace Filmy;

public sealed partial class MainActivity
{
    readonly Dictionary<string, Task<Bitmap?>> posters = new();
    readonly SemaphoreSlim slots = new(3);
    readonly HttpClient images = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 2_000_000 };
    CancellationTokenSource? buffering;
    Movie? preparing;
    bool dialogOpen;
    void Tell(string text) => Toast.MakeText(this, text, ToastLength.Long)?.Show();

    async Task Poster(ImageView target, Film f)
    {
        var title = f.Name.Split(" / ", 2)[0].Trim();
        if (title.Length is 0 or > 160 || title.Contains("://")) return;
        var year = Regex.Match(f.Details, @"\b(?:19|20)\d{2}\b").Value;
        var key = title + "|" + year;
        if (!posters.TryGetValue(key, out var task))
        {
            if (posters.Count >= 90) posters.Remove(posters.Keys.First());
            posters[key] = task = Fetch();
        }
        var bitmap = await task;
        if (bitmap == null || life.IsCancellationRequested) return;
        target.SetScaleType(ImageView.ScaleType.CenterCrop);
        target.SetImageBitmap(bitmap);

        async Task<Bitmap?> Fetch()
        {
            try
            {
                await slots.WaitAsync(life.Token);
                try
                {
                    var bytes = await PosterCatalog.Fetch(images, title, year, life.Token);
                    if (bytes != null) return await BitmapFactory.DecodeByteArrayAsync(bytes, 0, bytes.Length);
                }
                finally { slots.Release(); }
            }
            catch (Exception) { /* Artwork is optional. */ }
            return null;
        }
    }

    sealed class Callback(Action<string?> action) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => action(value?.ToString());
    }
    sealed class LoginClient(Action<string> done) : WebViewClient
    {
        static bool Allowed(string? s) => System.Uri.TryCreate(s, UriKind.Absolute, out var u) &&
            u.Scheme == "https" && u.Host == "sktorrent.eu" && u.IsDefaultPort;
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
            => !Allowed(request?.Url?.ToString());
        public override void OnPageFinished(WebView? view, string? url)
        {
            if (view == null || !Allowed(url)) return;
            view.EvaluateJavascript("!!document.querySelector(\"a[href^='usercp.php']\")", new Callback(answer => {
                if (answer == "true" && Allowed(view.Url)) done(view.Settings.UserAgentString!);
            }));
        }
    }
    void Login()
    {
        var web = new WebView(this);
        web.Settings.JavaScriptEnabled = true;
        web.Settings.DomStorageEnabled = true;
        web.Settings.AllowFileAccess = false;
        web.Settings.AllowContentAccess = false;
        web.Settings.UseWideViewPort = true;
        web.Settings.LoadWithOverviewMode = true;
        web.Settings.BuiltInZoomControls = true;
        web.Settings.DisplayZoomControls = false;
        var dialog = new Dialog(this, Android.Resource.Style.ThemeMaterialLightNoActionBar);
        dialog.SetContentView(web);
        dialogOpen = true;
        dialog.DismissEvent += (_, _) => { dialogOpen = false; web.StopLoading(); web.Destroy(); };
        web.SetWebViewClient(new LoginClient(agent => {
            if (!dialog.IsShowing) return;
            CookieManager.Instance!.Flush();
            Config.Agent = agent;
            Config.Save();
            dialog.Dismiss();
            _ = Search();
        }));
        dialog.Show();
        web.LoadUrl("https://sktorrent.eu/torrent/login.php");
    }

    void Manage()
    {
        var panel = Box(false, 18);
        CheckBox Check(string text, bool value)
        {
            var c = new CheckBox(this) { Text = text, Checked = value, TextSize = 16 };
            panel.AddView(c);
            return c;
        }
        EditText Field(string text, string value)
        {
            panel.AddView(Text(text, 14, Muted));
            var field = new EditText(this) { Text = value, TextSize = 16 };
            field.SetSingleLine(true);
            panel.AddView(field);
            return field;
        }
        var seed = Check("Sdílet filmy po stažení", Config.SeedAfterDownload);
        panel.AddView(Text("Přenosy mohou využívat mobilní data. Stažené části se sdílejí i při stahování.", 14));
        var demo = Check("Ukázkový režim", Config.Mock);
        var rate = Field("Limit v KiB/s (0 bez omezení)", Config.LimitKB.ToString());
        rate.InputType = Android.Text.InputTypes.ClassNumber;
        var url = Field("Volitelná adresa Torznab (HTTPS)", Config.Endpoint);
        var key = Field("Klíč API pro Torznab", Config.Key);
        key.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationPassword;
        panel.AddView(Text("Pro SKTorrent ponechte adresu a klíč prázdné. Filmy se ukládají do úložiště aplikace.", 14));
        var reset = Check("Odhlásit ze SKTorrentu", false);
        var wrap = new ScrollView(this);
        wrap.AddView(panel);
        var dialog = new AlertDialog.Builder(this)!.SetTitle("Nastavení")!.SetView(wrap)!
            .SetNegativeButton("Zrušit", (_, _) => { })!.SetPositiveButton("Uložit", (_, _) => {
                var endpoint = url.Text!.Trim();
                try
                {
                    if (endpoint != "" && (Torznab.Validate(endpoint).Scheme != "https" || string.IsNullOrWhiteSpace(key.Text)))
                        throw new ArgumentException();
                    if (!int.TryParse(rate.Text, out int limit) || limit is < 0 or > 2000000) throw new ArgumentException();
                    Config.LimitKB = limit;
                }
                catch { Tell("Zkontrolujte limit, adresu API a klíč."); return; }
                Config.SeedAfterDownload = seed.Checked;
                Config.Mock = demo.Checked;
                Config.Endpoint = endpoint;
                Config.Key = endpoint == "" ? "" : key.Text!.Trim();
                if (reset.Checked) { Config.Agent = ""; CookieManager.Instance!.RemoveAllCookies(null); }
                Config.Save();
                Movies.RemoveAll(m => m.Mock);
                Library.Resume(Config);
                SyncService(this);
                Page(false);
                _ = Search();
            })!.Create()!;
        dialogOpen = true;
        dialog.DismissEvent += (_, _) => dialogOpen = false;
        dialog.Show();
    }

    async Task Poll()
    {
        try
        {
            while (true)
            {
                await Task.Delay(1000, life.Token);
                if (!visible || dialogOpen) continue;
                foreach (var m in Movies.Where(m => m.Mock)) m.Percent = Math.Min(100, m.Percent + 10);
                var state = string.Join("|", Movies.Select(m => $"{m.Id}:{m.Ready}:{m.Failed}:{m.ConnectedSeeds}:{m.Track != null}:{(mine ? m.Message : "")}:{(mine ? (int)m.Percent : 0)}"));
                SyncService(this);
                if (last != state) { last = state; Render(); }
                var play = Movies.FirstOrDefault(m => m.AutoPlay && (m.Ready || m.Track != null));
                if (play != null && preparing == null && Streaming == null) Play(play);
            }
        }
        catch (OperationCanceledException) { }
    }

    void Start(Film f)
    {
        if (Match(f) != null) { Page(true); return; }
        foreach (var m in Movies) m.AutoPlay = false;
        var movie = new Movie(f);
        Movies.Insert(0, movie);
        if (!movie.Mock)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
                CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Android.Content.PM.Permission.Granted)
                RequestPermissions([Android.Manifest.Permission.PostNotifications], 1);
            SyncService(this);
            movie.Work = Library.Run(movie, Config);
            movie.AutoPlay = !movie.Failed;
        }
        Page(true);
    }

    async void Retry(Movie m)
    {
        if (Config.Mock) { Tell("Vypněte ukázkový režim."); return; }
        try
        {
            m.Failed = false;
            if (m.Work != null) await m.Work;
            await Library.Detach(m);
            if (!File.Exists(Path.Combine(Settings.Root, m.Id + ".torrent")))
            {
                if (m.Film.Source == "") { m.Failed = true; Tell("Vyhledejte film znovu."); return; }
                await Library.Remove(m);
                Start(m.Film);
                return;
            }
            m.Message = "";
            SyncService(this);
            m.Work = Library.Run(m, Config);
            Page(true);
        }
        catch { m.Failed = true; Tell("Přenos se nepodařilo obnovit."); }
    }

    void Remove(Movie? m)
    {
        if (m == null) return;
        new AlertDialog.Builder(this)!.SetTitle("Smazat film?")!.SetMessage(m.Film.Name)!
            .SetNegativeButton("Zrušit", (_, _) => { })!.SetPositiveButton("Smazat", async (_, _) => {
                try { await Library.Remove(m); Render(); SyncService(this); }
                catch { Tell("Film se nepodařilo smazat."); }
            })!.Show();
    }

    async void Play(Movie m)
    {
        m.AutoPlay = false;
        if (m.Mock) { Tell("Ukázkový film nelze přehrát."); return; }
        if (preparing != null) return;
        try
        {
            CloseStream();
            var uri = Uri.Parse($"content://{VideoProvider.Authority}/{m.Id}")!;
            if (!m.Ready)
            {
                preparing = m;
                using var wait = buffering = CancellationTokenSource.CreateLinkedTokenSource(life.Token, m.Cancel.Token);
                wait.CancelAfter(TimeSpan.FromMinutes(2));
                Render();
                Phone.Stream = await m.Manager!.StreamProvider!.CreateStreamAsync(m.Track!, wait.Token);
                wait.Token.ThrowIfCancellationRequested();
            }
            if (!visible) { CloseStream(); return; }
            Streaming = m;
            SyncService(this);
            var view = new Intent(Intent.ActionView);
            view.SetPackage("org.videolan.vlc");
            view.SetDataAndType(uri, "video/*");
            view.AddFlags(ActivityFlags.GrantReadUriPermission);
            view.PutExtra("title", m.Film.Name);
            StartActivityForResult(view, 10);
        }
        catch (ActivityNotFoundException)
        {
            CloseStream();
            new AlertDialog.Builder(this)!.SetTitle("Chybí VLC pro Android")!.SetMessage("Pro přehrávání nainstalujte VLC.")!
                .SetPositiveButton("Google Play", (_, _) => {
                    try { StartActivity(new Intent(Intent.ActionView, Uri.Parse("https://play.google.com/store/apps/details?id=org.videolan.vlc"))); }
                    catch (ActivityNotFoundException) { Tell("Vyhledejte VLC v Google Play."); }
                })!.SetNegativeButton("Zavřít", (_, _) => { })!.Show();
        }
        catch (OperationCanceledException) { CloseStream(); Tell("Film můžete pustit později."); }
        catch (Exception error) { Android.Util.Log.Warn("Filmy", error.GetType().Name); CloseStream(); Tell("Přehrávání se nezdařilo. Zkuste to po stažení."); }
        finally { preparing = null; buffering = null; if (visible) { Render(); SyncService(this); } }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == 10) { CloseStream(); Render(); }
    }
}
