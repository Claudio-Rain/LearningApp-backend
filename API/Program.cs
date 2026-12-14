using System.Text.Json.Serialization;
using API.Json;
using API.Middleware;
using API.Sharing;
using Microsoft.EntityFrameworkCore;
using Persistence;

using System.IO.Compression;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;

// alwaysdata starts the app behind its proxy and says where to listen through
// the IP and PORT variables; the app must bind exactly there. Locally they are
// unset and launchSettings.json decides.
var hostedPort = Environment.GetEnvironmentVariable("PORT");

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // On the host the process may start in any directory; look for
    // appsettings*.json (including the server-only appsettings.Production.json
    // holding the secrets) and wwwroot next to the published DLL instead.
    ContentRootPath = hostedPort is { Length: > 0 } ? AppContext.BaseDirectory : null,
});

if (hostedPort is { Length: > 0 } port)
{
    var ip = Environment.GetEnvironmentVariable("IP") ?? "0.0.0.0";
    builder.WebHost.UseUrls($"http://{(ip.Contains(':') ? $"[{ip}]" : ip)}:{port}");
}

// The largest card is ~18 KB and Firestore caps a document at 1 MB; batches of
// exclusions or positions stay well under this.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 4 * 1024 * 1024);

// Behind a proxy every request arrives from the proxy's address; the client's
// is in X-Forwarded-For. Taking only the last hop (the one the proxy added)
// means a client can't fake its address to dodge the rate limit.
builder.Services.Configure<ForwardedHeadersOptions>(opt =>
{
    opt.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opt.ForwardLimit = 1;
    opt.KnownIPNetworks.Clear();
    opt.KnownProxies.Clear();
});

// Per client IP. Generous on purpose: bulk labeling or a first sync sends one
// request per item, ~1,700 in a burst. This is against floods, not normal use.
builder.Services.AddRateLimiter(opt =>
{
    opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opt.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetTokenBucketLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 2000,
                TokensPerPeriod = 50,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                QueueLimit = 0,
            }));
});

// Compress the web app's files and the API's JSON: the CSS shrinks ~10x and the
// JS ~3x, which is most of a first load on a slow phone connection (the host
// doesn't compress for us). Brotli for browsers that take it, gzip otherwise.
// Over HTTPS on purpose: responses never echo a secret the client sent (the
// API key travels only in a request header), so BREACH-style guessing has
// nothing to find.
builder.Services.AddResponseCompression(opt =>
{
    opt.EnableForHttps = true;
    opt.Providers.Add<BrotliCompressionProvider>();
    opt.Providers.Add<GzipCompressionProvider>();
});
// Fastest, not Optimal: .NET maps Brotli "Optimal" to quality 11, which took
// ~13 s of server CPU to compress the full learning-items list (7 MB) before
// the first byte went out. Quality 1 still shrinks JSON ~5x, in milliseconds.
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

builder.Services.AddControllers()
// Leave unset fields out of responses, like Firestore does, so the frontend
// sees `undefined` rather than `null`.
.AddJsonOptions(opt =>
{
    opt.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    opt.JsonSerializerOptions.Converters.Add(new JsonDocumentConverter());
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<AppDbContext>(opt =>
{
    opt.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"));
});

// Practice from chat apps (Claude, ChatGPT, any MCP client) over Streamable
// HTTP. Stateless: every request stands alone, nothing kept in the 256 MB.
builder.Services.AddMcpServer(o =>
    {
        o.ServerInfo = new() { Name = "learningapp", Title = "Learning App flashcards", Version = "1.0.0" };
        o.ServerInstructions = API.Mcp.StudyTools.Instructions;
    })
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<API.Mcp.StudyTools>();

builder.Services.AddCors();
builder.Services.AddTransient<ExceptionMiddleware>();

var app = builder.Build();

app.UseForwardedHeaders();
// Before everything that writes a body (static files, controllers, errors).
app.UseResponseCompression();
app.UseMiddleware<ExceptionMiddleware>();
app.UseRateLimiter();
// Origins the frontend runs from: Vite dev/preview, Firebase Hosting and the
// Chrome extension. An entry ending in "*" matches by prefix, since each
// install of the extension gets its own chrome-extension://<id> origin.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
app.UseCors(x => x.AllowAnyHeader().AllowAnyMethod()
    .AllowCredentials()
    .SetIsOriginAllowed(origin => corsOrigins.Any(allowed =>
        allowed.EndsWith('*')
            ? origin.StartsWith(allowed[..^1], StringComparison.OrdinalIgnoreCase)
            : string.Equals(origin, allowed, StringComparison.OrdinalIgnoreCase))));

// After CORS, so a rejected request still carries CORS headers and the
// browser shows the 401 instead of a vague network error.
app.UseMiddleware<ApiKeyMiddleware>();

// Unauthenticated liveness check for the host's monitoring; reveals nothing.
app.MapGet("/health", () => Results.Ok("ok"));

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// The web app (LearningApp-frontend's build, placed in wwwroot by deploy.sh).
// It routes with real paths (/c/4fK9xQ), so any page path that isn't a file
// gets index.html (the fallback below); unknown /api paths stay a plain 404.
// Hashed file names (index-AbC123xY.js) never change content, so browsers may
// keep them for a year; everything else, index.html above all, is revalidated
// so a deploy shows up on the next load.
var hashedName = new System.Text.RegularExpressions.Regex(@"-[A-Za-z0-9_-]{8}\.(js|css|woff2?)$");
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
        ctx.Context.Response.Headers.CacheControl = hashedName.IsMatch(ctx.File.Name)
            ? "public, max-age=31536000, immutable"
            : "no-cache",
});

app.MapControllers();
// The MCP endpoint lives at /mcp/<Mcp:Key>: chat apps connect with no login,
// so the secret is the URL itself. No key configured, no endpoint.
if (builder.Configuration["Mcp:Key"] is { Length: >= 16 } mcpKey)
    app.MapMcp($"/mcp/{mcpKey}");
// Shared cards (/s/{token}): index.html with the card's link-preview tags.
app.MapSharePage();
// /.well-known stays a 404 too: chat apps connecting to the MCP endpoint
// probe it for OAuth settings, and must not get the web app's HTML instead.
app.MapFallbackToFile("{*path:nonfile:regex(^(?!api/|\\.well-known/).*$)}", "index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

using var scope = app.Services.CreateScope();
var services = scope.ServiceProvider;

try
{
    var context = services.GetRequiredService<AppDbContext>();
    await context.Database.MigrateAsync();
}
catch (Exception ex)
{
    var logger = services.GetRequiredService<ILogger<Program>>();
    logger.LogError(ex, "An error occurred during migration");
}

app.Run();