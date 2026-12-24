using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;
using LibVLCSharp.Shared;
using System.Text.RegularExpressions;

namespace Filmy;

public class Cinema : Window
{
    static Cinema()
    {
        // Debian a Mint instalují s VLC pouze verzovanou knihovnu.
        if (OperatingSystem.IsLinux())
            System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(Core).Assembly,
                (name, _, _) => name is "libvlc" or "libvlc.so" &&
                    System.Runtime.InteropServices.NativeLibrary.TryLoad("libvlc.so.5", out var handle)
                    ? handle : IntPtr.Zero);
    }

    readonly LibVLC vlc;
    readonly MediaPlayer player;
    readonly Media media;
    readonly StreamMediaInput? input;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    bool updating, closed;

    public static string? Subtitle(string video)
    {
        var folder = Path.GetDirectoryName(video)!;
        if (!Directory.Exists(folder)) return null;
        var stem = Path.GetFileNameWithoutExtension(video);
        var files = Directory.EnumerateFiles(folder).Where(p => Path.GetExtension(p).Equals(".srt", StringComparison.OrdinalIgnoreCase)).ToList();
        bool Czech(string path) => Regex.IsMatch(Path.GetFileName(path), @"(^|[ ._-])(cs|cz|cze|ces|czech|česky|české)([ ._-]|$)", RegexOptions.IgnoreCase);
        return files.OrderByDescending(p => Path.GetFileNameWithoutExtension(p).StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(Czech) ?? files.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).Equals(stem, StringComparison.OrdinalIgnoreCase))
            ?? (files.Count == 1 ? files[0] : null);
    }

    public Cinema(string title, string file, Stream? stream, Action failure)
    {
        Title = title; Width = 1000; Height = 680; MinWidth = 740; MinHeight = 440;
        Background = Brushes.Black;
        WindowState = WindowState.Maximized;
        Core.Initialize();
        vlc = new LibVLC("--no-video-title-show", "--sub-language=cs,ces,cze,cz", "--audio-language=cs,ces,cze,cz",
            "--freetype-rel-fontsize=12", "--no-sub-autodetect-file");
        player = new MediaPlayer(vlc);
        if (stream != null)
        {
            input = new StreamMediaInput(stream);
            media = new Media(vlc, input);
        }
        else media = new Media(vlc, file, FromType.FromPath);
        var subtitle = Subtitle(file);
        if (subtitle != null) media.AddOption(":sub-file=" + subtitle);
        var view = new VideoView { MediaPlayer = player };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        Button Add(string name, Action fn)
        {
            var b = new Button { Content = name, FontSize = 20, MinHeight = 52 };
            b.Click += (_, _) => fn();
            controls.Children.Add(b);
            return b;
        }
        Add("Zpět", Close);
        var pause = Add("Pauza", player.Pause);
        Add("Titulky", () => {
            var track = player.SpuDescription?.FirstOrDefault(t => t.Id >= 0);
            if (track != null) player.SetSpu(player.Spu < 0 ? track.Value.Id : -1);
        });
        Add("Celá obrazovka", () => WindowState = WindowState == WindowState.FullScreen ? WindowState.Maximized : WindowState.FullScreen);
        controls.Children.Add(new TextBlock { Text = "Zvuk", Foreground = Brushes.White, FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
        var volume = new Slider { Width = 112, Maximum = 100, Value = 85 };
        volume.ValueChanged += (_, _) => player.Volume = (int)volume.Value;
        controls.Children.Add(volume);
        var seek = new Slider { Maximum = 1000 };
        seek.ValueChanged += (_, _) => { if (!updating && player.IsSeekable) player.Position = (float)(seek.Value / 1000); };
        var bar = new StackPanel { Margin = new(12), Children = { seek, controls } };
        DockPanel.SetDock(bar, Dock.Bottom);
        Content = new DockPanel { Children = { bar, view } };
        timer.Tick += (_, _) => {
            updating = true;
            seek.Value = Math.Max(0, player.Position * 1000);
            updating = false;
            pause.Content = player.State == VLCState.Paused ? "Pustit" : "Pauza";
        };
        player.EncounteredError += (_, _) => Dispatcher.UIThread.Post(() => { if (!closed) { Close(); failure(); } });
        player.EndReached += (_, _) => Dispatcher.UIThread.Post(() => { if (!closed) Close(); });
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Opened += (_, _) => {
            if (!player.Play(media)) { Close(); failure(); return; }
            player.Volume = 85;
            timer.Start();
        };
        Closed += (_, _) => {
            closed = true;
            timer.Stop();
            view.MediaPlayer = null;
            stream?.Dispose();
            player.Stop();
            player.Dispose();
            media.Dispose();
            input?.Dispose();
            vlc.Dispose();
        };
    }
}
