using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Ems.Application;
using Ems.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Ems.Api;

public static class Accounts
{
    static IResult Errors(IdentityResult result) =>
        Results.ValidationProblem(
            result
                .Errors.GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray())
        );

    static Task<Account?> Current(ClaimsPrincipal principal, UserManager<Account> users) =>
        users.FindByIdAsync(principal.FindFirstValue("sub")!);

    public static void MapAccounts(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1")
            .AddEndpointFilter(
                async (ctx, next) =>
                {
                    foreach (
                        var arg in ctx.Arguments.Where(a =>
                            a?.GetType().Namespace == "Ems.Application"
                        )
                    )
                    {
                        var failures = new List<ValidationResult>();
                        if (
                            !Validator.TryValidateObject(
                                arg!,
                                new ValidationContext(arg!),
                                failures,
                                true
                            )
                        )
                            return Results.ValidationProblem(
                                new Dictionary<string, string[]>
                                {
                                    ["input"] = failures.Select(x => x.ErrorMessage!).ToArray(),
                                }
                            );
                    }
                    return await next(ctx);
                }
            );
        var auth = api.MapGroup("/auth").RequireRateLimiting("auth");
        auth.MapPost(
                "/register",
                async (Registration input, UserManager<Account> users, Database db) =>
                {
                    await using var tx = await db.Database.BeginTransactionAsync();
                    var user = new Account
                    {
                        UserName = input.Email.Trim(),
                        Email = input.Email.Trim(),
                        FullName = input.FullName.Trim(),
                    };
                    var created = await users.CreateAsync(user, input.Password);
                    if (!created.Succeeded)
                        return Errors(created);
                    var role = await users.AddToRoleAsync(user, Roles.Participant);
                    if (!role.Succeeded)
                        return Errors(role);
                    await tx.CommitAsync();
                    return Results.Created("/api/v1/me", new { user.Id });
                }
            )
            .AllowAnonymous();
        auth.MapPost(
                "/login",
                async (
                    Credentials input,
                    UserManager<Account> users,
                    SignInManager<Account> signIn,
                    Tokens tokens
                ) =>
                {
                    var user = await users.FindByEmailAsync(input.Email.Trim());
                    if (
                        user is null
                        || !user.IsActive
                        || !(
                            await signIn.CheckPasswordSignInAsync(user, input.Password, true)
                        ).Succeeded
                    )
                        return Results.Unauthorized();
                    return Results.Ok(await tokens.Issue(user));
                }
            )
            .AllowAnonymous();
        auth.MapPost(
                "/refresh",
                async (
                    RefreshRequest input,
                    Database db,
                    UserManager<Account> users,
                    Tokens tokens
                ) =>
                {
                    var hash = Tokens.Hash(input.RefreshToken);
                    await using var tx = await db.Database.BeginTransactionAsync();
                    var session = await db
                        .Sessions.AsNoTracking()
                        .SingleOrDefaultAsync(s => s.Hash == hash);
                    if (session is null || session.ExpiresUtc <= DateTime.UtcNow)
                        return Results.Unauthorized();
                    if (await db.Sessions.Where(s => s.Hash == hash).ExecuteDeleteAsync() != 1)
                        return Results.Unauthorized();
                    var user = await users.FindByIdAsync(session.UserId);
                    if (
                        user is null
                        || !user.IsActive
                        || user.SecurityStamp != session.SecurityStamp
                    )
                        return Results.Unauthorized();
                    var reply = await tokens.Issue(user);
                    await tx.CommitAsync();
                    return Results.Ok(reply);
                }
            )
            .AllowAnonymous();
        auth.MapPost(
            "/logout",
            async (RefreshRequest input, ClaimsPrincipal principal, Database db) =>
            {
                var id = principal.FindFirstValue("sub");
                var hash = Tokens.Hash(input.RefreshToken);
                await db.Sessions.Where(s => s.Hash == hash && s.UserId == id).ExecuteDeleteAsync();
                return Results.NoContent();
            }
        );
        auth.MapPost(
                "/forgot-password",
                async (EmailRequest input, UserManager<Account> users, IEmailSender mail,
                    IConfiguration config, IWebHostEnvironment env) =>
                {
                    if (mail is ResetMail && !env.IsDevelopment()
                        && string.IsNullOrWhiteSpace(config["Smtp:Host"]))
                        return Results.Problem(statusCode: 503,
                            detail: "Password reset email is unavailable. Contact the event administrator.");
                    var user = await users.FindByEmailAsync(input.Email.Trim());
                    if (user is { IsActive: true })
                        await mail.SendResetAsync(
                            user.Email!,
                            await users.GeneratePasswordResetTokenAsync(user)
                        );
                    return Results.Accepted();
                }
            )
            .AllowAnonymous();
        auth.MapPost("/reset-password", async (ResetRequest input, UserManager<Account> users) =>
            {
                var user = await users.FindByEmailAsync(input.Email.Trim());
                if (user is null)
                    return Results.BadRequest();
                var result = await users.ResetPasswordAsync(user, input.Token, input.NewPassword);
                return result.Succeeded ? Results.NoContent() : Errors(result);
            })
            .AllowAnonymous();
        api.MapGet("/me", async (ClaimsPrincipal principal, UserManager<Account> users) =>
        {
            var user = (await Current(principal, users))!;
            return Results.Ok(
                new
                {
                    user.FullName,
                    user.Email,
                    phone = user.PhoneNumber,
                    roles = await users.GetRolesAsync(user),
                }
            );
        });
        api.MapPut(
            "/me",
            async (ProfileEdit input, ClaimsPrincipal principal, UserManager<Account> users) =>
            {
                var user = (await Current(principal, users))!;
                user.FullName = input.FullName.Trim();
                user.PhoneNumber = input.Phone;
                var result = await users.UpdateAsync(user);
                return result.Succeeded ? Results.NoContent() : Errors(result);
            }
        );
        api.MapPut(
            "/me/password",
            async (PasswordEdit input, ClaimsPrincipal principal, UserManager<Account> users) =>
            {
                var user = (await Current(principal, users))!;
                var result = await users.ChangePasswordAsync(
                    user,
                    input.CurrentPassword,
                    input.NewPassword
                );
                return result.Succeeded ? Results.NoContent() : Errors(result);
            }
        );
        foreach (
            var (path, role) in new[]
            {
                ("admin", Roles.SuperAdmin),
                ("organiser", Roles.Organiser),
                ("participant", Roles.Participant),
            }
        )
            api.MapGet("/" + path + "/access", () => new { role }).RequireAuthorization(role);
    }
}
