using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace API.Mcp;

/// <summary>
/// The ```plot text form of a functionPlot node, both ways: a C# port of the
/// frontend's src/utils/plotSpec.ts (parsePlotSpec / plotSpecToText), so a
/// chat model reads and writes plots exactly as Claude does inside the app.
/// The attrs use the frontend's names (functions, labels, points, vectors...).
/// </summary>
public static partial class PlotSpec
{
    private const int MaxFunctions = 5, MaxMarks = 12, MaxParams = 4, MaxVectors = 6, MaxArcs = 3, MaxPolygons = 6;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- attrs -> text ----

    public static string ToText(JsonElement attrs)
    {
        var lines = new List<string>();
        if (Str(attrs, "title") is { Length: > 0 } title) lines.Add($"title: {title}");

        var labels = Arr(attrs, "labels").Select(l => l.ValueKind == JsonValueKind.String ? l.GetString() : null).ToList();
        var i = 0;
        foreach (var fn in Arr(attrs, "functions"))
        {
            lines.Add($"y = {fn.GetString()}{Quote(i < labels.Count ? labels[i] : null)}");
            i++;
        }
        foreach (var v in Arr(attrs, "vectors"))
        {
            var fromZ = Str(v, "fromZ") is { } fz ? $", {fz}" : "";
            var from = Str(v, "fromX") is { } fx && Str(v, "fromY") is { } fy ? $" from {fx}, {fy}{fromZ}" : "";
            var z = Str(v, "z") is { } vz ? $", {vz}" : "";
            var kind = v.TryGetProperty("dashed", out var d) && d.ValueKind == JsonValueKind.True ? "segment" : "vector";
            lines.Add($"{kind}: {Str(v, "x")}, {Str(v, "y")}{z}{from}{Quote(Str(v, "label"))}");
        }
        foreach (var a in Arr(attrs, "arcs"))
        {
            var at = Num(a, "atX") is { } ax && Num(a, "atY") is { } ay ? $" at {Fmt(ax)}, {Fmt(ay)}" : "";
            lines.Add($"arc: {Str(a, "from")}, {Str(a, "to")}{at}{Quote(Str(a, "label"))}");
        }
        foreach (var p in Arr(attrs, "polygons"))
            lines.Add("polygon: " + string.Join("; ", Arr(p, "points").Select(c => string.Join(", ", c.EnumerateArray().Select(n => Fmt(n.GetDouble()))))) + Quote(Str(p, "label")));
        if (Pair(attrs, "view") is { } view) lines.Add($"view: {Fmt(view.A)}, {Fmt(view.B)}");
        foreach (var p in Arr(attrs, "points"))
        {
            var z = Num(p, "z") is { } pz ? $", {Fmt(pz)}" : "";
            lines.Add($"point: {Fmt(Num(p, "x") ?? 0)}, {Fmt(Num(p, "y") ?? 0)}{z}{Quote(Str(p, "label"))}");
        }
        foreach (var l in Arr(attrs, "lines"))
            lines.Add($"{(Str(l, "axis") == "x" ? "vline" : "hline")}: {Fmt(Num(l, "at") ?? 0)}{Quote(Str(l, "label"))}");
        foreach (var p in Arr(attrs, "params"))
        {
            var marks = Arr(p, "marks").Select(m => Fmt(m.GetDouble())).ToList();
            lines.Add($"slider: {Str(p, "name")} = {Fmt(Num(p, "value") ?? 0)}, {Fmt(Num(p, "min") ?? 0)}..{Fmt(Num(p, "max") ?? 0)}"
                + (marks.Count > 0 ? " marks " + string.Join(", ", marks) : "") + Quote(Str(p, "label")));
        }
        if (Pair(attrs, "xDomain") is { } xd) lines.Add($"x: {Fmt(xd.A)}, {Fmt(xd.B)}");
        if (Pair(attrs, "yDomain") is { } yd) lines.Add($"y: {Fmt(yd.A)}, {Fmt(yd.B)}");
        if (attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("tangent", out var t) && t.ValueKind == JsonValueKind.True) lines.Add("tangent");
        if (Pair(attrs, "area") is { } area) lines.Add($"area: {Fmt(area.A)}, {Fmt(area.B)}");
        return string.Join("\n", lines);
    }

    /// <summary>A number as a person writes it: pi multiples as "-2pi" or "pi/2".</summary>
    public static string Fmt(double n)
    {
        foreach (var d in new[] { 1, 2, 3, 4, 6 })
        {
            var k = n * d / Math.PI;
            if (Math.Abs(k - Math.Round(k)) < 1e-9 && Math.Round(k) != 0)
            {
                var c = (int)Math.Round(k);
                var head = c == 1 ? "" : c == -1 ? "-" : c.ToString(Inv);
                return $"{head}pi{(d == 1 ? "" : $"/{d}")}";
            }
        }
        // JS Math.round: halves go up.
        return (Math.Floor(n * 1e6 + 0.5) / 1e6).ToString("R", Inv);
    }

    private static string Quote(string? label) => string.IsNullOrEmpty(label) ? "" : $" \"{label}\"";

    // ---- text -> attrs ----

    /// <summary>Reads a ```plot block's body; null when it has nothing to draw.</summary>
    public static JsonObject? Parse(string text)
    {
        var spec = new JsonObject { ["functions"] = new JsonArray() };
        var labels = new Dictionary<int, string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || ApplySetting(spec, line)) continue;
            AddFunction(spec, line, labels);
        }
        var functions = spec["functions"]!.AsArray();
        var hasContent = functions.Count > 0 || spec["vectors"] is JsonArray { Count: > 0 } || spec["polygons"] is JsonArray { Count: > 0 };
        if (!hasContent) return null;
        if (labels.Count > 0)
            spec["labels"] = new JsonArray([.. Enumerable.Range(0, functions.Count).Select(i => (JsonNode)JsonValue.Create(labels.GetValueOrDefault(i, ""))!)]);
        return spec;
    }

    [GeneratedRegex(@"\s*[""“]([^""”]*)[""”]\s*$")] private static partial Regex QuotedLabel();
    [GeneratedRegex(@"^([+-]?(?:\d+(?:\.\d+)?|\.\d+)?)\s*\*?\s*(pi|π)?\s*(?:/\s*(\d+(?:\.\d+)?))?$", RegexOptions.IgnoreCase)] private static partial Regex NumberRe();
    [GeneratedRegex(@"^(slider|param|parameter|parámetro|parametro|deslizador)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex SliderSetting();
    [GeneratedRegex(@"^([a-zA-Z][a-zA-Z0-9]*)\s*=\s*([^,]+),\s*(.+)$")] private static partial Regex SliderBody();
    [GeneratedRegex(@"\s+(?:marks|marcas)\s+", RegexOptions.IgnoreCase)] private static partial Regex SliderMarks();
    [GeneratedRegex(@"^(x|y|area|área)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex RangeSetting();
    [GeneratedRegex(@"^(point|punto|vline|hline)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex MarkSetting();
    [GeneratedRegex(@"^(title|título|titulo)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex TitleSetting();
    [GeneratedRegex(@"^(tangent|tangente)$", RegexOptions.IgnoreCase)] private static partial Regex Tangent();
    [GeneratedRegex(@"^(vector|vec|segment|segmento)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex VectorSetting();
    [GeneratedRegex(@"\s+(?:from|desde)\s+", RegexOptions.IgnoreCase)] private static partial Regex VectorFrom();
    [GeneratedRegex(@"^(polygon|polígono|poligono|face)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex PolygonSetting();
    [GeneratedRegex(@"^(arc|arco|angle|ángulo|angulo)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex ArcSetting();
    [GeneratedRegex(@"\s+(?:at|en)\s+", RegexOptions.IgnoreCase)] private static partial Regex ArcAt();
    [GeneratedRegex(@"^(view|vista|camera|cámara)\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex ViewSetting();
    [GeneratedRegex(@"^(?:y|[a-zA-Z]\s*\(\s*x\s*\))\s*[:=]\s*")] private static partial Regex FunctionPrefix();
    [GeneratedRegex(@"\s*(?:,|\.\.|\bto\b|\ba\b)\s*", RegexOptions.IgnoreCase)] private static partial Regex PairSeparator();

    private static readonly HashSet<string> Reserved = ["x", "n", "e", "pi", "sin", "cos", "tan", "asin", "acos", "atan", "sinh", "cosh", "tanh",
        "sqrt", "log", "ln", "exp", "abs", "floor", "ceil", "min", "max", "sen", "tg", "arcsin", "arccos", "arctan", "arcsen", "arctg"];

    private static (string Body, string Label) SplitLabel(string line)
    {
        var m = QuotedLabel().Match(line);
        return m.Success ? (line[..m.Index].Trim(), m.Groups[1].Value.Trim()) : (line, "");
    }

    public static double? ParseNumber(string text)
    {
        var t = text.Trim();
        if (t.StartsWith('−') || t.StartsWith('–')) t = "-" + t[1..];
        var m = NumberRe().Match(t);
        if (!m.Success) return null;
        var coef = m.Groups[1].Value;
        var pi = m.Groups[2].Success;
        var bareSign = coef is "" or "+" or "-";
        if (bareSign && !pi) return null;
        var coefficient = coef == "-" ? -1 : bareSign ? 1 : double.Parse(coef, Inv);
        var value = coefficient * (pi ? Math.PI : 1) / (m.Groups[3].Success ? double.Parse(m.Groups[3].Value, Inv) : 1);
        return double.IsFinite(value) ? value : null;
    }

    private static string StripBrackets(string text) => Regex.Replace(Regex.Replace(text.Trim(), @"^[\[(]", ""), @"[\])]$", "");

    private static (double A, double B)? ParsePair(string text)
    {
        var parts = PairSeparator().Split(StripBrackets(text));
        if (parts.Length != 2) return null;
        return ParseNumber(parts[0]) is { } a && ParseNumber(parts[1]) is { } b ? (a, b) : null;
    }

    private static double[]? ParseTriple(string text)
    {
        var parts = StripBrackets(text).Split(',');
        if (parts.Length != 3) return null;
        var nums = parts.Select(ParseNumber).ToList();
        return nums.All(n => n is not null) ? [.. nums.Select(n => n!.Value)] : null;
    }

    private static (double A, double B)? ParseRange(string text)
    {
        if (ParsePair(text) is not { } p || p.A == p.B) return null;
        return p.A < p.B ? p : (p.B, p.A);
    }

    private static JsonArray Num2(double a, double b) => new(JsonValue.Create(a), JsonValue.Create(b));

    private static JsonArray List(JsonObject spec, string key) => spec[key] as JsonArray ?? (JsonArray)(spec[key] = new JsonArray());

    private static void DropIfEmpty(JsonObject spec, string key)
    {
        if (spec[key] is JsonArray { Count: 0 }) spec.Remove(key);
    }

    private static bool ApplySetting(JsonObject spec, string line)
    {
        if (Tangent().IsMatch(line)) { spec["tangent"] = true; return true; }
        if (TitleSetting().Match(line) is { Success: true } title) { spec["title"] = title.Groups[2].Value.Trim(); return true; }
        return ApplyRange(spec, line) || ApplyMark(spec, line) || ApplySlider(spec, line) || ApplyVector(spec, line)
            || ApplyPolygon(spec, line) || ApplyArc(spec, line) || ApplyView(spec, line);
    }

    private static bool ApplyRange(JsonObject spec, string line)
    {
        var m = RangeSetting().Match(line);
        if (!m.Success || ParseRange(m.Groups[2].Value) is not { } range) return false;
        var key = m.Groups[1].Value.ToLowerInvariant() switch { "x" => "xDomain", "y" => "yDomain", _ => "area" };
        spec[key] = Num2(range.A, range.B);
        return true;
    }

    private static bool ApplyMark(JsonObject spec, string line)
    {
        var m = MarkSetting().Match(line);
        if (!m.Success) return false;
        var kind = m.Groups[1].Value.ToLowerInvariant();
        var (body, label) = SplitLabel(m.Groups[2].Value);
        var count = ((spec["points"] as JsonArray)?.Count ?? 0) + ((spec["lines"] as JsonArray)?.Count ?? 0);
        if (count >= MaxMarks) return true;

        if (kind is "point" or "punto")
        {
            JsonObject? point = ParseTriple(body) is { } t
                ? new JsonObject { ["x"] = t[0], ["y"] = t[1], ["z"] = t[2] }
                : ParsePair(body) is { } p ? new JsonObject { ["x"] = p.A, ["y"] = p.B } : null;
            if (point is not null)
            {
                if (label.Length > 0) point["label"] = label;
                List(spec, "points").Add(point);
            }
            return true;
        }
        if (ParseNumber(body) is { } at)
        {
            var l = new JsonObject { ["axis"] = kind == "vline" ? "x" : "y", ["at"] = at };
            if (label.Length > 0) l["label"] = label;
            List(spec, "lines").Add(l);
        }
        return true;
    }

    private static bool ApplySlider(JsonObject spec, string line)
    {
        var m = SliderSetting().Match(line);
        if (!m.Success) return false;
        var param = ParseSlider(m.Groups[2].Value);
        var parms = List(spec, "params");
        if (param is not null && parms.Count < MaxParams && !parms.Any(p => p!["name"]!.GetValue<string>() == param["name"]!.GetValue<string>()))
            parms.Add(param);
        DropIfEmpty(spec, "params");
        return true;
    }

    private static JsonObject? ParseSlider(string text)
    {
        var (withMarks, label) = SplitLabel(text);
        var split = SliderMarks().Split(withMarks, 2);
        var s = SliderBody().Match(split[0]);
        if (!s.Success || Reserved.Contains(s.Groups[1].Value.ToLowerInvariant())) return null;
        if (ParseNumber(s.Groups[2].Value) is not { } value || ParseRange(s.Groups[3].Value) is not { } range) return null;
        var p = new JsonObject
        {
            ["name"] = s.Groups[1].Value,
            ["value"] = Math.Min(range.B, Math.Max(range.A, value)),
            ["min"] = range.A,
            ["max"] = range.B,
        };
        if (split.Length > 1)
        {
            var marks = split[1].Split(',').Select(ParseNumber).Where(n => n is { } v && v >= range.A && v <= range.B)
                .Select(n => n!.Value).Distinct().Order().ToList();
            if (marks.Count > 0) p["marks"] = new JsonArray([.. marks.Select(x => (JsonNode)JsonValue.Create(x))]);
        }
        if (label.Length > 0) p["label"] = label;
        return p;
    }

    // Split on commas outside parentheses, so "max(a, b), 2" is two parts.
    private static List<string> SplitTopLevel(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') depth--;
            else if (text[i] == ',' && depth == 0) { parts.Add(text[start..i]); start = i + 1; }
        }
        parts.Add(text[start..]);
        return [.. parts.Select(p => p.Trim())];
    }

    // "(2, -1)" -> "2, -1", only when the brackets wrap the whole pair.
    private static string Unwrap(string text)
    {
        var t = text.Trim();
        if (t.Length < 2 || t[0] is not ('(' or '[') || t[^1] is not (')' or ']')) return t;
        var depth = 0;
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] is '(' or '[') depth++;
            else if (t[i] is ')' or ']') depth--;
            if (depth == 0 && i < t.Length - 1) return t;
        }
        return t[1..^1];
    }

    private static List<string>? ParseComponents(string text)
    {
        var parts = SplitTopLevel(Unwrap(text));
        return parts.Count is 2 or 3 && parts.All(p => p.Length > 0) ? parts : null;
    }

    private static bool ApplyVector(JsonObject spec, string line)
    {
        var m = VectorSetting().Match(line);
        if (!m.Success) return false;
        var (body, label) = SplitLabel(m.Groups[2].Value);
        var split = VectorFrom().Split(body);
        var tip = ParseComponents(split[0]);
        var from = split.Length > 1 ? ParseComponents(split[1]) : null;
        var vectors = List(spec, "vectors");
        if (tip is not null && (split.Length == 1 || from is not null) && vectors.Count < MaxVectors)
        {
            var v = new JsonObject { ["x"] = tip[0], ["y"] = tip[1] };
            if (tip.Count > 2) v["z"] = tip[2];
            if (from is not null)
            {
                v["fromX"] = from[0];
                v["fromY"] = from[1];
                if (from.Count > 2) v["fromZ"] = from[2];
            }
            if (label.Length > 0) v["label"] = label;
            if (m.Groups[1].Value.ToLowerInvariant() is "segment" or "segmento") v["dashed"] = true;
            vectors.Add(v);
        }
        DropIfEmpty(spec, "vectors");
        return true;
    }

    private static bool ApplyPolygon(JsonObject spec, string line)
    {
        var m = PolygonSetting().Match(line);
        if (!m.Success) return false;
        var (body, label) = SplitLabel(m.Groups[2].Value);
        var corners = body.Split(';').Select(c => ParseTriple(c) ?? (ParsePair(c) is { } p ? [p.A, p.B, 0] : null)).ToList();
        var polygons = List(spec, "polygons");
        if (corners.Count >= 3 && corners.All(c => c is not null) && polygons.Count < MaxPolygons)
        {
            var poly = new JsonObject
            {
                ["points"] = new JsonArray([.. corners.Select(c => (JsonNode)new JsonArray([.. c!.Select(n => (JsonNode)JsonValue.Create(n))]))]),
            };
            if (label.Length > 0) poly["label"] = label;
            polygons.Add(poly);
        }
        DropIfEmpty(spec, "polygons");
        return true;
    }

    private static bool ApplyArc(JsonObject spec, string line)
    {
        var m = ArcSetting().Match(line);
        if (!m.Success) return false;
        var (body, label) = SplitLabel(m.Groups[2].Value);
        var split = ArcAt().Split(body);
        var angles = SplitTopLevel(Unwrap(split[0]));
        var at = split.Length > 1 ? ParsePair(split[1]) : null;
        var arcs = List(spec, "arcs");
        if (angles.Count == 2 && angles.All(a => a.Length > 0) && (split.Length == 1 || at is not null) && arcs.Count < MaxArcs)
        {
            var arc = new JsonObject { ["from"] = angles[0], ["to"] = angles[1] };
            if (at is { } p) { arc["atX"] = p.A; arc["atY"] = p.B; }
            if (label.Length > 0) arc["label"] = label;
            arcs.Add(arc);
        }
        DropIfEmpty(spec, "arcs");
        return true;
    }

    private static bool ApplyView(JsonObject spec, string line)
    {
        var m = ViewSetting().Match(line);
        if (!m.Success) return false;
        if (ParsePair(m.Groups[2].Value) is { } p) spec["view"] = Num2(p.A, Math.Max(-89, Math.Min(89, p.B)));
        return true;
    }

    private static void AddFunction(JsonObject spec, string line, Dictionary<int, string> labels)
    {
        var functions = spec["functions"]!.AsArray();
        if (functions.Count >= MaxFunctions) return;
        var (body, label) = SplitLabel(line);
        var fn = FunctionPrefix().Replace(body, "", 1);
        if (fn.Length == 0) return;
        functions.Add(JsonValue.Create(fn));
        if (label.Length > 0) labels[functions.Count - 1] = label;
    }

    // ---- reading attrs ----

    private static IEnumerable<JsonElement> Arr(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()
            : null;

    private static double? Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static (double A, double B)? Pair(JsonElement e, string name)
    {
        var items = Arr(e, name).ToList();
        return items.Count == 2 && items.All(i => i.ValueKind == JsonValueKind.Number) ? (items[0].GetDouble(), items[1].GetDouble()) : null;
    }
}
