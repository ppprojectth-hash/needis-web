using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>BUG-002 regression: authorization must follow current DB state, not stale cookie claims.</summary>
public class PermissionServiceTests
{
    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ClaimsPrincipal Principal(int id, string role) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role)], "test"));

    private static async Task<AppDbContext> SeedAsync(string dbRole, bool active)
    {
        var db = NewDb();
        var role = new AdminRole { RoleKey = "Viewer", RoleName = "Viewer" };
        var perm = new AdminPermission { PermissionKey = "Product.View", PermissionGroup = "g", PermissionName = "n" };
        db.AdminRoles.Add(role); db.AdminPermissions.Add(perm);
        await db.SaveChangesAsync();
        db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = role.Id, AdminPermissionId = perm.Id });
        db.AdminUsers.Add(new AdminUser
        {
            Id = 1, Username = "u", Email = "u@x", PasswordHash = "h", DisplayName = "U",
            Role = dbRole, IsActive = active, AdminRoleId = role.Id,
        });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Deactivated_user_with_live_cookie_has_no_permissions()
    {
        var db = await SeedAsync("Viewer", active: false);
        var svc = new PermissionService(db);
        Assert.False(await svc.HasPermissionAsync(Principal(1, "Viewer"), "Product.View"));
    }

    [Fact]
    public async Task Deactivated_superadmin_with_live_cookie_is_denied()
    {
        var db = await SeedAsync("SuperAdmin", active: false);
        var svc = new PermissionService(db);
        Assert.False(await svc.HasPermissionAsync(Principal(1, "SuperAdmin"), "Role.Edit"));
    }

    [Fact]
    public async Task Demoted_superadmin_with_stale_claim_is_denied_unlisted_permission()
    {
        var db = await SeedAsync("Viewer", active: true);
        var svc = new PermissionService(db);
        Assert.False(await svc.HasPermissionAsync(Principal(1, "SuperAdmin"), "Role.Edit"));
        Assert.True(await svc.HasPermissionAsync(Principal(1, "SuperAdmin"), "Product.View"));
    }

    [Fact]
    public async Task Active_superadmin_has_all_permissions()
    {
        var db = await SeedAsync("SuperAdmin", active: true);
        var svc = new PermissionService(db);
        Assert.True(await svc.HasPermissionAsync(Principal(1, "SuperAdmin"), "Role.Edit"));
    }

    [Fact]
    public async Task Viewer_cannot_edit()
    {
        var db = await SeedAsync("Viewer", active: true);
        var svc = new PermissionService(db);
        Assert.False(await svc.HasPermissionAsync(Principal(1, "Viewer"), "About.Edit"));
    }
}
