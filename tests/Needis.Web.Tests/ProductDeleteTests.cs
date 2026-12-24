using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Content;
using Npgsql;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>
/// BUG-009 regression. Needs a real FK-enforcing server: set NEEDIS_TEST_PG to a LOCAL TEST server connection string
/// (user may CREATE DATABASE). Without it the tests are no-ops (reported as such in the QA docs, never as verified).
/// </summary>
[Collection("RealPostgres")]
public class ProductDeleteTests : IAsyncLifetime
{
    private static readonly string? Server = PgGate.Server();
    private string _dbName = "", _cs = "";

    private sealed class Td : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }

    public async Task InitializeAsync()
    {
        if (Server is null) return;
        _dbName = "needis_it_" + Guid.NewGuid().ToString("N")[..12];
        await using (var c = new NpgsqlConnection(Server)) { await c.OpenAsync(); await using var cmd = new NpgsqlCommand($"create database {_dbName}", c) { CommandTimeout = 180 }; await cmd.ExecuteNonQueryAsync(); }
        _cs = new NpgsqlConnectionStringBuilder(Server) { Database = _dbName, Pooling = false, CommandTimeout = 180 }.ConnectionString;
        await using var db = Db(); await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(Server); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand($"drop database if exists {_dbName} with (force)", c); await cmd.ExecuteNonQueryAsync();
    }

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_cs).Options);

    private static ProductController Ctl(AppDbContext db)
    {
        var http = new DefaultHttpContext();
        return new ProductController(db, new FakeEnv(), null!) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new Td()) };
    }

    private sealed class FakeEnv : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "t"; public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string WebRootPath { get; set; } = Path.GetTempPath(); public string EnvironmentName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = Path.GetTempPath(); public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private async Task<int> SeedProductAsync(bool referencedByCart)
    {
        await using var db = Db();
        var cat = new ProductCategory { NameTH = "ท", NameEN = "c", Slug = "c-" + Guid.NewGuid().ToString("N")[..6], CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        db.ProductCategories.Add(cat); await db.SaveChangesAsync();
        var p = new Product { NameTH = "ส", NameEN = "p", Slug = "p-" + Guid.NewGuid().ToString("N")[..6], CategoryId = cat.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        db.Products.Add(p); await db.SaveChangesAsync();
        if (referencedByCart)
        {
            var cart = new QuotationCart { CartToken = Guid.NewGuid().ToString("N"), IsSubmitted = true, CreatedAt = DateTime.UtcNow };
            db.QuotationCarts.Add(cart); await db.SaveChangesAsync();
            db.QuotationCartItems.Add(new QuotationCartItem { QuotationCartId = cart.Id, ProductId = p.Id, ItemType = "Product" });
            await db.SaveChangesAsync();
        }
        return p.Id;
    }

    [Fact]
    public async Task Deleting_a_product_referenced_by_quotation_history_deactivates_it_instead_of_throwing()
    {
        if (Server is null) return;
        var id = await SeedProductAsync(referencedByCart: true);
        await using (var db = Db())
        {
            var ctl = Ctl(db);
            var result = await ctl.Delete(id);                       // must not throw
            Assert.IsType<RedirectToActionResult>(result);
            Assert.True(ctl.TempData.ContainsKey("Warning"));
        }
        await using var chk = Db();
        var p = await chk.Products.SingleAsync(x => x.Id == id);      // still there (history intact)...
        Assert.False(p.IsActive);                                     // ...but hidden from the public site
    }

    [Fact]
    public async Task Deleting_an_unreferenced_product_removes_it()
    {
        if (Server is null) return;
        var id = await SeedProductAsync(referencedByCart: false);
        await using (var db = Db()) { await Ctl(db).Delete(id); }
        await using var chk = Db();
        Assert.False(await chk.Products.AnyAsync(x => x.Id == id));
    }
}
