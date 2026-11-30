using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ems.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Ems.Api.IntegrationTests;

public class AccountJourney
{
    sealed class Inbox : IEmailSender
    {
        public string? Code { get; private set; }

        public Task SendResetAsync(string address, string code)
        {
            Code = code;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task RegisterLoginRotateRevokeAndReset()
    {
        var db = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        var inbox = new Inbox();
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Development");
                if (Environment.GetEnvironmentVariable("EMS_TEST_SQL") is string sql)
                    b.UseSetting("ConnectionStrings:SqlServer", sql);
                b.UseSetting("ConnectionStrings:Demo", "Data Source=" + db + ";Pooling=False");
                foreach (var role in new[] { "SuperAdmin", "Organiser" })
                {
                    b.UseSetting($"Seed:{role}:Email", role + "@example.org");
                    b.UseSetting($"Seed:{role}:Password", "Role-demoPass42!");
                }
                b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(inbox));
            });
            using var client = factory.CreateClient();
            async Task<JsonElement> Login(string password)
            {
                var res = await client.PostAsJsonAsync(
                    "/api/v1/auth/login",
                    new { email = "demo@example.org", password }
                );
                res.EnsureSuccessStatusCode();
                return await res.Content.ReadFromJsonAsync<JsonElement>();
            }
            async Task<HttpStatusCode> Post(string path, object body) =>
                (await client.PostAsJsonAsync("/api/v1/auth/" + path, body)).StatusCode;
            foreach (
                var (role, route) in new[] { ("SuperAdmin", "admin"), ("Organiser", "organiser") }
            )
            {
                var privileged = await client.PostAsJsonAsync(
                    "/api/v1/auth/login",
                    new { email = role + "@example.org", password = "Role-demoPass42!" }
                );
                privileged.EnsureSuccessStatusCode();
                var jwt = await privileged.Content.ReadFromJsonAsync<JsonElement>();
                client.DefaultRequestHeaders.Authorization = new(
                    "Bearer",
                    jwt.GetProperty("accessToken").GetString()
                );
                Assert.Equal(
                    HttpStatusCode.OK,
                    (await client.GetAsync("/api/v1/" + route + "/access")).StatusCode
                );
            }
            client.DefaultRequestHeaders.Authorization = null;
            var email = "demo@example.org";
            var password = "Workshop-pass42!";
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
            Assert.Equal(
                HttpStatusCode.OK,
                (await client.GetAsync("/swagger/v1/swagger.json")).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (await client.GetAsync("/api/v1/me")).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Created,
                await Post(
                    "register",
                    new
                    {
                        fullName = "Demo",
                        email,
                        password,
                        role = "SuperAdmin",
                    }
                )
            );
            Assert.Equal(
                HttpStatusCode.BadRequest,
                await Post(
                    "register",
                    new
                    {
                        fullName = "Demo",
                        email,
                        password,
                    }
                )
            );
            var first = await Login(password);
            client.DefaultRequestHeaders.Authorization = new(
                "Bearer",
                first.GetProperty("accessToken").GetString()
            );
            Assert.Equal(
                HttpStatusCode.OK,
                (await client.GetAsync("/api/v1/participant/access")).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await client.GetAsync("/api/v1/admin/access")).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await client.GetAsync("/api/v1/organiser/access")).StatusCode
            );
            (
                await client.PutAsJsonAsync(
                    "/api/v1/me",
                    new { fullName = "Updated", phone = "+1 202-555-0103" }
                )
            ).EnsureSuccessStatusCode();
            Assert.Equal(
                "Updated",
                (await client.GetFromJsonAsync<JsonElement>("/api/v1/me"))
                    .GetProperty("fullName")
                    .GetString()
            );
            var refreshToken = first.GetProperty("refreshToken").GetString();
            var rotated = await client.PostAsJsonAsync(
                "/api/v1/auth/refresh",
                new { refreshToken }
            );
            rotated.EnsureSuccessStatusCode();
            var second = await rotated.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.Unauthorized, await Post("refresh", new { refreshToken }));
            var newest = new { refreshToken = second.GetProperty("refreshToken").GetString() };
            Assert.Equal(HttpStatusCode.NoContent, await Post("logout", newest));
            Assert.Equal(HttpStatusCode.Unauthorized, await Post("refresh", newest));
            Assert.Equal(HttpStatusCode.Accepted, await Post("forgot-password", new { email }));
            var newPassword = "Updated-workshop42!";
            Assert.Equal(
                HttpStatusCode.NoContent,
                await Post(
                    "reset-password",
                    new
                    {
                        email,
                        token = inbox.Code,
                        newPassword,
                    }
                )
            );
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (await client.GetAsync("/api/v1/me")).StatusCode
            );
            Assert.Equal(HttpStatusCode.Unauthorized, await Post("login", new { email, password }));
            await Login(newPassword);
        }
        finally
        {
            File.Delete(db);
        }
    }
}
