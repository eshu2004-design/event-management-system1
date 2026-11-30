using Ems.Application;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Ems.Api;

public sealed class DatabaseHealth(IServiceScopeFactory factory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext ctx,
        CancellationToken token = default
    )
    {
        using var scope = factory.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<Database>()
            .Database.CanConnectAsync(token)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}

public static class Bootstrap
{
    public static async Task Initialize(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Database>();
        if (db.Database.IsSqlServer())
            await db.Database.MigrateAsync();
        else
            await db.Database.EnsureCreatedAsync();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var name in new[] { Roles.SuperAdmin, Roles.Organiser, Roles.Participant })
            if (!await roles.RoleExistsAsync(name))
                Check(await roles.CreateAsync(new(name)));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        foreach (var role in new[] { Roles.SuperAdmin, Roles.Organiser })
        {
            var email = app.Configuration[$"Seed:{role}:Email"];
            var password = app.Configuration[$"Seed:{role}:Password"];
            if (email is null && password is null)
                continue;
            if (email is null || password is null)
                throw new InvalidOperationException("Both seed settings are required.");
            await using var tx = await db.Database.BeginTransactionAsync();
            var existing = await users.FindByEmailAsync(email);
            if (existing is null)
            {
                var user = new Account
                {
                    UserName = email,
                    Email = email,
                    FullName = role,
                };
                Check(await users.CreateAsync(user, password));
                Check(await users.AddToRoleAsync(user, role));
            }
            else if (!await users.IsInRoleAsync(existing, role))
                throw new InvalidOperationException("Seed address belongs to another role.");
            await tx.CommitAsync();
        }
        if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Demo:SeedEvents")
            && app.Configuration["Seed:Organiser:Email"] is string owner && !await db.Set<Ems.Domain.Event>().AnyAsync())
        {
            var organiser = await users.FindByEmailAsync(owner);
            var now = DateTimeOffset.UtcNow;
            var samples = new[] {
                ("Design Systems Workshop", "Studio 3 · Bengaluru", "Build a reusable component library in a hands-on afternoon session.", 3, 24),
                ("Cloud Engineering Forum", "Convention Hall · Hyderabad", "Hear from platform teams and discuss practical architecture decisions.", 1, 60),
                ("Open Source Sprint", "Innovation Lab · Pune", "Work with maintainers on your first contribution.", 5, 16)
            };
            var day = 7;
            foreach (var (title, venue, description, category, capacity) in samples)
            {
                var start = now.AddDays(day++);
                var item = new Ems.Domain.Event(title, organiser!.Id, category, start, start.AddHours(3), start.AddHours(-1), capacity)
                    { Venue = venue, Description = description };
                item.Publish(now);
                db.Add(item);
            }
            await db.SaveChangesAsync();
        }
    }

    static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                string.Join(", ", result.Errors.Select(e => e.Code))
            );
    }
}
