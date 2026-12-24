using System.Globalization;
using System.Text.RegularExpressions;

namespace Filmy;

internal static class Transfer
{
    static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];
    static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    public static string Size(long bytes)
    {
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1) { value /= 1024; unit++; }
        return $"{value.ToString("0.##", Czech)} {Units[unit]}";
    }

    public static long? ParseSize(string? text)
    {
        var match = Regex.Match(text ?? "", @"Ve[lľ]kos[tť]\s*:?\s*(\d+(?:[.,]\d+)?)\s*([KMGT]?)(?:i?B)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture, out var value))
            return null;
        int index = Array.IndexOf(Units, match.Groups[2].Value.ToUpperInvariant() + "B");
        double bytes = value * Math.Pow(1024, index);
        return bytes is >= 1 and < long.MaxValue ? (long)Math.Round(bytes) : null;
    }

    public static string Remaining(double seconds)
    {
        if (seconds < 60) return "méně než 1 min";
        long minutes = (long)Math.Ceiling(seconds / 60);
        if (minutes < 60) return $"{minutes} min";
        long hours = minutes / 60;
        if (hours < 24) return $"{hours} h" + (minutes % 60 == 0 ? "" : $" {minutes % 60} min");
        long days = hours / 24;
        var unit = days == 1 ? "den" : days <= 4 ? "dny" : "dní";
        return $"{days} {unit}" + (hours % 24 == 0 ? "" : $" {hours % 24} h");
    }

    public static string Status(double percent, long size, long speed, int seeds)
    {
        var eta = speed > 0 ? " • zbývá " + Remaining(size * (1 - percent / 100) / speed) : "";
        var state = speed == 0 && seeds == 0 ? "Hledám zdroje…" : "Stahuje se…";
        return $"{state} {Math.Floor(percent)} % • Připojení seedeři: {seeds}{eta}";
    }
}
