using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Filmy;

public class Torznab(Uri endpoint, string key, HttpClient http) : ICatalog
{
    public static Uri Validate(string address)
    {
        var url = new Uri(address, UriKind.Absolute);
        if ((!url.IsLoopback || url.Scheme != "http") && url.Scheme != "https"
            || url.UserInfo != "" || url.Query != "" || url.Fragment != "")
            throw new ArgumentException();
        return url;
    }

    public async Task<List<Film>> Search(string query, CancellationToken token)
    {
        query = query.Trim();
        var url = new UriBuilder(endpoint) {
            Query = $"t=search&cat=2000&limit=50&apikey={Uri.EscapeDataString(key)}"
                + (query.Length == 0 ? "" : "&q=" + Uri.EscapeDataString(query))
                + (query.Length > 0 && endpoint.AbsolutePath.Contains("/results/torznab/", StringComparison.OrdinalIgnoreCase)
                    ? "&cache=false" : "")
        }.Uri;
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(4_000_000, token);
        using var data = await response.Content.ReadAsStreamAsync(token);
        return Parse(data, endpoint, query.Length == 0);
    }

    public static List<Film> Parse(Stream data, Uri endpoint, bool newestFirst = false)
    {
        using var reader = XmlReader.Create(data, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4_000_000 });
        var xml = XDocument.Load(reader);
        if (xml.Root?.Element("channel") == null || xml.Descendants("error").Any()) throw new InvalidDataException();
        List<Film> list = [];
        var items = xml.Descendants("item");
        if (newestFirst)
            items = items.OrderByDescending(item =>
                DateTimeOffset.TryParse(item.Element("pubDate")?.Value, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var date) ? date : DateTimeOffset.MinValue);
        foreach (var item in items)
        {
            var raw = item.Element("title")?.Value.Trim();
            var link = (string?)item.Element("enclosure")?.Attribute("url") ?? item.Element("link")?.Value;
            if (string.IsNullOrEmpty(raw) || string.IsNullOrWhiteSpace(link) ||
                !Uri.TryCreate(endpoint, link, out var url) || url.Scheme is not ("magnet" or "http" or "https")) continue;
            if (url.Scheme != "magnet" && url.GetLeftPart(UriPartial.Authority) != endpoint.GetLeftPart(UriPartial.Authority)) continue;
            var seeders = item.Elements().FirstOrDefault(e => e.Name.LocalName == "attr" &&
                string.Equals((string?)e.Attribute("name"), "seeders", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("value")?.Value ?? item.Element("seeders")?.Value;
            var size = item.Element("size")?.Value ?? item.Elements().FirstOrDefault(e =>
                e.Name.LocalName == "attr" && (string?)e.Attribute("name") == "size")?.Attribute("value")?.Value
                ?? item.Element("enclosure")?.Attribute("length")?.Value;
            list.Add(Describe(raw, url.AbsoluteUri, seeders) with {
                SizeBytes = long.TryParse(size, out var bytes) && bytes > 0 ? bytes : null
            });
        }
        return list.DistinctBy(x => x.Source).Take(50).ToList();
    }

    public static Film Describe(string raw, string source, string? seeders = null)
    {
        var title = Regex.Replace(raw, @"[._]+", " ");
        var year = Regex.Match(title, @"\b(?:19|20)\d{2}\b").Value;
        bool Has(string pattern) => Regex.IsMatch(title, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var quality = Has(@"\b(2160p|4k|uhd)\b") ? "4K" : Has(@"\b(1080[pi]|720p|hd)\b") ? "HD" : "";
        var language = Has(@"\b(cz|cs|cze)[ -]?(sub|tit)|české titulky") ? "České titulky" :
            Has(@"\b(cz|cs|cze)[ -]?dab|český dabing") ? "Český dabing" :
            Has(@"\b(cz|cze)\b") ? "Čeština" : "";
        var name = Regex.Split(title, @"\b((?:19|20)\d{2}|2160p|1080[pi]|720p|4k|uhd|hd|cz|cze|czdab|czsub|web|bluray|bdrip|dvdrip|x26[45])\b", RegexOptions.IgnoreCase)[0].Trim(' ', '-', '(', '[');
        return new(name.Length == 0 ? title : name, string.Join("   •   ", new[] {year, quality, language}.Where(s => s != "")), source,
            int.TryParse(seeders, out var count) && count >= 0 ? count : null);
    }
}
