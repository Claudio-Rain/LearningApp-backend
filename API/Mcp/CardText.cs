using System.Text;
using System.Text.Json;

namespace API.Mcp;

/// <summary>
/// Turns a card's Tiptap JSON into Markdown a chat model can read: text with
/// its bold/italic/code marks, headings, lists, formulas as $latex$, diagrams
/// as their Mermaid source. Plots go out in the app's ```plot text form. Widgets a chat can't show (audio, drawing
/// pads, pictures) become a numbered marker line such as "[picture #1]" so the
/// model knows they exist, and so an edit can put the original back where the
/// marker stays (see CardMarkdown).
/// </summary>
public static class CardText
{
    [ThreadStatic] private static List<JsonElement>? _widgets;

    public static string ToMarkdown(JsonDocument? doc) => ToMarkdown(doc, out _);

    /// <param name="widgets">The widget nodes, in marker order: #1 is widgets[0].</param>
    public static string ToMarkdown(JsonDocument? doc, out List<JsonElement> widgets)
    {
        widgets = [];
        if (doc is null) return "";
        _widgets = widgets;
        try
        {
            var sb = new StringBuilder();
            Block(doc.RootElement, sb, "");
            return CollapseBlankLines(sb.ToString()).Trim();
        }
        finally { _widgets = null; }
    }

    // A widget's marker carries its alt text, so a chat model knows what the
    // app shows there: a plot's data, the words drawn in a picture, an audio
    // clip's length.
    private static string WidgetMarker(JsonElement node)
    {
        var attrs = node.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        var n = Widget(node);
        string marker = Str(node, "type") switch
        {
            "image" => $"picture #{n}" + Join(": ", Attr(attrs, "alt"), Join("text in it: ", WidgetAlt.SvgText(Attr(attrs, "src")))),
            "audioClip" => $"audio clip #{n}: a recording" + (WidgetAlt.Mp3Seconds(Attr(attrs, "src")) is { } secs ? $", about {secs:0} s" : ""),
            _ => $"drawing pad #{n}: blank space for the user to draw or write by hand",
        };
        // A picture may sit inside a sentence, where a "]" would end the marker.
        return "[" + marker.Replace('\n', ' ').Replace('[', '(').Replace(']', ')') + "]";
    }

    private static string Join(string prefix, string? a, string? b = null)
    {
        var parts = new[] { a, b }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        return parts.Count == 0 ? "" : prefix + string.Join(" — ", parts);
    }

    private static int Widget(JsonElement node)
    {
        _widgets?.Add(node.Clone());
        return _widgets?.Count ?? 0;
    }

    private static void Block(JsonElement node, StringBuilder sb, string indent)
    {
        if (node.ValueKind != JsonValueKind.Object) return;
        var type = Str(node, "type");
        var attrs = node.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;

        switch (type)
        {
            case "paragraph":
                sb.Append(indent).Append(Inline(node)).Append("\n\n");
                break;
            case "heading":
                var level = attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("level", out var l) && l.TryGetInt32(out var n) ? n : 2;
                sb.Append(indent).Append(new string('#', Math.Clamp(level, 1, 6))).Append(' ').Append(Inline(node)).Append("\n\n");
                break;
            case "bulletList":
            case "orderedList":
            case "taskList":
                var i = attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("start", out var st) && st.TryGetInt32(out var sn) ? sn : 1;
                foreach (var item in Children(node))
                {
                    var bullet = type == "orderedList" ? $"{i++}. " : "- ";
                    var inner = new StringBuilder();
                    foreach (var child in Children(item)) Block(child, inner, "");
                    var lines = CollapseBlankLines(inner.ToString()).Trim().Split('\n');
                    sb.Append(indent).Append(bullet).Append(lines[0]).Append('\n');
                    // Blank lines stay: they keep two paragraphs of one item apart.
                    foreach (var line in lines.Skip(1))
                        sb.Append(line.Length > 0 ? indent + "   " + line : "").Append('\n');
                }
                sb.Append('\n');
                break;
            case "codeBlock":
                sb.Append(indent).Append("```").Append(Attr(attrs, "language")).Append('\n')
                  .Append(PlainText(node)).Append("\n```\n\n");
                break;
            case "blockquote":
            case "callout":
                var quoted = new StringBuilder();
                // A callout in the "> [!TIP] title" form the app's own Markdown uses.
                if (type == "callout")
                    quoted.Append($"[!{(Attr(attrs, "variant") is { Length: > 0 } v ? v : "note").ToUpperInvariant()}]")
                          .Append(Attr(attrs, "title") is { Length: > 0 } ct ? " " + ct : "").Append("\n\n");
                foreach (var child in Children(node)) Block(child, quoted, "");
                foreach (var line in CollapseBlankLines(quoted.ToString()).Trim().Split('\n'))
                    sb.Append(indent).Append("> ").Append(line).Append('\n');
                sb.Append('\n');
                break;
            case "mathBlock":
            case "blockMath":
                sb.Append(indent).Append("$$\n").Append(Attr(attrs, "latex")).Append("\n$$\n\n");
                break;
            case "diagram":
                sb.Append("```mermaid\n").Append(Attr(attrs, "source")).Append("\n```\n\n");
                break;
            case "functionPlot":
                // The ```plot text the app's own Claude features read and write.
                sb.Append(indent).Append("```plot\n").Append(PlotSpec.ToText(attrs)).Append("\n```\n\n");
                break;
            case "image":
            case "audioClip":
            case "drawPad":
                sb.Append(indent).Append(WidgetMarker(node)).Append("\n\n");
                break;
            case "horizontalRule":
                sb.Append(indent).Append("---\n\n");
                break;
            case "table":
                var first = true;
                foreach (var row in Children(node))
                {
                    var cells = Children(row).Select(Cell).ToList();
                    sb.Append(indent).Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                    // Markdown tables need the separator under the header row.
                    if (first) sb.Append(indent).Append('|').Append(string.Concat(cells.Select(_ => " --- |"))).Append('\n');
                    first = false;
                }
                sb.Append('\n');
                break;
            default:
                // doc, and wrappers like stepHeadings/blockDirection: just their children.
                if (node.TryGetProperty("text", out _) || IsInlineOnly(node)) sb.Append(indent).Append(Inline(node)).Append("\n\n");
                else foreach (var child in Children(node)) Block(child, sb, indent);
                break;
        }
    }

    // A table cell holds paragraphs; keep their formulas and marks on one line.
    private static string Cell(JsonElement cell)
    {
        var sb = new StringBuilder();
        foreach (var child in Children(cell)) Block(child, sb, "");
        return string.Join(" ", sb.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Replace("|", "\\|");
    }

    // A node whose children are all inline (text, math, breaks).
    private static bool IsInlineOnly(JsonElement node) =>
        Children(node).Any() && Children(node).All(c => Str(c, "type") is "text" or "mathInline" or "inlineMath" or "hardBreak");

    // Inline nodes to Markdown. Marks open and close only where they change, so
    // "**Why _fully_?**" stays one bold run instead of "**Why** **_fully_****?**".
    private static readonly string[] MarkOrder = ["bold", "italic", "strike"];
    private static readonly Dictionary<string, string> MarkSyntax = new() { ["bold"] = "**", ["italic"] = "_", ["strike"] = "~~" };

    private static string Inline(JsonElement node)
    {
        var sb = new StringBuilder();
        var open = new List<string>();

        void CloseTo(int keep)
        {
            if (open.Count <= keep) return;
            // Closers go against the last word, before any trailing spaces.
            var trimmed = sb.ToString().TrimEnd(' ');
            var spaces = sb.Length - trimmed.Length;
            sb.Length = trimmed.Length;
            while (open.Count > keep) { sb.Append(MarkSyntax[open[^1]]); open.RemoveAt(open.Count - 1); }
            sb.Append(' ', spaces);
        }

        void Emit(string[] marks, string text)
        {
            var wanted = MarkOrder.Where(marks.Contains).ToList();
            var keep = 0;
            while (keep < open.Count && keep < wanted.Count && open[keep] == wanted[keep]) keep++;
            // Openers go against the first word: leading spaces come first.
            var lead = text.Length - text.TrimStart(' ').Length;
            if (wanted.Count > keep || open.Count > keep)
            {
                CloseTo(keep);
                sb.Append(text[..lead]);
                text = text[lead..];
                foreach (var m in wanted.Skip(keep)) { sb.Append(MarkSyntax[m]); open.Add(m); }
            }
            sb.Append(text);
        }

        foreach (var child in Children(node))
        {
            var marks = child.TryGetProperty("marks", out var ms) && ms.ValueKind == JsonValueKind.Array
                ? ms.EnumerateArray().Select(m => Str(m, "type") ?? "").ToArray()
                : [];
            switch (Str(child, "type"))
            {
                case "text":
                    var text = Str(child, "text") ?? "";
                    if (text.Trim().Length == 0)
                    {
                        if (text.Contains('\n')) CloseTo(0);
                        sb.Append(text.Replace("\n", "  \n"));
                        break;
                    }
                    // A literal $ (a price) must not open a formula on the way back.
                    if (!marks.Contains("code")) text = text.Replace("$", "\\$");
                    if (marks.Contains("code"))
                    {
                        var lead = text[..(text.Length - text.TrimStart().Length)];
                        var trail = text[text.TrimEnd().Length..];
                        text = lead + "`" + text.Trim() + "`" + trail;
                    }
                    // The editor shows a raw newline inside text as a line break;
                    // marks close before it and reopen after, like a hardBreak.
                    var parts = text.Split('\n');
                    for (var k = 0; k < parts.Length; k++)
                    {
                        if (k > 0) { CloseTo(0); sb.Append("  \n"); }
                        if (parts[k].Length > 0) Emit(marks, parts[k]);
                    }
                    break;
                case "mathInline":
                case "inlineMath":
                    var attrs = child.TryGetProperty("attrs", out var a) ? a : default;
                    Emit(marks, "$" + Attr(attrs, "latex") + "$");
                    break;
                case "hardBreak":
                    CloseTo(0);
                    // Two trailing spaces: a Markdown line break, not a new paragraph.
                    sb.Append("  \n");
                    break;
                case "image":
                    CloseTo(0);
                    sb.Append(WidgetMarker(child));
                    break;
                default:
                    Emit(marks, Inline(child));
                    break;
            }
        }
        CloseTo(0);
        return sb.ToString();
    }

    private static string PlainText(JsonElement node)
    {
        if (Str(node, "text") is { } t) return t;
        if (Str(node, "type") == "hardBreak") return "\n";
        return string.Concat(Children(node).Select(PlainText));
    }

    private static IEnumerable<JsonElement> Children(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array
            ? c.EnumerateArray()
            : [];

    private static string? Str(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Attr(JsonElement attrs, string name) => Str(attrs, name) ?? "";

    private static string CollapseBlankLines(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s, @"\n{3,}", "\n\n");
}
