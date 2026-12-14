using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace API.Mcp;

/// <summary>
/// Alt text worked out from a widget's own data, so a chat model "sees" what
/// the app shows: the words drawn inside an SVG picture, an MP3's length.
/// </summary>
public static partial class WidgetAlt
{
    public static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [GeneratedRegex(@"<(text|title|desc)\b[^>]*>(.*?)</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SvgTextElement();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    /// <summary>The text an SVG data URL draws, in document order, or null.</summary>
    public static string? SvgText(string src, int max = 400)
    {
        if (!src.StartsWith("data:image/svg+xml", StringComparison.OrdinalIgnoreCase)) return null;
        string svg;
        try
        {
            var comma = src.IndexOf(',');
            if (comma < 0) return null;
            var meta = src[..comma];
            var payload = src[(comma + 1)..];
            svg = meta.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
                ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload))
                : Uri.UnescapeDataString(payload);
        }
        catch (FormatException) { return null; }

        var pieces = SvgTextElement().Matches(svg)
            .Select(m => WebUtility.HtmlDecode(Tag().Replace(m.Groups[2].Value, " ")))
            .Select(t => Regex.Replace(t, @"\s+", " ").Trim())
            .Where(t => t.Length > 0)
            .ToList();
        if (pieces.Count == 0) return null;
        var text = string.Join(" · ", pieces);
        return text.Length <= max ? text : text[..max] + "…";
    }

    // Bitrates (kbps) of MPEG audio layer III: MPEG-1, then MPEG-2/2.5.
    private static readonly int[] Mpeg1L3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] Mpeg2L3 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    /// <summary>An MP3 data URL's length in seconds, assuming a constant bitrate; null when unknown.</summary>
    public static double? Mp3Seconds(string src)
    {
        var comma = src.IndexOf(',');
        if (!src.StartsWith("data:audio/mpeg", StringComparison.OrdinalIgnoreCase) || comma < 0) return null;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(src[(comma + 1)..]); }
        catch (FormatException) { return null; }

        var i = 0;
        // Skip an ID3v2 tag: "ID3", version, flags, then a 4-byte syncsafe size.
        if (bytes.Length > 10 && bytes[0] == 'I' && bytes[1] == 'D' && bytes[2] == '3')
            i = 10 + (bytes[6] << 21 | bytes[7] << 14 | bytes[8] << 7 | bytes[9]);
        for (; i + 3 < bytes.Length; i++)
        {
            if (bytes[i] != 0xFF || (bytes[i + 1] & 0xE0) != 0xE0) continue;
            var version = (bytes[i + 1] >> 3) & 3; // 3 = MPEG-1
            var layer = (bytes[i + 1] >> 1) & 3;   // 1 = layer III
            var index = bytes[i + 2] >> 4;
            if (layer != 1 || version == 1 || index is 0 or 15) continue;
            var kbps = (version == 3 ? Mpeg1L3 : Mpeg2L3)[index];
            return (bytes.Length - i) * 8.0 / (kbps * 1000);
        }
        return null;
    }
}
