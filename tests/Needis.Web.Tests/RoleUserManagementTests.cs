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
using Xunit;

namespace Needis.Web.Tests;

/// <summary>P0: Role / Permission / User management behaviour against an in-memory DB.</summary>
public class RoleUserManagementTests
{
    private sealed class NullTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }

    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ControllerContext Ctx(AdminUser actor)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, actor.Id.ToString()),
                new Claim(ClaimTypes.Name, actor.Username),
                new Claim(ClaimTypes.Role, actor.Role),
            ], "test"))
        };
        return new ControllerContext { HttpContext = http };
    }

    private static AdminRoleController RoleCtl(AppDbContext db, AdminUser actor) =>
        new(db, new PermissionService(db))
        {
            ControllerContext = Ctx(actor),
            TempData = new TempDataDictionary(Ctx(actor).HttpContext, new NullTempData()),
        };

    private static AdminUserController UserCtl(AppDbContext db, AdminUser actor) =>
        new(db, new PasswordHasher<AdminUser>(), new PermissionService(db))
        {
            ControllerContext = Ctx(actor),
            TempData = new TempDataDictionary(Ctx(actor).HttpContext, new NullTempData()),
        };

    private static readonly string[] Keys =
        ["Role.Edit", "Role.Create", "Role.AssignPermissions", "AdminUser.Edit", "AdminUser.Create", "Product.View", "Product.Edit", "About.Edit"];

    private sealed record World(AppDbContext Db, AdminUser Super, AdminUser Admin, AdminRole AdminRole,
                                Dictionary<string, AdminPermission> P);

    private static async Task<World> SeedAsync()
    {
        var db = NewDb();
        var perms = Keys.Select((k, i) => new AdminPermission
            { PermissionKey = k, PermissionGroup = "g", PermissionName = k, DisplayOrder = i }).ToList();
        db.AdminPermissions.AddRange(perms);
        var superRole = new AdminRole { RoleKey = "SuperAdmin", RoleName = "Super", IsSystem = true };
        var adminRole = new AdminRole { RoleKey = "Admin", RoleName = "Admin", IsSystem = true };
        db.AdminRoles.AddRange(superRole, adminRole);
        await db.SaveChangesAsync();
        // Admin: everything except Role.*
        foreach (var p in perms.Where(p => !p.PermissionKey.StartsWith("Role.")))
            db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = adminRole.Id, AdminPermissionId = p.Id });
        var super = new AdminUser { Username = "root", Email = "r@x", PasswordHash = "h", DisplayName = "R",
            Role = "SuperAdmin", AdminRoleId = superRole.Id };
        var admin = new AdminUser { Username = "adm", Email = "a@x", PasswordHash = "h", DisplayName = "A",
            Role = "Admin", AdminRoleId = adminRole.Id };
        db.AdminUsers.AddRange(super, admin);
        await db.SaveChangesAsync();
        return new World(db, super, admin, adminRole, perms.ToDictionary(p => p.PermissionKey));
    }

    private static async Task<AdminRole> NewRoleAsync(World w, string key, params string[] permKeys)
    {
        var r = new AdminRole { RoleKey = key, RoleName = key };
        w.Db.AdminRoles.Add(r);
        await w.Db.SaveChangesAsync();
        foreach (var k in permKeys)
            w.Db.AdminRolePermissions.Add(new AdminRolePermission { AdminRoleId = r.Id, AdminPermissionId = w.P[k].Id });
        await w.Db.SaveChangesAsync();
        return r;
    }

    private static ClaimsPrincipal Pr(AdminUser u) => Ctx(u).HttpContext!.User;

    // ── Role creation ────────────────────────────────────────────────────────

    [Fact]
    public async Task SuperAdmin_can_create_role_and_it_persists()
    {
        var w = await SeedAsync();
        var res = await RoleCtl(w.Db, w.Super).Create(new AdminRoleCreateViewModel { RoleKey = "Reviewer", RoleName = "Reviewer" });
        Assert.IsType<RedirectToActionResult>(res);
        var saved = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "Reviewer");
        Assert.False(saved.IsSystem);
        Assert.True(saved.IsActive);
    }

    [Theory]
    [InlineData("reviewer")] [InlineData("REVIEWER")] [InlineData("superadmin")]
    public async Task Duplicate_role_key_is_rejected_case_insensitively(string key)
    {
        var w = await SeedAsync();
        await NewRoleAsync(w, "Reviewer");
        var res = await RoleCtl(w.Db, w.Super).Create(new AdminRoleCreateViewModel { RoleKey = key, RoleName = "Other " + key });
        Assert.IsType<ViewResult>(res);
        Assert.Equal(1, await w.Db.AdminRoles.CountAsync(r => r.RoleKey.ToLower() == key.ToLower()));
    }

    [Fact]
    public async Task Role_key_with_invalid_characters_is_rejected()
    {
        var w = await SeedAsync();
        var c = RoleCtl(w.Db, w.Super);
        var vm = new AdminRoleCreateViewModel { RoleKey = "bad key!", RoleName = "X" };
        var ctx = new System.ComponentModel.DataAnnotations.ValidationContext(vm);
        var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(vm, ctx, results, true));
        await Task.CompletedTask;
    }

    // ── Permission assignment ────────────────────────────────────────────────

    [Fact]
    public async Task Assigned_permissions_persist_and_apply_to_new_user_immediately()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer");
        var ids = new[] { w.P["Product.View"].Id, w.P["Product.Edit"].Id };
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, ids);

        await UserCtl(w.Db, w.Super).Create(new AdminUserCreateViewModel
            { Username = "rev", Email = "rev@x", Password = "Passw0rd!", ConfirmPassword = "Passw0rd!", AdminRoleId = role.Id });
        var rev = await w.Db.AdminUsers.SingleAsync(u => u.Username == "rev");

        var svc = new PermissionService(w.Db);
        Assert.True(await svc.HasPermissionAsync(Pr(rev), "Product.Edit"));
        Assert.False(await svc.HasPermissionAsync(Pr(rev), "About.Edit"));
    }

    [Fact]
    public async Task Adding_and_revoking_permission_affects_live_session_on_next_request()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer", "Product.View");
        var rev = new AdminUser { Username = "rev", Email = "rev@x", PasswordHash = "h", DisplayName = "r", Role = "Reviewer", AdminRoleId = role.Id };
        w.Db.AdminUsers.Add(rev); await w.Db.SaveChangesAsync();
        var session = Pr(rev); // same cookie principal throughout

        Assert.False(await new PermissionService(w.Db).HasPermissionAsync(session, "Product.Edit"));
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, [w.P["Product.View"].Id, w.P["Product.Edit"].Id]);
        Assert.True(await new PermissionService(w.Db).HasPermissionAsync(session, "Product.Edit"));
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, [w.P["Product.View"].Id]);
        Assert.False(await new PermissionService(w.Db).HasPermissionAsync(session, "Product.Edit"));
    }

    [Fact]
    public async Task Invalid_permission_id_saves_nothing_and_keeps_existing_mapping()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer", "Product.View");
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, [w.P["Product.Edit"].Id, 99999]);
        var keys = await w.Db.AdminRolePermissions.Where(rp => rp.AdminRoleId == role.Id)
            .Select(rp => rp.AdminPermission!.PermissionKey).ToListAsync();
        Assert.Equal(["Product.View"], keys);
    }

    [Fact]
    public async Task Duplicate_permission_ids_do_not_break_save()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer");
        var id = w.P["Product.View"].Id;
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, [id, id, id]);
        Assert.Equal(1, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == role.Id));
    }

    [Fact]
    public async Task Empty_selection_clears_all_permissions()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer", "Product.View", "Product.Edit");
        await RoleCtl(w.Db, w.Super).UpdatePermissions(role.Id, null);
        Assert.Equal(0, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == role.Id));
    }

    [Fact]
    public async Task SuperAdmin_role_permissions_cannot_be_changed()
    {
        var w = await SeedAsync();
        var sr = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "SuperAdmin");
        await RoleCtl(w.Db, w.Super).UpdatePermissions(sr.Id, [w.P["Product.View"].Id]);
        Assert.Equal(0, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == sr.Id));
    }

    [Fact]
    public async Task Non_superadmin_cannot_grant_permission_they_do_not_hold()
    {
        var w = await SeedAsync();   // Admin lacks Role.Edit
        var role = await NewRoleAsync(w, "Reviewer");
        await RoleCtl(w.Db, w.Admin).UpdatePermissions(role.Id, [w.P["Role.Edit"].Id]);
        Assert.Equal(0, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == role.Id));
    }

    [Fact]
    public async Task Non_superadmin_cannot_edit_permissions_of_own_role()
    {
        var w = await SeedAsync();
        var custom = await NewRoleAsync(w, "Mgr", "Role.Edit", "Product.View");
        var mgr = new AdminUser { Username = "mgr", Email = "m@x", PasswordHash = "h", DisplayName = "m", Role = "Mgr", AdminRoleId = custom.Id };
        w.Db.AdminUsers.Add(mgr); await w.Db.SaveChangesAsync();
        await RoleCtl(w.Db, mgr).UpdatePermissions(custom.Id, [w.P["Role.Edit"].Id, w.P["Product.View"].Id, w.P["About.Edit"].Id]);
        Assert.Equal(2, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == custom.Id));
    }

    // ── Role lifecycle ───────────────────────────────────────────────────────

    [Fact]
    public async Task Deactivated_role_grants_nothing()
    {
        var w = await SeedAsync();
        var role = await NewRoleAsync(w, "Reviewer", "Product.View");
        var rev = new AdminUser { Username = "rev", Email = "rev@x", PasswordHash = "h", DisplayName = "r", Role = "Reviewer", AdminRoleId = role.Id };
        w.Db.AdminUsers.Add(rev); await w.Db.SaveChangesAsync();
        Assert.True(await new PermissionService(w.Db).HasPermissionAsync(Pr(rev), "Product.View"));

        role.IsActive = false; await w.Db.SaveChangesAsync();
        Assert.False(await new PermissionService(w.Db).HasPermissionAsync(Pr(rev), "Product.View"));
    }

    [Fact]
    public async Task Role_in_use_cannot_be_deleted_but_unused_custom_role_can()
    {
        var w = await SeedAsync();
        var used = await NewRoleAsync(w, "Used");
        var unused = await NewRoleAsync(w, "Unused");
        w.Db.AdminUsers.Add(new AdminUser { Username = "u", Email = "u@x", PasswordHash = "h", DisplayName = "u", Role = "Used", AdminRoleId = used.Id });
        await w.Db.SaveChangesAsync();

        await RoleCtl(w.Db, w.Super).Delete(used.Id);
        await RoleCtl(w.Db, w.Super).Delete(unused.Id);
        Assert.False((await w.Db.AdminRoles.FindAsync(used.Id))!.IsDelete);
        Assert.True((await w.Db.AdminRoles.FindAsync(unused.Id))!.IsDelete);
    }

    [Fact]
    public async Task System_roles_cannot_be_deleted()
    {
        var w = await SeedAsync();
        await RoleCtl(w.Db, w.Super).Delete(w.AdminRole.Id);
        Assert.False((await w.Db.AdminRoles.FindAsync(w.AdminRole.Id))!.IsDelete);
    }

    // ── Users ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_user_without_role_is_rejected_not_silently_made_Admin()
    {
        var w = await SeedAsync();
        var res = await UserCtl(w.Db, w.Super).Create(new AdminUserCreateViewModel
            { Username = "n", Email = "n@x", Password = "Passw0rd!", ConfirmPassword = "Passw0rd!", AdminRoleId = null });
        Assert.IsType<ViewResult>(res);
        Assert.False(await w.Db.AdminUsers.AnyAsync(u => u.Username == "n"));
    }

    [Fact]
    public async Task Create_user_with_deleted_or_inactive_role_is_rejected()
    {
        var w = await SeedAsync();
        var r = await NewRoleAsync(w, "Old"); r.IsActive = false; await w.Db.SaveChangesAsync();
        var res = await UserCtl(w.Db, w.Super).Create(new AdminUserCreateViewModel
            { Username = "n", Email = "n@x", Password = "Passw0rd!", ConfirmPassword = "Passw0rd!", AdminRoleId = r.Id });
        Assert.IsType<ViewResult>(res);
    }

    [Fact]
    public async Task Admin_cannot_reset_SuperAdmin_password()
    {
        var w = await SeedAsync();
        var before = w.Super.PasswordHash;
        var res = await UserCtl(w.Db, w.Admin).ChangePassword(w.Super.Id,
            new AdminUserChangePasswordViewModel { Id = w.Super.Id, Username = "root", NewPassword = "Hacked123!", ConfirmPassword = "Hacked123!" });
        Assert.IsType<ForbidResult>(res);
        Assert.Equal(before, (await w.Db.AdminUsers.FindAsync(w.Super.Id))!.PasswordHash);
    }

    [Fact]
    public async Task Admin_cannot_deactivate_or_edit_SuperAdmin()
    {
        var w = await SeedAsync();
        Assert.IsType<ForbidResult>(await UserCtl(w.Db, w.Admin).ToggleActive(w.Super.Id));
        Assert.IsType<ForbidResult>(await UserCtl(w.Db, w.Admin).Edit(w.Super.Id));
        Assert.True((await w.Db.AdminUsers.FindAsync(w.Super.Id))!.IsActive);
    }

    [Fact]
    public async Task Admin_cannot_assign_SuperAdmin_role_or_roles_exceeding_own_permissions()
    {
        var w = await SeedAsync();
        var sr = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "SuperAdmin");
        var strong = await NewRoleAsync(w, "Strong", "Role.Edit");
        foreach (var rid in new[] { sr.Id, strong.Id })
        {
            var res = await UserCtl(w.Db, w.Admin).Create(new AdminUserCreateViewModel
                { Username = "x" + rid, Email = $"x{rid}@x", Password = "Passw0rd!", ConfirmPassword = "Passw0rd!", AdminRoleId = rid });
            Assert.IsType<ViewResult>(res);
        }
        Assert.False(await w.Db.AdminUsers.AnyAsync(u => u.Username.StartsWith("x")));
    }

    [Fact]
    public async Task Non_superadmin_cannot_change_own_role()
    {
        var w = await SeedAsync();
        var viewer = await NewRoleAsync(w, "Lower", "Product.View");
        var res = await UserCtl(w.Db, w.Admin).Edit(w.Admin.Id, new AdminUserEditViewModel
            { Id = w.Admin.Id, Username = "adm", Email = "a@x", AdminRoleId = viewer.Id, IsActive = true });
        Assert.IsType<ViewResult>(res);
        Assert.Equal(w.AdminRole.Id, (await w.Db.AdminUsers.FindAsync(w.Admin.Id))!.AdminRoleId);
    }

    [Fact]
    public async Task Last_active_SuperAdmin_cannot_be_demoted_or_deactivated_via_Edit()
    {
        var w = await SeedAsync();
        var other = new AdminUser { Username = "r2", Email = "r2@x", PasswordHash = "h", DisplayName = "r2", Role = "SuperAdmin", IsActive = false };
        w.Db.AdminUsers.Add(other); await w.Db.SaveChangesAsync();
        var actor2 = w.Super; // acting SuperAdmin edits itself -> own-role guard; use a second active SA instead
        var sa2 = new AdminUser { Username = "sa2", Email = "sa2@x", PasswordHash = "h", DisplayName = "s", Role = "SuperAdmin", AdminRoleId = w.Super.AdminRoleId };
        w.Db.AdminUsers.Add(sa2); await w.Db.SaveChangesAsync();
        // two active SAs: sa2 demotes root OK; then root is the last... demote sa2 must fail
        await UserCtl(w.Db, sa2).Edit(w.Super.Id, new AdminUserEditViewModel
            { Id = w.Super.Id, Username = "root", Email = "r@x", AdminRoleId = w.AdminRole.Id, IsActive = true });
        Assert.Equal("Admin", (await w.Db.AdminUsers.FindAsync(w.Super.Id))!.Role);

        var lastCall = await UserCtl(w.Db, w.Admin).Edit(sa2.Id, new AdminUserEditViewModel { Id = sa2.Id, Username = "sa2", Email = "sa2@x", AdminRoleId = w.AdminRole.Id, IsActive = true });
        Assert.IsType<ForbidResult>(lastCall);
        Assert.Equal("SuperAdmin", (await w.Db.AdminUsers.FindAsync(sa2.Id))!.Role);
    }

    [Fact]
    public async Task User_with_changed_role_loses_old_permissions_without_relogin()
    {
        var w = await SeedAsync();
        var lower = await NewRoleAsync(w, "Lower", "Product.View");
        var session = Pr(w.Admin); // cookie issued while user was Admin
        Assert.True(await new PermissionService(w.Db).HasPermissionAsync(session, "About.Edit"));
        await UserCtl(w.Db, w.Super).Edit(w.Admin.Id, new AdminUserEditViewModel
            { Id = w.Admin.Id, Username = "adm", Email = "a@x", AdminRoleId = lower.Id, IsActive = true });
        Assert.False(await new PermissionService(w.Db).HasPermissionAsync(session, "About.Edit"));
    }

    // ── Clone / own-role / preservation ─────────────────────────────────────

    [Fact]
    public async Task Clone_copies_permissions_into_a_non_system_role()
    {
        var w = await SeedAsync();
        var src = await NewRoleAsync(w, "Src", "Product.View", "Product.Edit");
        await RoleCtl(w.Db, w.Super).Clone(src.Id, new AdminRoleCloneViewModel { RoleKey = "Dup", RoleName = "Dup" });
        var dup = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "Dup");
        Assert.False(dup.IsSystem);
        Assert.Equal(2, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == dup.Id));
    }

    [Fact]
    public async Task Cloning_a_system_role_does_not_create_a_system_role()
    {
        var w = await SeedAsync();
        await RoleCtl(w.Db, w.Super).Clone(w.AdminRole.Id, new AdminRoleCloneViewModel { RoleKey = "AdminCopy", RoleName = "Admin copy" });
        Assert.False((await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "AdminCopy")).IsSystem);
    }

    [Fact]
    public async Task Cloning_SuperAdmin_gives_all_active_permissions_but_not_the_SuperAdmin_key()
    {
        var w = await SeedAsync();
        var sa = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "SuperAdmin");
        await RoleCtl(w.Db, w.Super).Clone(sa.Id, new AdminRoleCloneViewModel { RoleKey = "AlmostSuper", RoleName = "Almost" });
        var c = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "AlmostSuper");
        Assert.Equal(w.P.Count, await w.Db.AdminRolePermissions.CountAsync(rp => rp.AdminRoleId == c.Id));
        Assert.NotEqual("SuperAdmin", c.RoleKey);
    }

    [Fact]
    public async Task Clone_cannot_be_used_to_escalate()
    {
        var w = await SeedAsync();   // Admin lacks Role.*
        var strong = await NewRoleAsync(w, "Strong", "Product.View", "Role.Edit");
        await RoleCtl(w.Db, w.Admin).Clone(strong.Id, new AdminRoleCloneViewModel { RoleKey = "Stolen", RoleName = "Stolen" });
        Assert.False(await w.Db.AdminRoles.AnyAsync(r => r.RoleKey == "Stolen"));
        // and cloning the SuperAdmin role is equally refused
        var sa = await w.Db.AdminRoles.SingleAsync(r => r.RoleKey == "SuperAdmin");
        await RoleCtl(w.Db, w.Admin).Clone(sa.Id, new AdminRoleCloneViewModel { RoleKey = "Stolen2", RoleName = "Stolen2" });
        Assert.False(await w.Db.AdminRoles.AnyAsync(r => r.RoleKey == "Stolen2"));
    }

    [Fact]
    public async Task Clone_with_duplicate_key_is_rejected()
    {
        var w = await SeedAsync();
        var src = await NewRoleAsync(w, "Src", "Product.View");
        var res = await RoleCtl(w.Db, w.Super).Clone(src.Id, new AdminRoleCloneViewModel { RoleKey = "src", RoleName = "Another" });
        Assert.IsType<ViewResult>(res);
    }

    [Fact]
    public async Task Partial_grantor_cannot_strip_or_add_permissions_they_do_not_hold()
    {
        var w = await SeedAsync();   // Admin lacks Role.*; target has Role.Edit (ungrantable by Admin)
        var target = await NewRoleAsync(w, "Target", "Role.Edit", "Product.View");
        // Admin submits only Product.Edit => Role.Edit must stay, Product.View is removed, Product.Edit added
        await RoleCtl(w.Db, w.Admin).UpdatePermissions(target.Id, [w.P["Product.Edit"].Id]);
        var keys = (await w.Db.AdminRolePermissions.Where(rp => rp.AdminRoleId == target.Id)
            .Select(rp => rp.AdminPermission!.PermissionKey).ToListAsync()).OrderBy(x => x).ToArray();
        Assert.Equal(["Product.Edit", "Role.Edit"], keys);
    }

    [Fact]
    public async Task Cannot_delete_or_deactivate_own_role()
    {
        var w = await SeedAsync();
        var mine = await NewRoleAsync(w, "Mine", "Role.Edit");
        var me = new AdminUser { Username = "me", Email = "me@x", PasswordHash = "h", DisplayName = "me", Role = "Mine", AdminRoleId = mine.Id };
        w.Db.AdminUsers.Add(me); await w.Db.SaveChangesAsync();
        await RoleCtl(w.Db, me).Delete(mine.Id);
        Assert.False((await w.Db.AdminRoles.FindAsync(mine.Id))!.IsDelete);
        var res = await RoleCtl(w.Db, me).Edit(mine.Id, new AdminRoleEditViewModel { Id = mine.Id, RoleName = "Mine", IsActive = false });
        Assert.IsType<ViewResult>(res);
        Assert.True((await w.Db.AdminRoles.FindAsync(mine.Id))!.IsActive);
    }
}
