using System.Text.Json.Serialization;
using API.Json;
using API.Middleware;
using Application.Core;
using Application.Interfaces;
using Domain;
using FluentValidation;
using Infraestructure.Photos;
using Infraestructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Persistence;
using Infrastructure.Services;

using System.IO.Compression;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;

using IHtmlSanitizer = Application.Interfaces.IHtmlSanitizer;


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

builder.Services.AddControllers(
    //opt =>
    //{
    //    var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    //    opt.Filters.Add(new AuthorizeFilter(policy));
    //}
)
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

builder.Services.AddCors();
//builder.Services.AddMediatR();

//builder.Services.AddScoped<IUserAccessor, UserAccessor>();
builder.Services.AddScoped<IPhotoService, PhotoService>();
builder.Services.AddSingleton<IHtmlSanitizer,HtmlSanitizerService>();

//builder.Services.AddAutoMapper(typeof(MappingProfiles).Assembly);
// builder.Services.AddValidatorsFromAssemblyContaining<CreatePostValidator>();
builder.Services.AddTransient<ExceptionMiddleware>();

//builder.Services.AddIdentityApiEndpoints<User>(opt =>
//{
//    opt.User.RequireUniqueEmail = true;
//})
//.AddRoles<IdentityRole>()
//.AddEntityFrameworkStores<AppDbContext>();

// builder.Services.AddAuthorizationBuilder()
//     .AddPolicy("IsPostAuthor", policy =>
//     {
//         policy.Requirements.Add(new IsPostAuthor());
//     }
// );

// builder.Services.AddTransient<IAuthorizationHandler, IsHostRequirementHandler>();
builder.Services.Configure<CloudinarySettings>(builder.Configuration
    .GetSection("CloudinarySettings"));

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
app.MapFallbackToFile("{*path:nonfile:regex(^(?!api/).*$)}", "index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

using var scope = app.Services.CreateScope();
var services = scope.ServiceProvider;

try
{
    var context = services.GetRequiredService<AppDbContext>();
    // var userManager = services.GetRequiredService<UserManager<User>>();
    await context.Database.MigrateAsync();
    //await DbInitializer.SeedData(context);
}
catch (Exception ex)
{
    var logger = services.GetRequiredService<ILogger<Program>>();
    logger.LogError(ex, "An error occurred during migration");
}

app.Run();