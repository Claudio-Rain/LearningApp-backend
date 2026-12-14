using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace API.Mcp;

/// <summary>
/// The way back from CardText: Markdown a chat model wrote becomes the Tiptap
/// JSON the app's editor stores, with the same node shapes as the frontend's
/// markdownToTiptap (src/utils/markdown.ts). A line that is only a widget
/// marker ("[plot #2 ...]") puts that widget of the card's old content back.
/// </summary>
public static partial class CardMarkdown
{
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseMathematics()
        .UsePipeTables()
        // Strikethrough only: superscript would eat the ^ in "x^2".
        .UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .Build();

    [GeneratedRegex(@"^\[(?:plot|picture|audio clip|drawing pad) #(\d+)\b[^\n]*\]$")]
    private static partial Regex WidgetMarker();

    // The same marker inside a line of text (a picture sitting in a paragraph).
    [GeneratedRegex(@"\[(?:picture|plot|audio clip|drawing pad) #(\d+)\b[^\]\n]*\]")]
    private static partial Regex InlineWidgetMarker();

    // "> [!TAG]" tags to the app's callout variants (src/utils/richFormat.ts);
    // an unknown tag is a plain note, as in the app.
    private static readonly Dictionary<string, string> CalloutTags = new()
    {
        ["definition"] = "definition", ["definicion"] = "definition", ["definición"] = "definition", ["def"] = "definition",
        ["theorem"] = "theorem", ["teorema"] = "theorem", ["important"] = "theorem", ["key"] = "theorem", ["formula"] = "theorem",
        ["fórmula"] = "theorem", ["property"] = "theorem", ["propiedad"] = "theorem", ["rule"] = "theorem", ["regla"] = "theorem",
        ["tip"] = "tip", ["hint"] = "tip", ["intuition"] = "tip", ["idea"] = "tip", ["intuición"] = "tip", ["intuicion"] = "tip", ["truco"] = "tip",
        ["warning"] = "warning", ["caution"] = "warning", ["pitfall"] = "warning", ["mistake"] = "warning", ["cuidado"] = "warning",
        ["error"] = "warning", ["ojo"] = "warning",
        ["example"] = "example", ["ejemplo"] = "example",
        ["summary"] = "summary", ["tldr"] = "summary", ["resumen"] = "summary",
        ["note"] = "note", ["info"] = "note", ["nota"] = "note",
    };

    // The frontend's inline-math rule: $ then a non-space ... a non-space then $.
    [GeneratedRegex(@"(?<![\\$])\$([^\s$](?:[^$]*[^\s$])?)\$")]
    private static partial Regex LooseMath();

    [GeneratedRegex(@"^\[!([^\]\s]+)\][ \t]*(.*)$")]
    private static partial Regex CalloutHead();

    // Markdig drops a paragraph's lines once it has parsed its inlines, so raw
    // text (widget markers, callout heads) is read back from the source by span.
    [ThreadStatic] private static string? _source;

    private static string Raw(Block b) =>
        _source is { } src && b.Span.Start >= 0 && b.Span.End < src.Length && b.Span.Length > 0
            ? src.Substring(b.Span.Start, b.Span.Length)
            : "";

    public static JsonDocument ToDoc(string markdown, IReadOnlyList<JsonElement>? widgets = null)
    {
        var previous = _source;
        _source = markdown.Replace("\r\n", "\n");
        try { return Parse(_source, widgets); }
        finally { _source = previous; }
    }

    private static JsonDocument Parse(string source, IReadOnlyList<JsonElement>? widgets)
    {
        var md = Markdown.Parse(source, Pipeline);
        var content = new JsonArray();
        foreach (var block in md) foreach (var node in Block(block, widgets)) content.Add(node);
        if (content.Count == 0) content.Add(new JsonObject { ["type"] = "paragraph" });
        return JsonDocument.Parse(new JsonObject { ["type"] = "doc", ["content"] = content }.ToJsonString(Relaxed));
    }

    /// <summary>
    /// Both title fields, like the frontend's titleFieldsFromMarkdown: rich
    /// content only when plain text would lose something (a formula, a list of
    /// options, code). Titles keep paragraphs, code, formulas and numbered
    /// lists (multiple-choice options); anything else is flattened to text.
    /// </summary>
    public static (string Title, JsonDocument? TitleContent) TitleFields(string markdown)
    {
        var doc = ToDoc(markdown);
        var blocks = new JsonArray();
        foreach (var b in doc.RootElement.GetProperty("content").EnumerateArray())
        {
            var type = b.GetProperty("type").GetString();
            if (type is "paragraph" or "codeBlock" or "mathBlock" or "orderedList" or "image")
            {
                if (type == "paragraph" && !b.TryGetProperty("content", out _)) continue;
                blocks.Add(JsonNode.Parse(b.GetRawText()));
            }
            else if (Collapse(PlainText(b)) is { Length: > 0 } text)
                blocks.Add(Paragraph([Text(text, [])]));
        }

        var rich = new JsonObject { ["type"] = "doc", ["content"] = blocks };
        var title = Collapse(PlainText(JsonDocument.Parse(rich.ToJsonString(Relaxed)).RootElement));
        var plain = blocks.Count == 0 || (blocks.Count == 1 && blocks[0]!["type"]!.GetValue<string>() == "paragraph"
            && (blocks[0]!["content"]?.AsArray() ?? []).All(n => n!["type"]!.GetValue<string>() == "text" && n["marks"] is null));
        return (title, plain ? null : JsonDocument.Parse(rich.ToJsonString(Relaxed)));
    }

    // ---- blocks ----

    private static IEnumerable<JsonNode> Block(Block block, IReadOnlyList<JsonElement>? widgets)
    {
        switch (block)
        {
            case HeadingBlock h:
                yield return new JsonObject
                {
                    ["type"] = "heading",
                    ["attrs"] = new JsonObject { ["level"] = h.Level },
                    ["content"] = InlineArray(h.Inline),
                };
                break;

            case ParagraphBlock p:
                var raw = Raw(p).Trim();
                if (WidgetMarker().Match(raw) is { Success: true } m && widgets is not null
                    && int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= widgets.Count)
                {
                    yield return JsonNode.Parse(widgets[n - 1].GetRawText())!;
                    break;
                }
                // "$$x$$" written on one line parses as inline math; alone in its
                // paragraph it is a display formula.
                if (p.Inline?.FirstChild is MathInline { DelimiterCount: 2 } only && only.NextSibling is null)
                {
                    yield return MathBlockNode(only.Content.ToString());
                    break;
                }
                yield return Paragraph(WithInlineWidgets(InlineArray(p.Inline), widgets));
                break;

            case MathBlock mb:
                yield return MathBlockNode(mb.Lines.ToString());
                break;

            case FencedCodeBlock f when (f.Info ?? "").Trim() == "plot" && PlotSpec.Parse(f.Lines.ToString()) is { } plot:
                yield return new JsonObject { ["type"] = "functionPlot", ["attrs"] = plot };
                break;

            case FencedCodeBlock f when (f.Info ?? "").Trim() == "mermaid":
                yield return new JsonObject { ["type"] = "diagram", ["attrs"] = new JsonObject { ["source"] = f.Lines.ToString().Trim() } };
                break;

            case CodeBlock c:
                var code = c.Lines.ToString();
                var lang = (c as FencedCodeBlock)?.Info?.Trim();
                var node = new JsonObject
                {
                    ["type"] = "codeBlock",
                    ["attrs"] = new JsonObject { ["language"] = string.IsNullOrEmpty(lang) ? null : lang },
                };
                if (code.Length > 0) node["content"] = new JsonArray(Text(code, []));
                yield return node;
                break;

            case ListBlock list:
                var listNode = new JsonObject { ["type"] = list.IsOrdered ? "orderedList" : "bulletList" };
                if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start) && start != 1)
                    listNode["attrs"] = new JsonObject { ["start"] = start };
                var items = new JsonArray();
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    var itemContent = new JsonArray();
                    foreach (var child in item) foreach (var c in Block(child, widgets)) itemContent.Add(c);
                    if (itemContent.Count == 0) itemContent.Add(new JsonObject { ["type"] = "paragraph" });
                    items.Add(new JsonObject { ["type"] = "listItem", ["content"] = itemContent });
                }
                listNode["content"] = items;
                yield return listNode;
                break;

            case QuoteBlock q:
                var quoted = new JsonArray();
                var children = q.ToList();
                JsonObject? calloutAttrs = null;
                // "> [!TIP] title" opens a callout, like the frontend's markdown.
                if (children.FirstOrDefault() is ParagraphBlock first
                    && Regex.Split(Raw(first), @"\n\s*>?[ \t]?") is var lines
                    && CalloutHead().Match(lines[0].Trim()) is { Success: true } head)
                {
                    calloutAttrs = new JsonObject
                    {
                        ["variant"] = CalloutTags.GetValueOrDefault(head.Groups[1].Value.Trim().ToLowerInvariant(), "note"),
                        ["title"] = head.Groups[2].Value.Trim(),
                    };
                    children.RemoveAt(0);
                    // Text right under the head line, in the same paragraph.
                    var rest = string.Join("\n", lines.Skip(1)).Trim();
                    if (rest.Length > 0)
                        foreach (var c in ToDoc(rest, widgets).RootElement.GetProperty("content").EnumerateArray())
                            quoted.Add(JsonNode.Parse(c.GetRawText()));
                }
                foreach (var child in children) foreach (var c in Block(child, widgets)) quoted.Add(c);
                if (quoted.Count == 0) quoted.Add(new JsonObject { ["type"] = "paragraph" });
                var quote = new JsonObject { ["type"] = calloutAttrs is null ? "blockquote" : "callout" };
                if (calloutAttrs is not null) quote["attrs"] = calloutAttrs;
                quote["content"] = quoted;
                yield return quote;
                break;

            case ThematicBreakBlock:
                yield return new JsonObject { ["type"] = "horizontalRule" };
                break;

            case Table table:
                var rows = new JsonArray();
                foreach (var row in table.OfType<TableRow>())
                {
                    var cells = new JsonArray();
                    foreach (var cell in row.OfType<TableCell>())
                    {
                        var cellContent = new JsonArray();
                        foreach (var child in cell) foreach (var c in Block(child, widgets)) cellContent.Add(c);
                        if (cellContent.Count == 0) cellContent.Add(new JsonObject { ["type"] = "paragraph" });
                        cells.Add(new JsonObject { ["type"] = row.IsHeader ? "tableHeader" : "tableCell", ["content"] = cellContent });
                    }
                    rows.Add(new JsonObject { ["type"] = "tableRow", ["content"] = cells });
                }
                yield return new JsonObject { ["type"] = "table", ["content"] = rows };
                break;

            case ContainerBlock container:
                foreach (var child in container) foreach (var c in Block(child, widgets)) yield return c;
                break;

            case LeafBlock leaf when leaf.Lines.ToString().Trim() is { Length: > 0 } text:
                yield return Paragraph([Text(text, [])]);
                break;
        }
    }

    // Put back the pictures whose markers sit inside a paragraph's text.
    private static JsonArray WithInlineWidgets(JsonArray content, IReadOnlyList<JsonElement>? widgets)
    {
        if (widgets is not { Count: > 0 }) return content;
        var result = new JsonArray();
        foreach (var node in content.ToList())
        {
            content.Remove(node);
            if (node is JsonObject { } obj && obj["type"]?.GetValue<string>() == "text"
                && obj["text"]!.GetValue<string>() is var text && InlineWidgetMarker().IsMatch(text))
            {
                var at = 0;
                foreach (Match m in InlineWidgetMarker().Matches(text))
                {
                    var n = int.Parse(m.Groups[1].Value);
                    if (n < 1 || n > widgets.Count) continue;
                    if (m.Index > at) result.Add(CopyWithText(obj, text[at..m.Index]));
                    result.Add(JsonNode.Parse(widgets[n - 1].GetRawText()));
                    at = m.Index + m.Length;
                }
                if (at < text.Length) result.Add(CopyWithText(obj, text[at..]));
            }
            else result.Add(node);
        }
        return result;
    }

    private static JsonNode CopyWithText(JsonObject textNode, string text)
    {
        var copy = JsonNode.Parse(textNode.ToJsonString(Relaxed))!.AsObject();
        copy["text"] = text;
        return copy;
    }

    private static JsonObject MathBlockNode(string latex) =>
        new() { ["type"] = "mathBlock", ["attrs"] = new JsonObject { ["latex"] = latex.Trim() } };

    private static JsonObject Paragraph(JsonArray content)
    {
        var p = new JsonObject { ["type"] = "paragraph" };
        if (content.Count > 0) p["content"] = content;
        return p;
    }

    // ---- inlines ----

    private static JsonArray InlineArray(ContainerInline? container)
    {
        var result = new JsonArray();
        if (container is not null) Inlines(container, [], result);
        return result;
    }

    private static void Inlines(ContainerInline container, string[] marks, JsonArray into)
    {
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    var text = lit.Content.ToString();
                    // "\$" leaves a literal $ as this run's first character.
                    if (lit.IsFirstCharacterEscaped && text.Length > 0)
                    {
                        AddText(into, text[..1], marks);
                        text = text[1..];
                    }
                    // Markdig won't take "$n$th" (a letter right after the
                    // formula); the app's editor does, so catch it here.
                    var at = 0;
                    foreach (Match m in LooseMath().Matches(text))
                    {
                        AddText(into, text[at..m.Index], marks);
                        var math = new JsonObject { ["type"] = "mathInline", ["attrs"] = new JsonObject { ["latex"] = m.Groups[1].Value.Trim() } };
                        if (marks.Length > 0) math["marks"] = Marks(marks);
                        into.Add(math);
                        at = m.Index + m.Length;
                    }
                    AddText(into, text[at..], marks);
                    break;
                case CodeInline code:
                    // "\|" is how a pipe is written inside a table cell's code.
                    AddText(into, code.Content.Replace("\\|", "|"), [.. marks, "code"]);
                    break;
                case MathInline math:
                    var node = new JsonObject { ["type"] = "mathInline", ["attrs"] = new JsonObject { ["latex"] = math.Content.ToString().Trim() } };
                    if (marks.Length > 0) node["marks"] = Marks(marks);
                    into.Add(node);
                    break;
                case EmphasisInline em:
                    var mark = em.DelimiterChar == '~' ? "strike" : em.DelimiterCount >= 2 ? "bold" : "italic";
                    Inlines(em, [.. marks, mark], into);
                    break;
                case LineBreakInline br:
                    if (br.IsHard) into.Add(new JsonObject { ["type"] = "hardBreak" });
                    else AddText(into, " ", marks);
                    break;
                case LinkInline link:
                    // Like the frontend: a link keeps its words, an image its alt text.
                    if (link.FirstChild is not null) Inlines(link, marks, into);
                    else AddText(into, link.Url ?? "", marks);
                    break;
                case AutolinkInline auto:
                    AddText(into, auto.Url, marks);
                    break;
                case HtmlInline html:
                    AddText(into, html.Tag, marks);
                    break;
                case HtmlEntityInline entity:
                    AddText(into, entity.Transcoded.ToString(), marks);
                    break;
                case ContainerInline other:
                    Inlines(other, marks, into);
                    break;
            }
        }
    }

    // Adjacent text with the same marks becomes one node, as the editor keeps it.
    private static void AddText(JsonArray into, string text, string[] marks)
    {
        if (text.Length == 0) return;
        if (into.Count > 0 && into[^1] is JsonObject last && last["type"]?.GetValue<string>() == "text"
            && SameMarks(last, marks))
        {
            last["text"] = last["text"]!.GetValue<string>() + text;
            return;
        }
        into.Add(Text(text, marks));
    }

    private static bool SameMarks(JsonObject node, string[] marks)
    {
        var have = node["marks"]?.AsArray().Select(m => m!["type"]!.GetValue<string>()).ToArray() ?? [];
        return have.Order().SequenceEqual(marks.Distinct().Order());
    }

    private static JsonObject Text(string text, string[] marks)
    {
        var node = new JsonObject { ["type"] = "text", ["text"] = text };
        if (marks.Length > 0) node["marks"] = Marks(marks);
        return node;
    }

    private static JsonArray Marks(string[] marks) =>
        new([.. marks.Distinct().Select(m => (JsonNode)new JsonObject { ["type"] = m })]);

    // ---- plain text, like the frontend's extractText ----

    private static string PlainText(JsonElement node)
    {
        var sb = new StringBuilder();
        void Walk(JsonElement n)
        {
            var type = n.TryGetProperty("type", out var t) ? t.GetString() : null;
            var latex = n.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object
                && a.TryGetProperty("latex", out var l) ? l.GetString() : null;
            if (type == "mathInline") { sb.Append('$').Append(latex).Append('$'); return; }
            if (type == "mathBlock") { sb.Append("$$").Append(latex).Append("$$\n"); return; }
            if (n.TryGetProperty("text", out var text)) sb.Append(text.GetString());
            if (n.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in c.EnumerateArray()) Walk(child);
                sb.Append(' ');
            }
        }
        Walk(node);
        return sb.ToString();
    }

    private static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();
}
