using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace ClientExpiryReminder.Tests.Helpers;

public class EmailLayoutTests
{
    private static readonly CompanyOptions Company = new()
    {
        Name = "ALEP Environmental Services",
        Gstin = "24AAPFK6669L1ZJ",
        AddressLines = ["1316, Fortune Business Hub, Nr. Science City Road, Sola,", "Ahmedabad – 380060 Gujarat, India."]
    };

    [Fact]
    public void Text_emails_end_with_the_company_signature()
    {
        var text = EmailLayout.WrapText("Dear ABC,\n\nYour CTE expires soon.\n\nRegards,", Company);

        Assert.Equal(
            "Dear ABC,\n\nYour CTE expires soon.\n\nRegards,\n\n--\nALEP Environmental Services\n" +
            "1316, Fortune Business Hub, Nr. Science City Road, Sola,\nAhmedabad – 380060 Gujarat, India.\n" +
            "GSTIN: 24AAPFK6669L1ZJ",
            text);
    }

    [Fact]
    public void Address_from_settings_replaces_the_default_instead_of_being_added_to_it()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Company:AddressLines:0"] = "Line one,",
                ["Company:AddressLines:1"] = "Line two."
            })
            .Build();
        var bound = new CompanyOptions();
        ConfigurationBinder.Bind(configuration.GetSection(CompanyOptions.SectionName), bound);

        Assert.Equal(["Line one,", "Line two."], bound.AddressLines);
    }

    [Fact]
    public void Html_emails_get_the_logo_header_and_address_footer()
    {
        var html = EmailLayout.WrapHtml("<p>Dear <b>ABC</b></p>", "Dear ABC", Company, hasLogo: true);

        Assert.Contains("cid:company-logo", html);
        Assert.Contains("ALEP ENVIRONMENTAL SERVICES", html);           // header
        Assert.Contains("<p>Dear <b>ABC</b></p>", html);               // the message itself, unchanged
        Assert.Contains("1316, Fortune Business Hub", html);           // footer
        Assert.Contains("GSTIN: 24AAPFK6669L1ZJ", html);
    }

    [Fact]
    public void Footer_is_left_out_when_the_message_has_its_own()
    {
        var html = EmailLayout.WrapHtml("<p>Dear ABC</p>", "Dear ABC", Company, hasLogo: true, includeFooter: false);
        var text = EmailLayout.WrapText("Dear ABC\n", Company, includeFooter: false);

        Assert.Contains("ALEP ENVIRONMENTAL SERVICES", html);           // the header stays
        Assert.DoesNotContain("Fortune Business Hub", html);
        Assert.DoesNotContain("GSTIN", html);
        Assert.Equal("Dear ABC", text);
    }

    [Fact]
    public void Plain_text_only_emails_are_html_encoded_and_have_no_logo_when_it_is_missing()
    {
        var html = EmailLayout.WrapHtml(null, "Line <1>\nLine 2", Company, hasLogo: false);

        Assert.Contains("<p>Line &lt;1&gt;<br>Line 2</p>", html);
        Assert.DoesNotContain("cid:", html);
    }

    [Fact]
    public async Task Sent_emails_carry_the_branding_and_the_embedded_logo()
    {
        var root = Directory.CreateTempSubdirectory("email-layout-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Assets"));
            await File.WriteAllBytesAsync(Path.Combine(root, "Assets", "company-logo.png"), [0x89, 0x50, 0x4E, 0x47]);
            var sender = new SmtpEmailSender(
                Options.Create(new SmtpOptions { Host = "localhost", FromAddress = "reminders@example.com", PickupDirectory = "mail" }),
                Options.Create(Company),
                new TestHostEnvironment(root),
                NullLogger<SmtpEmailSender>.Instance);

            await sender.SendAsync(new EmailMessage(["client@example.com"], "Renewal reminder", "Dear ABC,\n\nRegards,", "<p>Dear ABC</p>"));

            var file = Assert.Single(Directory.GetFiles(Path.Combine(root, "mail"), "*.eml"));
            var mime = await MimeMessage.LoadAsync(file);
            Assert.Equal("ALEP Environmental Services", mime.From.Mailboxes.Single().Name);
            Assert.EndsWith("GSTIN: 24AAPFK6669L1ZJ", mime.TextBody);
            Assert.Contains("cid:company-logo", mime.HtmlBody);
            Assert.Contains(mime.BodyParts, p => p.ContentId == "company-logo");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class TestHostEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
