using Microsoft.AspNetCore.Authentication;
using System.Text;
using FastEndpoints;
using IdealWeightNutrition.Api;
using IdealWeightNutrition.Api.Authorization;
using IdealWeightNutrition.Api.Hubs;
using IdealWeightNutrition.Application.Abstractions;
using FastEndpoints.Swagger;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Storage;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;
using IdealWeightNutrition.Infrastructure.Security;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Diagnostics;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Local, git-ignored overrides for secrets (payment gateways, SMTP, OAuth, etc.).
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json",
    optional: true,
    reloadOnChange: true);

builder.Host.UseSerilog((context, loggerConfiguration) =>
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .WriteTo.Console()
        .WriteTo.File(
            Path.Combine(context.HostingEnvironment.ContentRootPath, "logs", "log-.txt"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            shared: true));

// 50 MB request bodies (video banner uploads).
const long MaxUploadBytes = 50L * 1024 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxUploadBytes);
// IIS in-process hosting ignores the Kestrel limit.
builder.Services.Configure<IISServerOptions>(options => options.MaxRequestBodySize = MaxUploadBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = MaxUploadBytes);

// Data protection keys sign the secure guest order links (they never expire) and sign-in cookies.
// Keep them in the database so a deploy that replaces the site folder can't wipe them.
var dataProtectionKeyFolder = new DirectoryInfo(
    Path.Combine(builder.Environment.ContentRootPath, "DataProtection-Keys"));
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("IdealWeightNutrition")
    .SetDefaultKeyLifetime(TimeSpan.FromDays(90));
// Development keeps keys in the local folder: dev config may point at the production database, and
// development keys must never be trusted by production.
var keyStoreConnection = builder.Environment.IsDevelopment()
    ? null
    : builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(keyStoreConnection))
{
    dataProtection.PersistKeysToFileSystem(dataProtectionKeyFolder);
}
else
{
    builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
        new ConfigureOptions<KeyManagementOptions>(options =>
            options.XmlRepository = new SqlDataProtectionKeyRepository(
                keyStoreConnection,
                dataProtectionKeyFolder,
                sp.GetRequiredService<ILogger<SqlDataProtectionKeyRepository>>())));
}

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
    options.Preload = true;
});

builder.Services.AddProblemDetails();
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("PublicRead", policy => policy.Expire(TimeSpan.FromMinutes(5)));
});

builder.Services.AddModernizedPlatform(builder.Configuration);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
});

var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? new JwtSettings();

var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];

var authBuilder = builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.SaveToken = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    context.Token = accessToken;

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
        };
    });

if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    authBuilder
        .AddCookie(ExternalAuthSchemes.ExternalCookie, options =>
        {
            options.Cookie.Name = "iwn.external";
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
        })
        .AddGoogle(GoogleDefaults.AuthenticationScheme, options =>
        {
            options.ClientId = googleClientId;
            options.ClientSecret = googleClientSecret;
            options.SignInScheme = ExternalAuthSchemes.ExternalCookie;
            options.SaveTokens = true;
            // Needed so LoginWithGoogleAsync can refuse unverified Google emails
            // (v3 userinfo returns "email_verified"; v2 returns "verified_email").
            options.ClaimActions.MapJsonKey("email_verified", "email_verified");
            options.ClaimActions.MapJsonKey("email_verified", "verified_email");
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
}

builder.Services.AddApiAuthorization();
builder.Services.AddFastEndpoints();
builder.Services.SwaggerDocument(options =>
{
    options.DocumentSettings = settings =>
    {
        settings.Title = "Ideal Weight Nutrition API";
        settings.Version = "v1";
    };
});

// Brotli/Gzip for API JSON, sitemap and robots (applied to anonymous GETs only; see below).
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/problem+json"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

builder.Services.AddCors(options =>
{
    options.AddPolicy("Spa", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? ["http://localhost:4200"];
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            // Let browsers reuse the preflight answer instead of sending OPTIONS before most calls.
            .SetPreflightMaxAge(TimeSpan.FromHours(1));
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // IIS/ANCM is not on loopback-with-known-proxy in every host (shared hosting); trust its headers.
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// Schema checks and seeding cost several remote round trips on every cold start.
// Production turns this off once the schema exists (Database:InitializeOnStartup).
if (app.Configuration.GetValue("Database:InitializeOnStartup", true))
{
    await DatabaseInitializer.InitializeAsync(app.Services, app.Logger, app.Configuration);
}
else
{
    await DatabaseInitializer.WarnAboutMissingScriptsAsync(app.Services, app.Logger);
}

app.UseForwardedHeaders();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    if (exception is OtpSendException otpError)
    {
        // Fallback only: OTP endpoints catch this themselves (see OtpSendErrorResponse).
        await IdealWeightNutrition.Api.Http.OtpSendErrorResponse.WriteResponseAsync(otpError, context, context.RequestAborted);
        return;
    }

    var isBadRequest = exception is InvalidOperationException;
    var status = isBadRequest ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
    context.Response.StatusCode = status;
    var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Status = status,
        Title = isBadRequest ? exception!.Message : "An unexpected error occurred. Please try again later.",
        Detail = isBadRequest ? exception!.Message : null
    };
    await context.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
}));

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// The API host is not a storefront: keep API, Swagger and hub URLs out of search indexes.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api") || path.StartsWithSegments("/swagger") || path.StartsWithSegments("/customer") || path.StartsWithSegments("/hubs"))
    {
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
    await next();
});

// Compress only anonymous GET responses: they carry no secrets, which avoids BREACH-style
// attacks on authenticated responses (tokens, personal data) served over HTTPS.
app.UseWhen(
    context => HttpMethods.IsGet(context.Request.Method)
        && !context.Request.Headers.ContainsKey("Authorization")
        && !context.Request.Path.StartsWithSegments("/hubs"),
    branch => branch.UseResponseCompression());

app.UseSerilogRequestLogging();
app.UseCors("Spa");
// Media first: images/videos must not use up the per-IP API rate limit.
app.UseLegacyMediaStaticFiles();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();
app.UseOutputCache();

app.MapGet("/sitemap.xml", async (ISeoService seo, CancellationToken ct) =>
{
    var xml = await seo.GenerateSitemapXmlAsync(ct);
    return Results.Content(xml, "application/xml", Encoding.UTF8);
}).AllowAnonymous().CacheOutput("PublicRead");

app.MapGet("/robots.txt", (ISeoService seo) =>
    Results.Content(seo.GenerateRobotsTxt(), "text/plain", Encoding.UTF8)).AllowAnonymous();

app.MapExternalAuthEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/", () => Results.Redirect("/swagger")).AllowAnonymous();
}

app.UseFastEndpoints(config => config.Endpoints.RoutePrefix = "api");
app.UseSwaggerGen();
app.MapHub<NotificationHub>("/hubs/notifications").RequireAuthorization();

app.Lifetime.ApplicationStarted.Register(() =>
{
    var swaggerBase = app.Urls.FirstOrDefault(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        ?? app.Urls.FirstOrDefault()
        ?? "https://localhost:7128";
    var baseUrl = swaggerBase.TrimEnd('/');
    app.Logger.LogInformation("Swagger UI: {Url}/swagger", baseUrl);
    app.Logger.LogInformation("Health check: {Url}/api/health", baseUrl);
    app.Logger.LogInformation("Sitemap: {Url}/sitemap.xml", baseUrl);

    var smtpHost = app.Configuration["Smtp:Host"];
    var smtpUser = app.Configuration["Smtp:Username"];
    var smtpPassword = app.Configuration["Smtp:Password"];
    if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(smtpUser) || string.IsNullOrWhiteSpace(smtpPassword))
    {
        app.Logger.LogWarning(
            "SMTP is not fully configured (Smtp:Host, Smtp:Username, Smtp:Password). Emails will be logged only.");
    }
});

app.Run();
