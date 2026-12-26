using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Filmy;

internal static class PosterCatalog
{
    internal static string Normalize(string value) => string.Concat(value.Normalize(NormalizationForm.FormD)
        .Where(char.IsLetterOrDigit)).ToUpperInvariant();

    internal static string? SelectPoster(string title, string year, byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var name = Normalize(title);
        var rank = 0;
        string? localized = null;
        foreach (var item in doc.RootElement.GetProperty("metas").EnumerateArray())
        {
            rank++;
            if (year != "" && (!item.TryGetProperty("releaseInfo", out var date) || date.ToString() != year)) continue;
            if (!item.TryGetProperty("poster", out var image) || image.GetString() is not string url ||
                !Regex.IsMatch(url, @"\Ahttps://images\.metahub\.space/poster/small/tt[0-9]+/img\z")) continue;
            if (item.TryGetProperty("name", out var found) && Normalize(found.GetString() ?? "") == name)
                return url;
            // Cinemeta often returns an English title for the best Czech match.
            if (rank == 1 && year != "") localized = url;
        }
        return localized;
    }

    internal static async Task<byte[]?> Fetch(HttpClient http, string title, string year, CancellationToken token)
    {
        var query = "https://v3-cinemeta.strem.io/catalog/movie/top/search=" + Uri.EscapeDataString(title) + ".json";
        var json = await http.GetByteArrayAsync(query, token).ConfigureAwait(false);
        var url = SelectPoster(title, year, json);
        if (url == null) return null;
        return await http.GetByteArrayAsync(url, token).ConfigureAwait(false);
    }
}
