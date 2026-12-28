using ClientExpiryReminder.API.Helpers;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ClientExpiryReminder.API.Services.Notifications;

/// <param name="IncludeFooter">False when the message already ends with the company's address.</param>
public sealed record EmailMessage(
    IReadOnlyList<string> To, string Subject, string TextBody, string? HtmlBody = null, bool IncludeFooter = true);

public interface IEmailSender
{
    /// <summary>True when SMTP (or a pickup folder) is configured.</summary>
    bool IsConfigured { get; }

    /// <summary>True in development when e-mails are saved as files instead of being delivered.</summary>
    bool SavesToPickupFolder { get; }

    /// <summary>Sends the message or throws; the caller records the failure.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>SMTP sender (MailKit). Opens one connection per message; volumes are a few dozen a day.</summary>
public sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    IOptions<CompanyOptions> companyOptions,
    IHostEnvironment environment,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly SmtpOptions _options = options.Value;
    private readonly CompanyOptions _company = companyOptions.Value;

    /// <summary>A relative pickup folder is resolved against the application folder.</summary>
    private string PickupDirectory => Path.Combine(environment.ContentRootPath, _options.PickupDirectory!);

    public bool IsConfigured => _options.IsConfigured;

    public bool SavesToPickupFolder => _options.UsesPickupDirectory;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Email is not configured on the server (Smtp:Host and Smtp:FromAddress).");
        if (message.To.Count == 0)
            throw new InvalidOperationException("The email has no recipients.");

        var mime = BuildMessage(message);

        if (_options.UsesPickupDirectory)
        {
            Directory.CreateDirectory(PickupDirectory);
            var path = Path.Combine(PickupDirectory,$"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.eml");
            await mime.WriteToAsync(path, cancellationToken);
            logger.LogInformation("Email written to pickup folder {Path} ({Subject})", path, message.Subject);
            return;
        }

        using var client = new SmtpClient
        {
            Timeout = _options.TimeoutSeconds * 1000,
            CheckCertificateRevocation = _options.CheckCertificateRevocation,
        };
        await client.ConnectAsync(_options.Host!, _options.Port, ParseSecurity(_options.Security), cancellationToken);
        if (!string.IsNullOrWhiteSpace(_options.UserName))
            await client.AuthenticateAsync(_options.UserName, _options.Password ?? string.Empty, cancellationToken);
        await client.SendAsync(new SendRequest(mime), cancellationToken); // MailKit 5 API
        await client.DisconnectAsync(quit: true, cancellationToken);
    }

    private MimeMessage BuildMessage(EmailMessage message)
    {
        var from = _options.FromAddress ?? "reminders@localhost";
        var mime = new MimeMessage { Subject = message.Subject };
        mime.From.Add(new MailboxAddress(_options.FromName, from));
        foreach (var to in message.To)
            mime.To.Add(MailboxAddress.Parse(to));

        // Every email carries the company's header (logo, name) and, unless it has its own, the footer (address, GSTIN).
        var builder = new BodyBuilder { TextBody = EmailLayout.WrapText(message.TextBody, _company, message.IncludeFooter) };
        var logoPath = string.IsNullOrWhiteSpace(_company.LogoPath)
            ? null
            : Path.Combine(environment.ContentRootPath, _company.LogoPath);
        var hasLogo = logoPath is not null && File.Exists(logoPath);
        if (hasLogo)
        {
            var logo = builder.LinkedResources.Add(logoPath!);
            logo.ContentId = EmailLayout.LogoContentId;
        }
        builder.HtmlBody = EmailLayout.WrapHtml(message.HtmlBody, message.TextBody, _company, hasLogo, message.IncludeFooter);

        mime.Body = builder.ToMessageBody();
        return mime;
    }

    private static SecureSocketOptions ParseSecurity(string? value) =>
        Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out var parsed) ? parsed : SecureSocketOptions.Auto;
}
