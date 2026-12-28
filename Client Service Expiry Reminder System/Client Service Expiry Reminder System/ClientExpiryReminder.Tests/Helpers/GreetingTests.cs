using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.Tests.Helpers;

public class GreetingScheduleTests
{
    private static readonly TimeOnly NineAm = new(9, 0);
    private static DateOnly D(string date) => DateOnly.Parse(date);

    [Theory]
    [InlineData("2027-01-01", true, "2026-12-28", "2027-01-01")]  // still to come
    [InlineData("2027-01-01", true, "2027-01-01", "2027-01-01")]  // today counts
    [InlineData("2027-01-01", true, "2027-01-02", "2028-01-01")]  // passed: next year
    [InlineData("2026-11-08", false, "2026-12-28", null)]         // a moving date is not guessed
    [InlineData("2028-02-29", true, "2028-03-01", "2029-02-28")]  // leap day
    public void NextDate(string date, bool yearly, string today, string? expected) =>
        Assert.Equal(expected is null ? null : D(expected), GreetingSchedule.NextDate(D(date), yearly, D(today)));

    [Theory]
    [InlineData("2027-01-01T08:59", null, false)]          // before the run time
    [InlineData("2027-01-01T09:00", null, true)]
    [InlineData("2027-01-01T23:59", "2026-01-01", true)]   // last year's send does not count
    [InlineData("2027-01-01T09:01", "2027-01-01", false)]  // once a day
    [InlineData("2027-01-02T09:00", null, false)]          // never late
    public void IsDue(string localNow, string? lastSent, bool expected) =>
        Assert.Equal(expected, GreetingSchedule.IsDue(DateTime.Parse(localNow), NineAm, D("2027-01-01"), true,
            lastSent is null ? null : D(lastSent)));

    [Theory]
    [InlineData("2027-01-01", true, "2026-12-28", 2027)]   // sent early by hand
    [InlineData("2027-01-01", true, "2027-01-03", 2027)]   // sent late by hand
    [InlineData("2020-12-25", true, "2026-12-28", 2026)]
    [InlineData("2020-11-14", false, "2026-11-08", 2026)]  // an old date that was never updated
    [InlineData(null, false, "2026-12-28", 2026)]
    public void YearFor(string? date, bool yearly, string today, int expected) =>
        Assert.Equal(expected, GreetingSchedule.YearFor(date is null ? null : D(date), yearly, D(today)));
}

public class GreetingTemplateTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    [Fact]
    public void New_year_greeting_names_the_client_and_the_coming_year()
    {
        var content = GreetingTemplate.Build(GreetingTemplate.NewYear(Today), "ABC Industries", Today);

        Assert.Equal("Happy New Year 2027 from ALEP Environmental Services", content.Title);
        Assert.Contains("Dear ABC Industries,", content.Message);
        Assert.Contains("As 2027 begins", content.HtmlBody);
        Assert.DoesNotContain("{", content.Message);
        Assert.False(GreetingTemplate.NewYear(Today).AutoSend);
    }

    [Theory]
    [InlineData(GreetingTheme.NewYear)]
    [InlineData(GreetingTheme.Festival)]
    [InlineData(GreetingTheme.Nature)]
    [InlineData(GreetingTheme.Simple)]
    public void Banner_holds_only_the_heading_text(GreetingTheme theme)
    {
        var greeting = new Greeting { Subject = "Hi", Heading = "Happy Diwali", Message = "Dear {client},", Theme = theme };

        var html = GreetingTemplate.Build(greeting, "ABC", Today).HtmlBody!;
        var banner = html[..html.IndexOf("</table>", StringComparison.Ordinal)];

        Assert.Equal("Happy Diwali", System.Text.RegularExpressions.Regex.Replace(banner, "<[^>]*>", "").Trim());
        Assert.DoesNotContain("<img", banner);
    }

    [Fact]
    public void Text_is_html_encoded_and_client_names_are_not_treated_as_placeholders()
    {
        var greeting = new Greeting { Subject = "Hi", Heading = "<b>Hi</b>", Message = "Dear {client},\nline two\n\nnext" };

        var html = GreetingTemplate.Build(greeting, "A&B <{year}>", Today).HtmlBody!;

        Assert.Contains("&lt;b&gt;Hi&lt;/b&gt;", html);
        Assert.Contains("Dear A&amp;B &lt;{year}&gt;,<br>line two</p>", html);
    }

    [Theory]
    [InlineData("Dear {name},", false)]
    [InlineData("Dear {client}, {year}", true)]
    public void Unknown_placeholders_are_refused(string message, bool valid)
    {
        var request = new GreetingSaveRequest { Name = "Diwali", Subject = "S", Heading = "H", Message = message };

        Assert.Equal(valid, Validator.TryValidateObject(request, new ValidationContext(request), [], validateAllProperties: true));
    }

    [Fact]
    public void Automatic_sending_needs_a_date()
    {
        var request = new GreetingSaveRequest { Name = "Diwali", Subject = "S", Heading = "H", Message = "M", AutoSend = true };

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], validateAllProperties: true));
    }
}
