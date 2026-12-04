using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Ems.Api;
using Ems.Application;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var dev = builder.Environment.IsDevelopment();
builder.Host.UseSerilog((_, log) => log.Enrich.FromLogContext().WriteTo.Console());
var connection = config.GetConnectionString("SqlServer");
// Explicit single-instance Azure capstone mode. Keep production auth and mail policies.
var hostedEvaluation = config.GetValue<bool>("Evaluation:SingleInstance")
    && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"))
    && string.IsNullOrWhiteSpace(connection);
if (hostedEvaluation)
{
    connection = null;
    const string path = "/home/venueflow.db";
    // Pre-create the file so EF does not enable WAL on a network share.
    using var file = File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
    config["ConnectionStrings:Demo"] = $"Data Source={path};Pooling=False";
}
if (!dev && !hostedEvaluation && string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Configure ConnectionStrings__SqlServer.");
builder.Services.AddDbContext<Database>(o =>
{
    if (!string.IsNullOrEmpty(connection))
        o.UseSqlServer(connection);
    else
        o.UseSqlite(config.GetConnectionString("Demo") ?? "Data Source=ems-demo.db");
});
builder
    .Services.AddIdentityCore<Account>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 10;
        o.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<Database>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
var key =
    config["Jwt:Key"] is string secret ? Encoding.UTF8.GetBytes(secret)
    : dev ? RandomNumberGenerator.GetBytes(48)
    : throw new InvalidOperationException("Configure Jwt__Key.");
if (key.Length < 32)
    throw new InvalidOperationException("JWT key requires at least 32 bytes.");
var settings = new TokenSettings("xyz-events", "ems-api", new SymmetricSecurityKey(key));
builder.Services.AddSingleton(settings);
builder.Services.AddScoped<Tokens>();
builder.Services.AddScoped<IEmailSender, ResetMail>();
builder
    .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = settings.Key,
            RoleClaimType = "role",
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(15),
        };
        o.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal!;
                var id = principal.FindFirst("sub")?.Value;
                var user = id is null
                    ? null
                    : await context
                        .HttpContext.RequestServices.GetRequiredService<UserManager<Account>>()
                        .FindByIdAsync(id);
                if (
                    user is null
                    || !user.IsActive
                    || user.SecurityStamp != principal.FindFirst("stamp")?.Value
                )
                    context.Fail("Session expired.");
            },
        };
    });
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("Manage", p => p.RequireRole(Roles.SuperAdmin, Roles.Organiser));
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    foreach (var role in new[] { Roles.Participant, Roles.Organiser, Roles.SuperAdmin })
        o.AddPolicy(role, p => p.RequireRole(role));
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
            }
        )
    );
});
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealth>("database");
builder.Services.AddCors(o =>
    o.AddDefaultPolicy(p =>
        p.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod()
    )
);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new() { Title = "Venueflow · Foundation API", Version = "v1" });
    o.AddSecurityDefinition(
        "Bearer",
        new()
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        }
    );
    o.AddSecurityRequirement(
        new()
        {
            [
                new()
                {
                    Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
                }
            ] = Array.Empty<string>(),
        }
    );
});
var app = builder.Build();
app.Use(
    async (ctx, next) =>
    {
        ctx.Response.Headers["X-Correlation-ID"] = ctx.TraceIdentifier;
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers.CacheControl = "no-store";
        using (Serilog.Context.LogContext.PushProperty("CorrelationId", ctx.TraceIdentifier))
            await next();
    }
);
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
if (!dev)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
if (dev)
{
    app.UseCors();

    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapOperations();
app.MapAccounts();
await Bootstrap.Initialize(app);
await app.RunAsync();

public partial class Program { }
