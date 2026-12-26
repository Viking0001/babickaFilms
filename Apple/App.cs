using Foundation;
using UIKit;
using WebKit;

namespace Filmy;

public class Settings
{
    internal static readonly NSUserDefaults Pref = NSUserDefaults.StandardUserDefaults;
    public string Destination => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public bool SeedAfterDownload => !Pref.BoolForKey("noSeed");
    public bool Mock => Pref.BoolForKey("demo");
    public int LimitKB => (int)Pref.IntForKey("limit");
    public static void Prepare(string path) => Directory.CreateDirectory(path);
}

public class MissingIndexerException : Exception { }

public sealed partial class SkTorrent
{
    string cookies = "";
    string agent = "";

    internal async Task LoadCookies(bool forget = false)
    {
        var store = WKWebsiteDataStore.DefaultDataStore.HttpCookieStore;
        cookies = "";
        foreach (var cookie in await store.GetAllCookiesAsync())
        {
            if (cookie.Domain.TrimStart('.') != Site.Host) continue;
            if (forget) await store.DeleteCookieAsync(cookie);
            else if (Site.AbsolutePath.StartsWith(cookie.Path, StringComparison.Ordinal))
                cookies += (cookies.Length == 0 ? "" : "; ") + cookie.Name + "=" + cookie.Value;
        }
        agent = Settings.Pref.StringForKey("agent") ?? "";
    }

    void Authorize(HttpRequestMessage request)
    {
        if (cookies.Length == 0) throw new MissingIndexerException();
        request.Headers.Add("Cookie", cookies);
        if (agent != "") request.Headers.Add("User-Agent", agent);
    }
}

[Preserve(AllMembers = true)]
[Register("AppDelegate")]
public class AppDelegate : UIApplicationDelegate
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
    public override UIWindow? Window { get; set; }
    public override bool FinishedLaunching(UIApplication application, NSDictionary? options)
    {
        Window = new UIWindow(UIScreen.MainScreen.Bounds) { RootViewController = new Library() };
        Window.MakeKeyAndVisible();
        return true;
    }
}
