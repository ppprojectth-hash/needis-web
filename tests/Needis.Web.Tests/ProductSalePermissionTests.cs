using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>Product Sales has its own permission keys (not Product / About); legacy access is preserved once.</summary>
public class ProductSalePermissionTests
{
    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public void Catalog_has_dedicated_keys() =>
        Assert.All(new[] { "ProductSale.View", "ProductSale.Edit" }, k => Assert.Contains(k, PermissionCatalog.AllKeys));

    [Fact]
    public void Controller_uses_dedicated_keys_only()
    {
        var src = File.ReadAllText(Path.Combine(PermissionCatalogTests.RepoRoot(), "Areas/Admin/Controllers/ProductSaleController.cs"));
        Assert.DoesNotContain("\"Product.", src);
        Assert.DoesNotContain("\"About.", src);
        Assert.Contains("ProductSale.View", src);
        Assert.Contains("ProductSale.Edit", src);
    }

    [Fact]
    public async Task Fresh_seed_grants_editor_both_viewer_and_sales_view_only()
    {
        var db = NewDb();
        await RolePermissionSeeder.SeedAsync(db);
        async Task<HashSet<string>> Keys(string role) => (await db.AdminRolePermissions
            .Where(x => x.AdminRole!.RoleKey == role).Select(x => x.AdminPermission!.PermissionKey).ToListAsync()).ToHashSet();
        Assert.Contains("ProductSale.Edit", await Keys("Editor"));
        Assert.Contains("ProductSale.View", await Keys("Viewer"));
        Assert.DoesNotContain("ProductSale.Edit", await Keys("Viewer"));
        Assert.Contains("ProductSale.View", await Keys("Sales"));
        Assert.DoesNotContain("ProductSale.Edit", await Keys("Sales"));
    }

    [Fact]
    public async Task Existing_custom_role_with_Product_keys_inherits_once_and_revocation_sticks()
    {
        var db = NewDb();
        await RolePermissionSeeder.SeedAsync(db);
        // simulate a pre-existing DB: drop new keys, add a custom role holding Product.Edit only
        var ps = await db.AdminPermissions.Where(p => p.PermissionKey.StartsWith("ProductSale.")).ToListAsync();
        db.AdminRolePermissions.RemoveRange(db.AdminRolePermissions.Where(x => ps.Select(p => p.Id).Contains(x.AdminPermissionId)));
        db.AdminPermissions.RemoveRange(ps);
        var custom = new AdminRole { RoleKey = "Legacy", RoleName = "Legacy" };
        db.AdminRoles.Add(custom); await db.SaveChangesAsync();
        var pe = await db.AdminPermissions.SingleAsync(p => p.PermissionKey == "Product.Edit");
        db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = custom.Id, AdminPermissionId = pe.Id });
        await db.SaveChangesAsync();

        await RolePermissionSeeder.SeedAsync(db);
        var keys = (await db.AdminRolePermissions.Where(x => x.AdminRoleId == custom.Id).Select(x => x.AdminPermission!.PermissionKey).ToListAsync()).ToHashSet();
        Assert.Contains("ProductSale.Edit", keys);
        Assert.DoesNotContain("ProductSale.View", keys);   // only mapped from what it held

        // revoke, reseed: must stay revoked
        var row = await db.AdminRolePermissions.SingleAsync(x => x.AdminRoleId == custom.Id && x.AdminPermission!.PermissionKey == "ProductSale.Edit");
        db.AdminRolePermissions.Remove(row); await db.SaveChangesAsync();
        await RolePermissionSeeder.SeedAsync(db);
        Assert.False(await db.AdminRolePermissions.AnyAsync(x => x.AdminRoleId == custom.Id && x.AdminPermission!.PermissionKey == "ProductSale.Edit"));
    }
}
