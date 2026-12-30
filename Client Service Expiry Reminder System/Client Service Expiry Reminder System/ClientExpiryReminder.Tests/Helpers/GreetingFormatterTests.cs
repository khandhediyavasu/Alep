using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.Tests.Helpers;

public class GreetingFormatterTests
{
    private static string Html(string message) =>
        GreetingFormatter.ToHtml(message, text => text).Replace(" style=\"margin:0 0 14px\"", "").Replace(" style=\"margin:0 0 14px;padding-left:24px\"", "");

    [Theory]
    [InlineData("a **b c** d", "a <b>b c</b> d")]
    [InlineData("*a*", "<i>a</i>")]
    [InlineData("__a__", "<u>a</u>")]
    [InlineData("~~a~~", "<s>a</s>")]
    [InlineData("***a***", "<b><i>a</i></b>")]
    [InlineData("__~~***a***~~__", "<u><s><b><i>a</i></b></s></u>")]
    [InlineData("**a *b***", "<b>a <i>b</i></b>")]
    [InlineData("*a **b** c*", "<i>a <b>b</b> c</i>")]
    [InlineData("**a** and **b**", "<b>a</b> and <b>b</b>")]
    public void Marks_become_tags(string message, string expected) => Assert.Equal($"<p>{expected}</p>", Html(message));

    [Theory]
    [InlineData("5 * 3 * 2 = 30")]
    [InlineData("my_first_name@x.com")]
    [InlineData("a ** b ** c")]
    [InlineData("**not closed")]
    [InlineData("____")]
    [InlineData("****")]
    public void Other_text_is_left_alone(string message) => Assert.Equal($"<p>{message}</p>", Html(message));

    [Fact]
    public void Lists_and_paragraphs()
    {
        Assert.Equal("<p>We offer:</p><ul><li><b>CTE</b></li><li>CCA</li></ul><p>Thanks<br>ALEP</p>",
            Html("We offer:\n- **CTE**\n- CCA\n\nThanks\nALEP"));
        Assert.Equal("<ol start=\"1\"><li>One</li><li>Two</li></ol>", Html("1. One\n2. Two"));
    }

    [Fact]
    public void Typed_html_is_encoded() =>
        Assert.Equal("<p><b>&lt;script&gt;</b></p>", Html("**<script>**"));

    [Fact]
    public void Email_has_the_formatting_and_plain_text_has_no_marks()
    {
        var greeting = new Greeting { Subject = "S", Heading = "H", Message = "Dear **{client}**,\n- __{year}__" };

        var content = GreetingTemplate.Build(greeting, "A*B* & Co", new DateOnly(2026, 12, 28));

        Assert.Contains("Dear <b>A*B* &amp; Co</b>,", content.HtmlBody);
        Assert.Contains("<li><u>2026</u></li>", content.HtmlBody);
        Assert.Equal("H\n\nDear A*B* & Co,\n- 2026", content.Message);
    }
}
