using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace Pinnwerk.App;

/// Die einzige Stelle, die ins Netz geht (ein Test prüft das): Titel und Vorschaubild einer
/// einzelnen Adresse, nur wenn man einen Link hinzufügt oder „Vorschau neu laden“ wählt.
/// Es werden keine Daten über dich mitgeschickt.
static class LinkPreview
{
    static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        AutomaticDecompression = DecompressionMethods.All,
        UseCookies = false,
    })
    { Timeout = TimeSpan.FromSeconds(15) };

    static LinkPreview()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Pinnwerk/1.0");
        Http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        Http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de-DE,de;q=0.9,en;q=0.5");
    }

    public sealed record Result(string Title, byte[]? Image, string ImageExtension);

    public static async Task<Result?> Fetch(string url, CancellationToken token = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        try
        {
            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if (!resp.IsSuccessStatusCode) return null;
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (type.StartsWith("image/"))
            {
                var img = await ReadLimited(resp, 5_000_000, token);
                return img is null ? null : new Result("", img, Ext(type));
            }
            if (!type.Contains("html")) return null;
            var bytes = await ReadLimited(resp, 600_000, token, cut: true);
            if (bytes is null) return null;
            var html = Encoding.UTF8.GetString(bytes);
            var tm = Regex.Match(html, @"<title[^>]*>([^<]{1,300})</title>", RegexOptions.IgnoreCase);
            var title = Meta(html, "og:title") ?? Meta(html, "twitter:title") ?? (tm.Success ? WebUtility.HtmlDecode(tm.Groups[1].Value).Trim() : "");
            var imageUrl = Meta(html, "og:image:secure_url") ?? Meta(html, "og:image") ?? Meta(html, "twitter:image");
            byte[]? image = null; var ext = ".jpg";
            if (imageUrl != null && Uri.TryCreate(resp.RequestMessage?.RequestUri ?? uri, imageUrl, out var imgUri) && imgUri.Scheme is "http" or "https")
            {
                using var ir = await Http.GetAsync(imgUri, HttpCompletionOption.ResponseHeadersRead, token);
                var it = ir.Content.Headers.ContentType?.MediaType ?? "";
                if (ir.IsSuccessStatusCode && it.StartsWith("image/") && !it.Contains("svg"))
                {
                    image = await ReadLimited(ir, 5_000_000, token);
                    ext = Ext(it);
                }
            }
            return new Result(Regex.Replace(title ?? "", @"\s+", " ").Trim(), image, ext);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    static string Ext(string type) => type switch { "image/png" => ".png", "image/gif" => ".gif", "image/webp" => ".webp", _ => ".jpg" };

    static async Task<byte[]?> ReadLimited(HttpResponseMessage resp, int limit, CancellationToken token, bool cut = false)
    {
        await using var s = await resp.Content.ReadAsStreamAsync(token);
        using var ms = new MemoryStream();
        var buf = new byte[16384];
        int n;
        while ((n = await s.ReadAsync(buf, token)) > 0)
        {
            ms.Write(buf, 0, n);
            if (ms.Length > limit) return cut ? ms.ToArray() : null;
        }
        return ms.ToArray();
    }

    static string? Meta(string html, string name)
    {
        foreach (Match m in Regex.Matches(html, @"<meta\s[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = m.Value;
            var key = Regex.Match(tag, @"(?:property|name)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            if (!key.Success || !key.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            var content = Regex.Match(tag, @"content\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
            if (content.Success && content.Groups[1].Value.Trim().Length > 0) return WebUtility.HtmlDecode(content.Groups[1].Value).Trim();
        }
        return null;
    }
}
