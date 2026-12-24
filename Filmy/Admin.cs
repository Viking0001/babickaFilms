using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using System.Diagnostics;

namespace Filmy;

public partial class Home
{
    async void OpenJackett(TextBlock info)
    {
        try
        {
            await jackett.Start();
            Process.Start(new ProcessStartInfo(Jackett.Address) { UseShellExecute = true });
        }
        catch { info.Text = "Jackett se nepodařilo spustit. Zkontrolujte instalaci."; }
    }

    async void Manage()
    {
        if (admin || login != null || closing) return;
        admin = true;
        var dialog = new Window { Title = "Nastavení správce", Icon = this.Icon, Width = 710, Height = 720,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new(24), Spacing = 10 };
        var info = Label("", 18, "#92232A");
        TextBox Input(string caption, string value)
        {
            panel.Children.Add(Label(caption, 18));
            var field = new TextBox { Text = value, FontSize = 18 };
            panel.Children.Add(field);
            return field;
        }
        var mock = new CheckBox { Content = "Ukázkový režim", IsChecked = config.Mock, FontSize = 20 };
        panel.Children.Add(mock);
        var endpoint = Input("Celá adresa Torznab API", config.Endpoint);
        var key = Input("Klíč API (pro místní SKTorrent nechte prázdný)", config.Key);
        key.PasswordChar = '●';
        var folder = Input("Složka pro nové filmy", config.Destination);
        var rate = Input("Nejvyšší rychlost v KiB/s (0 bez omezení)", config.LimitKB.ToString());
        var seed = new CheckBox { Content = "Sdílet filmy po stažení (seedovat)", IsChecked = config.SeedAfterDownload, FontSize = 18 };
        panel.Children.Add(seed);
        panel.Children.Add(Label("Sdílení se obnoví i po restartu. Při stahování se mohou části filmu sdílet vždy.", 16, Muted));
        var external = new CheckBox { Content = "Hotové filmy otevírat v systémovém přehrávači", IsChecked = config.Player == "System", FontSize = 18 };
        panel.Children.Add(external);
        panel.Children.Add(ActionButton("Otevřít místní Jackett", () => OpenJackett(info)));
        if (sk.Connected)
            panel.Children.Add(ActionButton("Zapomenout přihlášení na sktorrent.eu", () => {
                try { sk.Forget(); dialog.Close(true); }
                catch { info.Text = "Přihlášení se nepodařilo odstranit."; }
            }, Muted));
        panel.Children.Add(info);
        panel.Children.Add(Pair(ActionButton("Zrušit", dialog.Close, Muted), ActionButton("Uložit", () => {
            try
            {
                var demo = mock.IsChecked == true;
                var url = Torznab.Validate(endpoint.Text!.Trim());
                if (!demo && !Jackett.Automatic(url) && string.IsNullOrWhiteSpace(key.Text) || !Path.IsPathFullyQualified(folder.Text!) ||
                    !int.TryParse(rate.Text, out int limit) || limit is < 0 or > 2000000) throw new ArgumentException();
                Directory.CreateDirectory(folder.Text!);
                var updated = new Settings { Endpoint = url.AbsoluteUri, Folder = folder.Text!, Key = key.Text!.Trim(),
                    Mock = demo, SeedAfterDownload = seed.IsChecked == true, Player = external.IsChecked == true ? "System" : "VLC", LimitKB = limit };
                updated.Save();
                config = updated;
                dialog.Close(true);
            }
            catch { info.Text = "Zkontrolujte adresu, klíč, složku a rychlost. Vzdálená adresa vyžaduje HTTPS."; }
        }, Green)));
        dialog.Content = new ScrollViewer { Content = panel };
        var saved = await dialog.ShowDialog<bool>(this);
        admin = false;
        if (!saved) return;
        if (broken) { notice.Text = "Spusťte prosím Filmy znovu."; return; }
        request?.Cancel();
        Configure();
        results.Clear();
        movies.RemoveAll(m => m.Mock);
        ShowPage(false);
        Resume();
        await Search();
    }
}
