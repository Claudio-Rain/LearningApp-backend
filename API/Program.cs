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

using IHtmlSanitizer = Application.Interfaces.IHtmlSanitizer;


var builder = WebApplication.CreateBuilder(args);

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

app.UseMiddleware<ExceptionMiddleware>();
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

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
//app.MapGroup("api").MapIdentityApi<User>(); //api/login
// app.MapHub<CommentHub>("/comments");
app.MapFallbackToController("Index", "Fallback");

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