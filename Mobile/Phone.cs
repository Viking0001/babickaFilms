using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Webkit;
using Android.Database;
using Uri = Android.Net.Uri;
using App = Android.App.Application;

namespace Filmy;

public sealed class Settings
{
    static Context Context => App.Context;
    static ISharedPreferences Prefs => Context.GetSharedPreferences("settings", FileCreationMode.Private)!;
    public static string Root => Context.FilesDir!.AbsolutePath;
    public string Destination => Context.GetExternalFilesDir(Android.OS.Environment.DirectoryMovies)?.AbsolutePath
        ?? Path.Combine(Root, "Movies");
    public bool SeedAfterDownload { get; set; } = Prefs.GetBoolean("seed", true);
    public bool Mock { get; set; } = Prefs.GetBoolean("demo", false);
    public int LimitKB { get; set; } = Prefs.GetInt("rate", 0);
    public string Endpoint { get; set; } = Prefs.GetString("endpoint", "")!;
    public string Key { get; set; } = Prefs.GetString("key", "")!;
    public string Agent { get; set; } = Prefs.GetString("agent", "")!;
    public void Save() => Prefs.Edit()!.PutBoolean("seed", SeedAfterDownload)!.PutBoolean("demo", Mock)!
        .PutInt("rate", LimitKB)!.PutString("endpoint", Endpoint)!.PutString("key", Key)!.PutString("agent", Agent)!.Apply();
    public static void Prepare(string path) => Directory.CreateDirectory(path);
}

public class MissingIndexerException : Exception { }

public sealed partial class SkTorrent
{
    public bool Connected => Phone.Config.Agent.Length > 0;
    void Authorize(HttpRequestMessage request)
    {
        var cookie = CookieManager.Instance!.GetCookie(request.RequestUri!.AbsoluteUri);
        if (string.IsNullOrEmpty(cookie)) throw new MissingIndexerException();
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("User-Agent", Phone.Config.Agent);
    }
}

internal static class Phone
{
    public static readonly Settings Config = new();
    public static readonly SkTorrent Site = new();
    public static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(35) };
    public static Downloads Library { get; private set; } = new(Settings.Root, Http, Site);
    static bool serviceRequested;
    public static List<Movie> Movies => Library.Items;
    public static bool Opened;
    public static System.IO.Stream? Stream;
    public static Movie? Streaming;
    public static void CloseStream()
    {
        Stream?.Dispose();
        Stream = null;
        Streaming = null;
    }
    public static void SyncService(Context context)
    {
        var needed = Streaming != null || Movies.Any(m => !m.Mock && !m.Failed &&
            (!m.Ready || (!Config.Mock && Config.SeedAfterDownload && (m.Manager != null || m.Work is { IsCompleted: false }))));
        if (needed == serviceRequested) return;
        var service = new Intent(context, typeof(Transfers));
        try
        {
            if (needed) context.StartForegroundService(service);
            else context.StopService(service);
            serviceRequested = needed;
        }
        catch (Java.Lang.IllegalStateException)
        {
            Android.Widget.Toast.MakeText(context, "Android nepovolil přenos na pozadí. Nechte aplikaci otevřenou.", Android.Widget.ToastLength.Long)?.Show();
        }
    }

    public static async Task StopTransfers()
    {
        serviceRequested = false;
        CloseStream();
        var library = Library;
        Opened = false;
        Library = new(Settings.Root, Http, Site);
        try { await library.Close(); }
        catch (Exception ex) { Android.Util.Log.Warn("Filmy", ex.GetType().Name); }
    }
}

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeDataSync)]
public sealed class Transfers : Service
{
    public override IBinder? OnBind(Intent? intent) => null;
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        const string channel = "transfers";
        var notifications = (NotificationManager)GetSystemService(NotificationService)!;
        notifications.CreateNotificationChannel(new NotificationChannel(channel, "Přenosy filmů", NotificationImportance.Low));
        var open = new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop);
        var notice = new Notification.Builder(this, channel).SetSmallIcon(Android.Resource.Drawable.StatSysDownload)!
            .SetContentTitle("Filmy")!.SetContentText("Stahování, přehrávání nebo sdílení filmů")!
            .SetContentIntent(PendingIntent.GetActivity(this, 0, open, PendingIntentFlags.Immutable))!.SetOngoing(true)!.Build();
        StartForeground(10, notice);
        return StartCommandResult.NotSticky;
    }
    public override void OnTaskRemoved(Intent? rootIntent) => FinishTransfers();
    public override void OnTimeout(int startId, ForegroundService fgType) => FinishTransfers();
    void FinishTransfers()
    {
        StopSelf();
        _ = Phone.StopTransfers();
    }
}

// VLC receives a temporary read grant for one video, never a directory.
[ContentProvider(new[] { Authority }, Exported = false, GrantUriPermissions = true)]
public sealed class VideoProvider : ContentProvider
{
    static readonly Lazy<Handler> Reader = new(() => {
        var thread = new HandlerThread("VLC");
        thread.Start();
        return new Handler(thread.Looper!);
    });

    sealed class VideoReader(System.IO.Stream stream) : ProxyFileDescriptorCallback
    {
        readonly long length = stream.Length;
        public override long OnGetSize() => length;
        public override int OnRead(long offset, int size, byte[]? data)
        {
            if (data == null) return 0;
            try
            {
                if (offset >= stream.Length) return 0;
                stream.Seek(offset, SeekOrigin.Begin);
                return stream.ReadAsync(data, 0, Math.Min(size, data.Length)).GetAwaiter().GetResult();
            }
            catch { throw new Android.Systems.ErrnoException("read", Android.Systems.OsConstants.Eio); }
        }
        public override void OnRelease() { }
    }
    public const string Authority = "cz.viking0001.babickafilms.video";
    public override bool OnCreate() => true;
    public override string GetType(Uri uri) => "video/*";
    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode)
    {
        if (mode == "r" && Phone.Streaming?.Id == uri.LastPathSegment && Phone.Stream is { } stream)
        {
            var storage = (Android.OS.Storage.StorageManager)Context!.GetSystemService(Android.Content.Context.StorageService)!;
            return storage.OpenProxyFileDescriptor(ParcelFileMode.ReadOnly, new VideoReader(stream), Reader.Value);
        }
        var file = Phone.Movies.FirstOrDefault(m => m.Ready && m.Id == uri.LastPathSegment)?.Video;
        if (mode != "r" || file == null || !Downloads.IsVideo(file)) throw new Java.IO.FileNotFoundException();
        return ParcelFileDescriptor.Open(new Java.IO.File(file), ParcelFileMode.ReadOnly);
    }
    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? args, string? order)
    {
        var selected = Phone.Movies.FirstOrDefault(m => m.Id == uri.LastPathSegment);
        var file = selected?.Video ?? selected?.Track?.FullPath;
        if (file == null) return null;
        var cols = projection ?? ["_display_name", "_size"];
        var cursor = new MatrixCursor(cols);
        var row = cursor.NewRow();
        foreach (var c in cols) row!.Add(c switch {
            "_display_name" => new Java.Lang.String(Path.GetFileName(file)),
            "_size" => Java.Lang.Long.ValueOf(selected?.Track?.Length ?? new FileInfo(file).Length), _ => null });
        return cursor;
    }
    public override Uri? Insert(Uri uri, ContentValues? values) => null;
    public override int Delete(Uri uri, string? selection, string[]? args) => 0;
    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? args) => 0;
}
