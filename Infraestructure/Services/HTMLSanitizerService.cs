using Ganss.Xss;

namespace Infrastructure.Services;

public class HtmlSanitizerService : Application.Interfaces.IHtmlSanitizer
{
    private readonly HtmlSanitizer _inner = new HtmlSanitizer();
    public string Sanitize(string html) => _inner.Sanitize(html);
}
