using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Filmy;

internal static class Cinema
{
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

    internal static ProcessStartInfo Command(string file, string? streamUrl)
    {
        var exe = OperatingSystem.IsMacOS() ? "/Applications/VLC.app/Contents/MacOS/VLC" : "vlc";
        if (OperatingSystem.IsWindows())
        {
            exe = Path.Combine(AppContext.BaseDirectory, "VLC", "vlc.exe");
            if (!File.Exists(exe))
                exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC", "vlc.exe");
        }
        var start = new ProcessStartInfo(exe) {
            UseShellExecute = false,
            ArgumentList = { "--no-one-instance", "--play-and-exit", "--no-repeat", "--no-loop", "--fullscreen",
                "--audio-language=cs,ces,cze,cz", "--sub-language=cs,ces,cze,cz" }
        };
        if (Subtitle(file) is { } subtitle) start.ArgumentList.Add("--sub-file=" + subtitle);
        start.ArgumentList.Add(streamUrl ?? new Uri(Path.GetFullPath(file)).AbsoluteUri);
        return start;
    }
}
