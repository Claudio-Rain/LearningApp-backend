using System.Security.Cryptography;
using System.Text;

namespace API.Middleware;

/// <summary>
/// Every /api request must carry the shared secret from config (Api:Key) in the
/// X-Api-Key header. This stands in for real users until identity arrives: one
/// key for the one person using the app. Without a key configured the API
/// refuses everything, so a deploy that forgot to set it is closed, not open.
/// Local development may opt out with Api:AllowWithoutKey.
/// </summary>
public class ApiKeyMiddleware(RequestDelegate next, IConfiguration config, ILogger<ApiKeyMiddleware> logger)
{
    public const string HeaderName = "X-Api-Key";

    private readonly byte[]? _key = config["Api:Key"] is { Length: > 0 } key ? Encoding.UTF8.GetBytes(key) : null;
    private readonly bool _allowWithoutKey = config.GetValue<bool>("Api:AllowWithoutKey");

    public async Task InvokeAsync(HttpContext context)
    {
        // Only the API is guarded; CORS preflights never carry custom headers.
        // /api/public serves shared cards to anyone with the link (GET, and HEAD,
        // which some link previewers send before fetching the cover).
        if (!context.Request.Path.StartsWithSegments("/api") || HttpMethods.IsOptions(context.Request.Method)
            || (context.Request.Path.StartsWithSegments("/api/public")
                && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))))
        {
            await next(context);
            return;
        }

        if (_key is null)
        {
            if (_allowWithoutKey)
            {
                await next(context);
                return;
            }
            logger.LogError("Api:Key is not configured; rejecting {Path}", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        var sent = context.Request.Headers[HeaderName].ToString();
        // Constant-time comparison, so response timing says nothing about the key.
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), _key))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await next(context);
    }
}
