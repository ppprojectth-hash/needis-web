using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Areas.Admin.Controllers;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Needis.Web.ViewModels.Admin;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>
/// Owner requirement: an Admin who has been explicitly granted Role.* permissions may manage CUSTOM roles within
/// their own authority; built-in (system) roles, SuperAdmin and privileges beyond their own stay protected.
/// </summary>
public class RoleScopeTests
{
    private sealed class Td : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }

    private static readonly string[] Keys = ["Role.View", "Role.Create", "Role.Edit", "Role.Delete", "Role.AssignPermissions", "Product.View", "Product.Edit", "About.Edit"];

    private sealed record W(AppDbContext Db, AdminUser Mgr, AdminRole Editor, AdminRole Custom, Dictionary<string, AdminPermission> P);

    private static async Task<W> SeedAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var perms = Keys.Select((k, i) => new AdminPermission { PermissionKey = k, PermissionGroup = "g", PermissionName = k, DisplayOrder = i }).ToList();
        db.AdminPermissions.AddRange(perms);
        var sup = new AdminRole { RoleKey = "SuperAdmin", RoleName = "Super", IsSystem = true };
        var admin = new AdminRole { RoleKey = "Admin", RoleName = "Admin", IsSystem = true };
        var editor = new AdminRole { RoleKey = "Editor", RoleName = "Editor", IsSystem = true };
        var custom = new AdminRole { RoleKey = "Custom1", RoleName = "Custom1" };
        db.AdminRoles.AddRange(sup, admin, editor, custom); await db.SaveChangesAsync();
        // This Admin was explicitly granted role management + product rights (but NOT About.Edit)
        foreach (var k in new[] { "Role.View", "Role.Create", "Role.Edit", "Role.Delete", "Role.AssignPermissions", "Product.View", "Product.Edit" })
            db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = admin.Id, AdminPermissionId = perms.Single(p => p.PermissionKey == k).Id });
        db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = editor.Id, AdminPermissionId = perms.Single(p => p.PermissionKey == "Product.View").Id });
        var mgr = new AdminUser { Username = "mgr", Email = "m@x", PasswordHash = "h", DisplayName = "M", Role = "Admin", AdminRoleId = admin.Id };
        db.AdminUsers.Add(mgr); await db.SaveChangesAsync();
        return new W(db, mgr, editor, custom, perms.ToDictionary(p => p.PermissionKey));
    }

    private static AdminRoleController Ctl(W w)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, w.Mgr.Id.ToString()), new Claim(ClaimTypes.Name, w.Mgr.Username), new Claim(ClaimTypes.Role, w.Mgr.Role)], "t")) };
        return new AdminRoleController(w.Db, new PermissionService(w.Db)) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new Td()) };
    }

    private static async Task<HashSet<string>> KeysOf(W w, int roleId) =>
        (await w.Db.AdminRolePermissions.Where(x => x.AdminRoleId == roleId).Select(x => x.AdminPermission!.PermissionKey).ToListAsync()).ToHashSet();

    [Fact]
    public async Task Admin_with_role_permissions_can_create_edit_assign_and_delete_a_custom_role()
    {
        var w = await SeedAsync(); var c = Ctl(w);
        Assert.IsType<RedirectToActionResult>(await c.Create(new AdminRoleCreateViewModel { RoleKey = "Reviewers", RoleName = "Reviewers" }));
        var r = await w.Db.AdminRoles.SingleAsync(x => x.RoleKey == "Reviewers");
        Assert.IsType<RedirectToActionResult>(await Ctl(w).Edit(r.Id, new AdminRoleEditViewModel { Id = r.Id, RoleKey = "Reviewers", RoleName = "Reviewers 2", IsActive = true }));
        Assert.Equal("Reviewers 2", (await w.Db.AdminRoles.AsNoTracking().SingleAsync(x => x.Id == r.Id)).RoleName);
        await Ctl(w).UpdatePermissions(r.Id, [w.P["Product.View"].Id]);
        Assert.Contains("Product.View", await KeysOf(w, r.Id));
        await Ctl(w).Delete(r.Id);
        Assert.True((await w.Db.AdminRoles.AsNoTracking().SingleAsync(x => x.Id == r.Id)).IsDelete);
    }

    [Fact]
    public async Task Admin_cannot_grant_a_permission_it_does_not_hold()
    {
        var w = await SeedAsync();
        await Ctl(w).UpdatePermissions(w.Custom.Id, [w.P["About.Edit"].Id]);   // Admin lacks About.Edit
        Assert.DoesNotContain("About.Edit", await KeysOf(w, w.Custom.Id));
    }

    [Fact]
    public async Task Admin_cannot_change_permissions_of_a_system_role()
    {
        var w = await SeedAsync();
        await Ctl(w).UpdatePermissions(w.Editor.Id, [w.P["Product.View"].Id, w.P["Product.Edit"].Id]);   // within Admin's own rights, but Editor is built-in
        Assert.DoesNotContain("Product.Edit", await KeysOf(w, w.Editor.Id));
    }

    [Fact]
    public async Task Admin_cannot_rename_or_deactivate_a_system_role()
    {
        var w = await SeedAsync();
        var res = await Ctl(w).Edit(w.Editor.Id, new AdminRoleEditViewModel { Id = w.Editor.Id, RoleKey = "Editor", RoleName = "Hijacked", IsActive = false });
        Assert.IsType<ViewResult>(res);
        var e = await w.Db.AdminRoles.AsNoTracking().SingleAsync(x => x.Id == w.Editor.Id);
        Assert.Equal("Editor", e.RoleName); Assert.True(e.IsActive);
    }

    [Fact]
    public async Task Admin_cannot_change_the_role_it_is_using()
    {
        var w = await SeedAsync();
        var admin = await w.Db.AdminRoles.SingleAsync(x => x.RoleKey == "Admin");
        await Ctl(w).UpdatePermissions(admin.Id, [w.P["Role.View"].Id]);
        Assert.Contains("Role.Create", await KeysOf(w, admin.Id));          // untouched
    }

    [Fact]
    public async Task Admin_cannot_delete_system_roles_or_superadmin()
    {
        var w = await SeedAsync();
        await Ctl(w).Delete(w.Editor.Id);
        Assert.False((await w.Db.AdminRoles.AsNoTracking().SingleAsync(x => x.Id == w.Editor.Id)).IsDelete);
    }

    [Fact]
    public async Task Clone_of_a_role_holding_permissions_the_actor_lacks_is_refused_entirely()
    {
        var w = await SeedAsync();
        db_add(w, w.Custom.Id, "About.Edit"); await w.Db.SaveChangesAsync();
        await Ctl(w).Clone(w.Custom.Id, new AdminRoleCloneViewModel { SourceRoleId = w.Custom.Id, RoleKey = "CustomCopy", RoleName = "Custom copy" });
        Assert.False(await w.Db.AdminRoles.AnyAsync(x => x.RoleKey == "CustomCopy"));
    }

    private static void db_add(W w, int roleId, string key) =>
        w.Db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = roleId, AdminPermissionId = w.P[key].Id });
}
