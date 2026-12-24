using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.ViewModels.Admin;
using Npgsql;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>Real-PostgreSQL: concurrent creation of the same SiteText key must yield exactly one row and no unhandled exception.</summary>
[Collection("RealPostgres")]
public class SiteTextConcurrencyTests : IAsyncLifetime
{
    private static readonly string? Server = PgGate.Server();
    private string _db = "", _cs = "";

    private sealed class Td : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }

    public async Task InitializeAsync()
    {
        if (Server is null) return;
        _db = "needis_it_" + Guid.NewGuid().ToString("N")[..12];
        await using (var c = new NpgsqlConnection(Server)) { await c.OpenAsync(); await using var cmd = new NpgsqlCommand($"create database {_db}", c) { CommandTimeout = 120 }; await cmd.ExecuteNonQueryAsync(); }
        _cs = new NpgsqlConnectionStringBuilder(Server) { Database = _db, Pooling = false, CommandTimeout = 180 }.ConnectionString;
        await using var db = Db(); await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(Server); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand($"drop database if exists {_db} with (force)", c); await cmd.ExecuteNonQueryAsync();
    }

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_cs).Options);

    private static SiteTextController Ctl(AppDbContext db)
    {
        var http = new DefaultHttpContext();
        return new SiteTextController(db) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new Td()) };
    }

    [Fact]
    public async Task Concurrent_create_of_same_key_yields_one_row_and_no_exception()
    {
        if (Server is null) return;
        for (var round = 0; round < 3; round++)
        {
            var key = "race.key." + round;
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
            {
                await using var db = Db();
                return await Ctl(db).Create(new SiteTextViewModel { Key = key, Page = "home", Label = "l" + i, TextEN = "e", TextTH = "t", TextType = "text", IsActive = true });
            }));                                                     // must not throw
            await using var chk = Db();
            Assert.Equal(1, await chk.SiteTexts.CountAsync(t => t.Key == key));
            Assert.Equal(1, results.Count(r => r is RedirectToActionResult));
            Assert.Equal(7, results.Count(r => r is ViewResult));    // losers get a validation message, not a 500
        }
    }
}
