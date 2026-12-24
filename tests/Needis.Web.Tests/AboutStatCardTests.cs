using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.ViewModels.Admin;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>BUG-015: a Manual Value typed on an automatically-calculated stat card was saved and silently ignored.</summary>
public class AboutStatCardTests
{
    private sealed class Td : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }

    private static (AppDbContext db, AboutStatCardController ctl) Setup()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var http = new DefaultHttpContext();
        return (db, new AboutStatCardController(db) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new Td()) });
    }

    private static AboutStatCardViewModel Vm(string source, int? manual) => new() { StatKey = "k" + Guid.NewGuid().ToString("N")[..6], LabelEN = "L", SourceType = source, ManualValue = manual, IsActive = true };

    [Theory]
    [InlineData("GlobalBrandCount")]
    [InlineData("ExpertStaffCount")]
    [InlineData("ProductSoldCount")]
    public async Task Create_rejects_manual_value_on_automatic_source(string source)
    {
        var (db, ctl) = Setup();
        var r = await ctl.Create(Vm(source, 77));
        Assert.IsType<ViewResult>(r);
        Assert.True(ctl.ModelState.ContainsKey(nameof(AboutStatCardViewModel.ManualValue)));
        Assert.Equal(0, await db.AboutStatCards.CountAsync());
    }

    [Fact]
    public async Task Create_accepts_manual_value_on_manual_source_and_empty_value_on_automatic()
    {
        var (db, ctl) = Setup();
        Assert.IsType<RedirectToActionResult>(await ctl.Create(Vm("Manual", 24)));
        Assert.IsType<RedirectToActionResult>(await ctl.Create(Vm("GlobalBrandCount", null)));
        Assert.Equal(2, await db.AboutStatCards.CountAsync());
    }

    [Fact]
    public async Task Edit_rejects_manual_value_on_automatic_source_and_leaves_row_unchanged()
    {
        var (db, ctl) = Setup();
        var e = new AboutStatCard { StatKey = "global_brands", LabelEN = "Global Brands", SourceType = "GlobalBrandCount", CreatedAt = DateTime.UtcNow };
        db.AboutStatCards.Add(e); await db.SaveChangesAsync();
        var vm = Vm("GlobalBrandCount", 77); vm.StatKey = "global_brands"; vm.Id = e.Id;
        Assert.IsType<ViewResult>(await ctl.Edit(e.Id, vm));
        Assert.Null((await db.AboutStatCards.AsNoTracking().SingleAsync()).ManualValue);
    }

    [Theory]
    [InlineData(-5, false)]
    [InlineData(0, true)]
    [InlineData(24, true)]
    [InlineData(999_999_999, true)]
    [InlineData(2_000_000_000, false)]
    public void ManualValue_range_is_enforced(int value, bool valid)
    {
        var vm = Vm("Manual", value);
        var results = new List<ValidationResult>();
        Assert.Equal(valid, Validator.TryValidateObject(vm, new ValidationContext(vm), results, true));
    }
}
