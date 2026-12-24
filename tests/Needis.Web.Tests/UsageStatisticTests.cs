using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Helpers;
using Needis.Web.Models;
using Needis.Web.ViewModels.Admin;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>Usage statistics must bucket and display days in Bangkok time, the same zone the date filter uses.</summary>
public class UsageStatisticTests
{
    private static UsageLog Log(DateTime utc, bool ok = true) => new()
    {
        PageUrl = "http://x/", Path = "/", HttpMethod = "GET", PageName = "Home", StatusCode = ok ? 200 : 500, IsSuccess = ok,
        AccessedAt = DateTime.SpecifyKind(utc, DateTimeKind.Utc),
    };

    [Fact]
    public async Task Daily_rows_use_bangkok_dates_and_totals_match_the_filter()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        // 2026-12-20 18:00 UTC = 2026-12-21 01:00 Bangkok  -> belongs to 21 Dec
        // 2026-12-21 10:00 UTC = 2026-12-21 17:00 Bangkok  -> 21 Dec
        // 2026-12-21 17:30 UTC = 2026-12-22 00:30 Bangkok  -> 22 Dec
        db.UsageLogs.AddRange(Log(new DateTime(2026, 12, 20, 18, 0, 0)), Log(new DateTime(2026, 12, 21, 10, 0, 0)), Log(new DateTime(2026, 12, 21, 17, 30, 0), ok: false));
        await db.SaveChangesAsync();

        var vm = (UsageStatisticIndexViewModel)((ViewResult)await new UsageStatisticController(db)
            .Index(new DateTime(2026, 12, 21), new DateTime(2026, 12, 22), null)).Model!;

        Assert.Equal(3, vm.TotalRequests);
        var d21 = vm.DailyUsage.Single(d => d.Date == new DateOnly(2026, 12, 21));
        var d22 = vm.DailyUsage.Single(d => d.Date == new DateOnly(2026, 12, 22));
        Assert.Equal(2, d21.TotalRequests);
        Assert.Equal(1, d22.TotalRequests);
        Assert.Equal(1, d22.FailedRequests);
        Assert.DoesNotContain(vm.DailyUsage, d => d.Date == new DateOnly(2026, 12, 20));
        Assert.Equal(vm.TotalRequests, vm.DailyUsage.Sum(d => d.TotalRequests));
    }

    [Fact]
    public void ToBangkok_converts_utc() =>
        Assert.Equal(new DateTime(2026, 12, 21, 1, 0, 0), BangkokTimeHelper.ToBangkok(new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc)));
}
