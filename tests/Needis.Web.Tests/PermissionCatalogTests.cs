using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Authorization;
using Needis.Web.Data;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>Catalog == what the system enforces: no orphan keys, no unknown keys.</summary>
public class PermissionCatalogTests
{
    internal static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string? thisFile = null)
    {
        var d = new DirectoryInfo(Path.GetDirectoryName(thisFile) ?? AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Needis.Web.csproj"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static HashSet<string> AttributeKeys() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t))
            .SelectMany(t => new[] { (MemberInfo)t }.Concat(t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)))
            .SelectMany(m => m.GetCustomAttributes<RequirePermissionAttribute>(false))
            .Select(a => a.Policy!.Replace("Permission:", ""))
            .ToHashSet();

    private static HashSet<string> ViewKeys() =>
        Directory.GetFiles(Path.Combine(RepoRoot(), "Areas"), "*.cshtml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "HasPermissionAsync\\(User, \"([A-Za-z]+\\.[A-Za-z]+)\"\\)").Select(m => m.Groups[1].Value))
            .ToHashSet();

    [Fact]
    public void Catalog_keys_are_unique()
    {
        Assert.Equal(PermissionCatalog.AllKeys.Count, PermissionCatalog.AllKeys.Distinct().Count());
    }

    [Fact]
    public void Every_enforced_key_exists_in_catalog()
    {
        var unknown = AttributeKeys().Concat(ViewKeys()).Where(k => !PermissionCatalog.Contains(k)).Distinct().ToList();
        Assert.True(unknown.Count == 0, "Keys used in code but missing from catalog: " + string.Join(", ", unknown));
    }

    [Fact]
    public void Every_catalog_key_is_actually_enforced_by_a_controller()
    {
        var enforced = AttributeKeys();
        var orphans = PermissionCatalog.AllKeys.Where(k => !enforced.Contains(k)).ToList();
        Assert.True(orphans.Count == 0, "Catalog keys with no [RequirePermission] anywhere: " + string.Join(", ", orphans));
    }

    [Fact]
    public void Default_roles_only_reference_catalog_keys()
    {
        foreach (var r in RolePermissionSeeder.Roles)
            Assert.All(r.PermKeys, k => Assert.True(PermissionCatalog.Contains(k), $"{r.Key}: {k}"));
    }

    [Fact]
    public void Permission_modules_have_descriptions()
    {
        Assert.All(PermissionCatalog.All, p => Assert.False(string.IsNullOrWhiteSpace(p.Description), p.Key));
    }

    // ── Seeder / upgrade path ────────────────────────────────────────────────

    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Fresh_seed_creates_catalog_and_default_roles()
    {
        var db = NewDb();
        await RolePermissionSeeder.SeedAsync(db);
        Assert.Equal(PermissionCatalog.All.Count, await db.AdminPermissions.CountAsync(p => p.IsActive));
        var editor = await db.AdminRolePermissions.Where(rp => rp.AdminRole!.RoleKey == "Editor")
            .Select(rp => rp.AdminPermission!.PermissionKey).ToListAsync();
        Assert.Contains("FooterContact.Edit", editor);
        var admin = await db.AdminRolePermissions.Where(rp => rp.AdminRole!.RoleKey == "Admin")
            .Select(rp => rp.AdminPermission!.PermissionKey).ToListAsync();
        Assert.DoesNotContain("Role.Create", admin);
        Assert.DoesNotContain("Role.AssignPermissions", admin);
    }

    /// <summary>Simulates a database created BEFORE this change (old catalog + old role mappings).</summary>
    private static async Task<AppDbContext> LegacyDbAsync()
    {
        var db = NewDb();
        var legacyKeys = PermissionCatalog.AllKeys
            .Where(k => k is not ("Role.Create" or "Role.Delete" or "Role.AssignPermissions" or "FooterContact.View" or "FooterContact.Edit"))
            .Concat(["AdminUser.Delete"]).ToList();
        db.AdminPermissions.AddRange(legacyKeys.Select(k => new AdminPermission { PermissionKey = k, PermissionGroup = "old", PermissionName = k }));
        await db.SaveChangesAsync();
        var perm = db.AdminPermissions.ToDictionary(p => p.PermissionKey, p => p.Id);

        AdminRole Mk(string key, bool sys, params string[] keys)
        {
            var r = new AdminRole { RoleKey = key, RoleName = key, IsSystem = sys };
            db.AdminRoles.Add(r); db.SaveChanges();
            db.AdminRolePermissions.AddRange(keys.Select(k => new AdminRolePermission { AdminRoleId = r.Id, AdminPermissionId = perm[k] }));
            db.SaveChanges();
            return r;
        }
        Mk("SuperAdmin", true, "Role.Edit", "SiteSetting.View", "SiteSetting.Edit");
        Mk("Admin", true, "SiteSetting.View", "SiteSetting.Edit", "Product.View");
        Mk("Editor", true, "SiteSetting.View", "Product.View");        // had View only
        Mk("Viewer", true, "SiteSetting.View");
        Mk("RoleManager", false, "Role.View", "Role.Edit");               // custom role
        Mk("PlainCustom", false, "Product.View");
        return db;
    }

    private static async Task<HashSet<string>> KeysOf(AppDbContext db, string role) =>
        (await db.AdminRolePermissions.Where(rp => rp.AdminRole!.RoleKey == role)
            .Select(rp => rp.AdminPermission!.PermissionKey).ToListAsync()).ToHashSet();

    [Fact]
    public async Task Upgrade_keeps_existing_abilities_and_applies_mapping()
    {
        var db = await LegacyDbAsync();
        await RolePermissionSeeder.SeedAsync(db);

        // Custom role that could manage roles via Role.Edit keeps that ability.
        var mgr = await KeysOf(db, "RoleManager");
        Assert.Contains("Role.Create", mgr); Assert.Contains("Role.Delete", mgr); Assert.Contains("Role.AssignPermissions", mgr);

        // Footer contact: View follows SiteSetting.View; Edit follows SiteSetting.Edit; Editor now can edit.
        Assert.Contains("FooterContact.View", await KeysOf(db, "Viewer"));
        Assert.DoesNotContain("FooterContact.Edit", await KeysOf(db, "Viewer"));
        Assert.Contains("FooterContact.Edit", await KeysOf(db, "Admin"));
        Assert.Contains("FooterContact.Edit", await KeysOf(db, "Editor"));

        // Unrelated custom role gains nothing.
        var plain = await KeysOf(db, "PlainCustom");
        Assert.Equal(["Product.View"], plain.ToArray());

        // Retired key is hidden, not deleted.
        var retired = await db.AdminPermissions.SingleAsync(p => p.PermissionKey == "AdminUser.Delete");
        Assert.False(retired.IsActive);
    }

    [Fact]
    public async Task Seeder_is_idempotent_and_respects_later_revocation()
    {
        var db = await LegacyDbAsync();
        await RolePermissionSeeder.SeedAsync(db);

        // admin revokes Editor's FooterContact.Edit
        var rp = await db.AdminRolePermissions.Include(x => x.AdminPermission)
            .SingleAsync(x => x.AdminRole!.RoleKey == "Editor" && x.AdminPermission!.PermissionKey == "FooterContact.Edit");
        db.AdminRolePermissions.Remove(rp); await db.SaveChangesAsync();

        var before = await db.AdminRolePermissions.CountAsync();
        await RolePermissionSeeder.SeedAsync(db);   // simulated app restart
        Assert.Equal(before, await db.AdminRolePermissions.CountAsync());
        Assert.DoesNotContain("FooterContact.Edit", await KeysOf(db, "Editor"));
    }
}
