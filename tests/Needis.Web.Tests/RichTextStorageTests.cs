using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Content;
using Xunit;

namespace Needis.Web.Tests;

public class RichTextStorageTests
{
    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Theory]
    [InlineData("<p>Hello <strong>world</strong></p>", "<p>Hello <strong>world</strong></p>")]
    [InlineData("<ul><li>One</li><li>Two</li></ul>", "<ul><li>One</li><li>Two</li></ul>")]
    [InlineData("<h2>Title</h2><p>Body</p>", "<h2>Title</h2><p>Body</p>")]
    [InlineData("plain text with a < b and 5 < 6", "plain text with a < b and 5 < 6")]
    [InlineData("**markdown** - kept\n- item", "**markdown** - kept\n- item")]
    [InlineData("<p onclick=\"x()\">Hi</p><script>alert(1)</script>", "<p>Hi</p>")]
    [InlineData("<img src=x onerror=alert(1)>Hello", "Hello")]
    [InlineData("<a href=\"javascript:alert(1)\">go</a>", "<a rel=\"noopener noreferrer\">go</a>")]
    [InlineData("<iframe src=\"//evil\"></iframe><p>ok</p>", "<p>ok</p>")]
    [InlineData("<svg onload=alert(1)></svg>text", "text")]
    [InlineData("<style>body{display:none}</style><p style=\"x\">a</p>", "<p>a</p>")]
    public void Sanitize_cases(string input, string expected) => Assert.Equal(expected, RichTextStorage.Sanitize(input));

    [Fact]
    public void Sanitize_keeps_safe_links() =>
        Assert.Equal("<a href=\"https://example.com\" rel=\"noopener noreferrer\">x</a>",
            RichTextStorage.Sanitize("<a href=\"https://example.com\" target=\"_blank\">x</a>"));

    [Fact]
    public async Task Saving_any_rich_entity_sanitizes_every_listed_field()
    {
        var db = NewDb();
        const string bad = "<p>ok</p><script>alert(1)</script>";
        db.SiteTexts.Add(new SiteText { Key = "k", TextEN = bad, TextTH = bad });
        db.StaffProfiles.Add(new StaffProfile { BiographyEN = bad, AchievementTH = bad });
        db.AboutSections.Add(new AboutSection { DescriptionEN = bad });
        await db.SaveChangesAsync();
        Assert.Equal("<p>ok</p>", (await db.SiteTexts.SingleAsync()).TextEN);
        Assert.Equal("<p>ok</p>", (await db.SiteTexts.SingleAsync()).TextTH);
        var s = await db.StaffProfiles.SingleAsync();
        Assert.Equal("<p>ok</p>", s.BiographyEN); Assert.Equal("<p>ok</p>", s.AchievementTH);
        Assert.Equal("<p>ok</p>", (await db.AboutSections.SingleAsync()).DescriptionEN);
    }

    [Fact]
    public async Task Update_path_is_sanitized_and_untouched_legacy_rows_are_not_rewritten()
    {
        var db = NewDb();
        db.SiteTexts.AddRange(new SiteText { Key = "a", TextEN = "<p>x</p>" }, new SiteText { Key = "b", TextEN = "<p>y</p>" });
        await db.SaveChangesAsync();
        // simulate pre-existing unsafe legacy content written by raw SQL (bypassing SaveChanges)
        var a = await db.SiteTexts.SingleAsync(t => t.Key == "a");
        var b = await db.SiteTexts.SingleAsync(t => t.Key == "b");
        a.TextEN = "<script>x</script><p>edited</p>";
        await db.SaveChangesAsync();
        Assert.Equal("<p>edited</p>", a.TextEN);
        Assert.Equal("<p>y</p>", b.TextEN);
    }

    [Fact]
    public async Task Non_rich_entities_are_not_touched()
    {
        var db = NewDb();
        db.HomePopups.Add(new HomePopup { DescriptionEN = "<b>x</b><script>1</script>" });
        await db.SaveChangesAsync();
        Assert.Equal("<b>x</b><script>1</script>", (await db.HomePopups.SingleAsync()).DescriptionEN);
    }
}
