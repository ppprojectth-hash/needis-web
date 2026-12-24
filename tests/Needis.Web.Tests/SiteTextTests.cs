using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.ViewModels.Admin;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>BUG-012 regression: Create must trim the key BEFORE the duplicate check (unique index is on the trimmed value).</summary>
public class SiteTextTests
{
    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static SiteTextViewModel Vm(string key) => new() { Key = key, Page = "home", Label = "l", TextEN = "e", TextTH = "t", TextType = "text", IsActive = true };

    [Theory]
    [InlineData("home.x")]
    [InlineData(" home.x ")]
    [InlineData("home.x\t")]
    [InlineData("HOME.X")]
    [InlineData("Home.X ")]
    public async Task Create_rejects_duplicate_key_even_with_surrounding_whitespace(string key)
    {
        await using var db = NewDb();
        db.SiteTexts.Add(new SiteText { Key = "home.x", Page = "home", Label = "l", CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var ctl = new SiteTextController(db) { ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() } };
        var result = await ctl.Create(Vm(key));

        Assert.IsType<ViewResult>(result);                       // re-rendered with an error, not redirected
        Assert.False(ctl.ModelState.IsValid);
        Assert.Equal(1, await db.SiteTexts.CountAsync());        // nothing inserted
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("\t")]
    public async Task Create_rejects_whitespace_only_key(string key)
    {
        await using var db = NewDb();
        var ctl = new SiteTextController(db) { ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() } };
        Assert.IsType<ViewResult>(await ctl.Create(Vm(key)));
        Assert.Equal(0, await db.SiteTexts.CountAsync());
    }

    [Fact]
    public async Task Create_stores_trimmed_key()
    {
        await using var db = NewDb();
        var ctl = new SiteTextController(db) { ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() } };
        ctl.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(ctl.HttpContext, new NullTemp());
        await ctl.Create(Vm("  new.key  "));
        Assert.Equal("new.key", (await db.SiteTexts.SingleAsync()).Key);
    }

    private sealed class NullTemp : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(Microsoft.AspNetCore.Http.HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(Microsoft.AspNetCore.Http.HttpContext c, IDictionary<string, object> v) { }
    }
}
