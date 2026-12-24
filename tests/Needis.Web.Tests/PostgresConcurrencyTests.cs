using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Needis.Web.ViewModels.Admin;
using Npgsql;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>
/// Real-PostgreSQL concurrency tests (SERIALIZABLE transactions). Enabled only when NEEDIS_TEST_PG is set to a
/// connection string of a LOCAL TEST server whose user may CREATE DATABASE; each test uses a throw-away database.
/// </summary>
[Collection("RealPostgres")]
public class PostgresConcurrencyTests : IAsyncLifetime
{
    private static readonly string? Server = PgGate.Server();
    private string _dbName = "";
    private string _cs = "";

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
        await using var db = Db();
        await db.Database.MigrateAsync();
        await RolePermissionSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(Server); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand($"drop database if exists {_dbName} with (force)", c); await cmd.ExecuteNonQueryAsync();
    }

    private AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_cs).Options);

    private static ControllerContext Ctx(AdminUser u) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()), new Claim(ClaimTypes.Name, u.Username), new Claim(ClaimTypes.Role, u.Role)], "t")) }
    };

    private static AdminRoleController RoleCtl(AppDbContext db, AdminUser a) =>
        new(db, new PermissionService(db)) { ControllerContext = Ctx(a), TempData = new TempDataDictionary(Ctx(a).HttpContext!, new Td()) };

    private static AdminUserController UserCtl(AppDbContext db, AdminUser a) =>
        new(db, new PasswordHasher<AdminUser>(), new PermissionService(db)) { ControllerContext = Ctx(a), TempData = new TempDataDictionary(Ctx(a).HttpContext!, new Td()) };

    private async Task<AdminUser> AddSuperAsync(string name, bool active = true)
    {
        await using var db = Db();
        var role = await db.AdminRoles.SingleAsync(r => r.RoleKey == "SuperAdmin");
        var u = new AdminUser { Username = name, Email = name + "@t.test", PasswordHash = "x", DisplayName = name, Role = "SuperAdmin", AdminRoleId = role.Id, IsActive = active, CreatedAt = DateTime.UtcNow };
        db.AdminUsers.Add(u); await db.SaveChangesAsync();
        return u;
    }

    private static void Skip() => Assert.True(true);

    [Fact]
    public async Task Concurrent_create_of_same_role_key_yields_exactly_one_role()
    {
        if (Server is null) { Skip(); return; }
        var sa = await AddSuperAsync("sa1");
        var tasks = Enumerable.Range(0, 8).Select(async i =>
        {
            await using var db = Db();
            return await RoleCtl(db, sa).Create(new AdminRoleCreateViewModel { RoleKey = "Racer", RoleName = "Racer " + i });
        });
        var results = await Task.WhenAll(tasks);   // none may throw
        await using var chk = Db();
        Assert.Equal(1, await chk.AdminRoles.CountAsync(r => r.RoleKey == "Racer"));
        Assert.Equal(1, results.Count(r => r is RedirectToActionResult));
    }

    [Fact]
    public async Task Concurrent_delete_role_and_assign_user_never_leaves_user_on_deleted_role()
    {
        if (Server is null) { Skip(); return; }
        for (var round = 0; round < 5; round++)
        {
            var sa = await AddSuperAsync("sa_r" + round);
            int roleId;
            await using (var s = Db()) { var r = new AdminRole { RoleKey = "Tmp" + round, RoleName = "Tmp" + round }; s.AdminRoles.Add(r); await s.SaveChangesAsync(); roleId = r.Id; }

            var del = Task.Run(async () => { await using var db = Db(); await RoleCtl(db, sa).Delete(roleId); });
            var add = Task.Run(async () => { await using var db = Db(); await UserCtl(db, sa).Create(new AdminUserCreateViewModel
                { Username = "u" + round, Email = $"u{round}@t.test", Password = "Passw0rd!x", ConfirmPassword = "Passw0rd!x", AdminRoleId = roleId }); });
            await Task.WhenAll(del, add);

            await using var chk = Db();
            var role = await chk.AdminRoles.SingleAsync(r => r.Id == roleId);
            var users = await chk.AdminUsers.CountAsync(u => u.AdminRoleId == roleId);
            Assert.False(role.IsDelete && users > 0, $"round {round}: deleted role with {users} user(s)");
        }
    }

    [Fact]
    public async Task Concurrent_deactivation_of_last_two_superadmins_leaves_one_active()
    {
        if (Server is null) { Skip(); return; }
        for (var round = 0; round < 5; round++)
        {
            await using (var s = Db()) { await s.AdminUsers.Where(u => u.Role == "SuperAdmin").ExecuteUpdateAsync(x => x.SetProperty(u => u.IsActive, false)); }
            var a = await AddSuperAsync($"a{round}"); var b = await AddSuperAsync($"b{round}");
            var t1 = Task.Run(async () => { await using var db = Db(); await UserCtl(db, a).ToggleActive(b.Id); });
            var t2 = Task.Run(async () => { await using var db = Db(); await UserCtl(db, b).ToggleActive(a.Id); });
            await Task.WhenAll(t1, t2);
            await using var chk = Db();
            Assert.True(await chk.AdminUsers.CountAsync(u => u.Role == "SuperAdmin" && u.IsActive) >= 1, $"round {round}: no active SuperAdmin left");
        }
    }

    [Fact]
    public async Task Failed_permission_update_rolls_back_and_keeps_previous_mapping()
    {
        if (Server is null) { Skip(); return; }
        var sa = await AddSuperAsync("sa_tx");
        await using var db = Db();
        var role = new AdminRole { RoleKey = "TxRole", RoleName = "TxRole" }; db.AdminRoles.Add(role); await db.SaveChangesAsync();
        var p = await db.AdminPermissions.FirstAsync(x => x.PermissionKey == "Product.View");
        db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = role.Id, AdminPermissionId = p.Id }); await db.SaveChangesAsync();

        await using var db2 = Db();
        await RoleCtl(db2, sa).UpdatePermissions(role.Id, [123456789]);   // invalid id
        await using var chk = Db();
        Assert.Equal(1, await chk.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == role.Id));
    }

    [Fact]
    public async Task Permission_validation_costs_at_most_a_few_queries_per_request()
    {
        if (Server is null) { Skip(); return; }
        var sa = await AddSuperAsync("sa_q");
        await using var db = Db();
        var counter = new QueryCounter();
        await using var db2 = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_cs).AddInterceptors(counter).Options);
        var svc = new PermissionService(db2);
        var pr = Ctx(sa).HttpContext!.User;
        for (var i = 0; i < 40; i++) await svc.HasPermissionAsync(pr, "Product.View");   // ~ sidebar calls in ONE request
        Assert.True(counter.Count <= 3, $"{counter.Count} queries for 40 checks in one request");
    }

    private sealed class QueryCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Count;
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand c, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData e,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> r, CancellationToken ct = default)
        { Interlocked.Increment(ref Count); return base.ReaderExecutingAsync(c, e, r, ct); }
    }
}
