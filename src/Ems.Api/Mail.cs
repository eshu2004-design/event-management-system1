using System.Net;
using System.Net.Mail;
using Ems.Application;

namespace Ems.Api;

public sealed class ResetMail(
    IConfiguration config,
    IWebHostEnvironment env,
    ILogger<ResetMail> log
) : IEmailSender
{
    public async Task SendResetAsync(string address, string code)
    {
        var host = config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host) && env.IsDevelopment())
        {
            log.LogInformation("Local reset mail for {Recipient}: {Code}", address, code);
            return;
        }
        using var client = new SmtpClient(
            host ?? throw new InvalidOperationException("Configure SMTP."),
            config.GetValue("Smtp:Port", 587)
        );
        client.EnableSsl = config.GetValue("Smtp:Tls", true);
        if (config["Smtp:User"] is string user)
            client.Credentials = new NetworkCredential(user, config["Smtp:Password"]);
        using var message = new MailMessage(
            config["Smtp:From"] ?? "events@localhost",
            address,
            "XYZ Events password reset",
            code
        );
        await client.SendMailAsync(message);
    }
}
