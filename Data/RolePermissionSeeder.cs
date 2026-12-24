using Microsoft.EntityFrameworkCore;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;

namespace Needis.Web.Data;

public static class RolePermissionSeeder
{
    private static readonly string[] AllKeys = PermissionCatalog.AllKeys.ToArray();

    // Role management is a SuperAdmin duty by default (unchanged from before: Admin never had Role.Edit).
    private static readonly string[] RoleManagementKeys =
        ["Role.Edit", "Role.Create", "Role.Delete", "Role.AssignPermissions"];

    // ── Role definitions with their default permission sets ───────────────────
    public static readonly (string Key, string Name, string? Desc, bool IsSystem, string[] PermKeys)[] Roles =
    [
        ("SuperAdmin", "Super Administrator", "Full access to everything", true, AllKeys),

        ("Admin", "Administrator", "Manage most content", true,
            AllKeys.Where(k => !RoleManagementKeys.Contains(k)).ToArray()),

        ("Editor", "Content Editor", "Manage public content", true,
        [
            "Dashboard.View",
            "SiteSetting.View",
            "FooterContact.View", "FooterContact.Edit",
            "Banner.View",    "Banner.Create",    "Banner.Edit",    "Banner.Delete",
            "HomePopup.View", "HomePopup.Create", "HomePopup.Edit", "HomePopup.Delete",
            "SiteText.View",  "SiteText.Edit",
            "Category.View",  "Category.Create",  "Category.Edit",  "Category.Delete",
            "Product.View",   "Product.Create",   "Product.Edit",   "Product.Delete",
            "ProductSale.View", "ProductSale.Edit",
            "About.View",     "About.Edit",
            "Service.View",   "Service.Edit",
            "Activity.View",  "Activity.Edit",
            "Media.View",     "Media.Upload",   "Media.Edit",
            "Seo.View",       "Seo.Edit",
            "Manual.View",
        ]),

        ("Sales", "Sales Staff", "Manage quotations and messages", true,
        [
            "Dashboard.View",
            "Product.View", "ProductSale.View", "Service.View", "Activity.View",
            "Quotation.View",      "Quotation.Edit",
            "ContactMessage.View", "ContactMessage.Edit",
            "EmailLog.View",
            "Manual.View",
        ]),

        ("Viewer", "Viewer", "Read-only access to dashboard and reports", true,
        [
            "Dashboard.View",
            "Product.View", "ProductSale.View", "Category.View",
            "HomePopup.View",
            "About.View",   "Service.View",  "Activity.View",
            "FooterContact.View",
            "Quotation.View", "ContactMessage.View",
            "UsageStatistic.View", "EmailLog.View",
            "Media.View",
            "Seo.View",
            "Manual.View",
        ]),
    ];

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedAsync(db);
    }

    public static async Task SeedAsync(AppDbContext db)
    {
        // ── Sync permission catalog (add missing, refresh text, retire unknown) ──
        var existing = await db.AdminPermissions.ToListAsync();
        var existingKeys = existing.Select(p => p.PermissionKey).ToHashSet();
        var newKeys = new List<string>();

        foreach (var def in PermissionCatalog.All)
        {
            var row = existing.FirstOrDefault(p => p.PermissionKey == def.Key);
            if (row is null)
            {
                db.AdminPermissions.Add(new AdminPermission
                {
                    PermissionKey   = def.Key,
                    PermissionGroup = def.Module,
                    PermissionName  = def.Name,
                    Description     = def.Description,
                    DisplayOrder    = def.Order,
                    IsActive        = true,
                    CreatedAt       = DateTime.UtcNow,
                    CreatedBy       = "Seeder",
                });
                newKeys.Add(def.Key);
            }
            else
            {
                row.PermissionGroup = def.Module;
                row.PermissionName  = def.Name;
                row.Description     = def.Description;
                row.DisplayOrder    = def.Order;
                row.IsActive        = true;
                row.IsDelete        = false;
            }
        }

        // Permissions that nothing enforces are hidden from the UI (kept in DB for history).
        foreach (var p in existing.Where(p => !PermissionCatalog.Contains(p.PermissionKey)))
            p.IsActive = false;

        await db.SaveChangesAsync();

        var permDict = await db.AdminPermissions.AsNoTracking()
            .Where(p => !p.IsDelete && p.IsActive)
            .ToDictionaryAsync(p => p.PermissionKey, p => p.Id);

        // ── Seed roles and their permissions ─────────────────────────────────
        foreach (var (roleKey, roleName, desc, isSystem, permKeys) in Roles)
        {
            var role = await db.AdminRoles.FirstOrDefaultAsync(r => r.RoleKey == roleKey);
            var created = false;
            if (role is null)
            {
                role = new AdminRole
                {
                    RoleKey = roleKey, RoleName = roleName, Description = desc, IsSystem = isSystem,
                    IsActive = true, IsDelete = false, CreatedAt = DateTime.UtcNow, CreatedBy = "Seeder",
                };
                db.AdminRoles.Add(role);
                await db.SaveChangesAsync();
                created = true;
            }

            // Only seed the full default set if none exist yet (preserves custom edits)
            if (created || !await db.AdminRolePermissions.AnyAsync(rp => rp.AdminRoleId == role.Id))
            {
                db.AdminRolePermissions.AddRange(permKeys.Where(permDict.ContainsKey).Select(k => new AdminRolePermission
                {
                    AdminRoleId = role.Id, AdminPermissionId = permDict[k], CreatedAt = DateTime.UtcNow, CreatedBy = "Seeder",
                }));
                await db.SaveChangesAsync();
            }
        }

        // ── One-time backward-compatibility grants for keys created in this run ──
        // (never re-applied afterwards, so an admin's later revocation is respected)
        foreach (var key in newKeys.Where(permDict.ContainsKey))
        {
            var permId = permDict[key];
            var targetRoleIds = new HashSet<int>();

            if (PermissionCatalog.InheritedFrom.TryGetValue(key, out var sources))
            {
                var ids = await db.AdminRolePermissions.AsNoTracking()
                    .Where(rp => sources.Contains(rp.AdminPermission!.PermissionKey))
                    .Select(rp => rp.AdminRoleId).ToListAsync();
                foreach (var id in ids) targetRoleIds.Add(id);
            }
            if (PermissionCatalog.SystemRoleGrantsForNewKeys.TryGetValue(key, out var roleKeys))
            {
                var ids = await db.AdminRoles.AsNoTracking()
                    .Where(r => roleKeys.Contains(r.RoleKey)).Select(r => r.Id).ToListAsync();
                foreach (var id in ids) targetRoleIds.Add(id);
            }

            foreach (var roleId in targetRoleIds)
            {
                if (await db.AdminRolePermissions.AnyAsync(rp => rp.AdminRoleId == roleId && rp.AdminPermissionId == permId))
                    continue;
                db.AdminRolePermissions.Add(new AdminRolePermission
                    { AdminRoleId = roleId, AdminPermissionId = permId, CreatedAt = DateTime.UtcNow, CreatedBy = "Seeder" });
            }
        }
        await db.SaveChangesAsync();

        // ── Link existing SuperAdmin users to the SuperAdmin role ─────────────
        var superAdminRole = await db.AdminRoles.AsNoTracking().FirstOrDefaultAsync(r => r.RoleKey == "SuperAdmin");
        if (superAdminRole is not null)
        {
            var unlinked = await db.AdminUsers.Where(u => u.Role == "SuperAdmin" && u.AdminRoleId == null).ToListAsync();
            foreach (var u in unlinked) u.AdminRoleId = superAdminRole.Id;
            if (unlinked.Count > 0) await db.SaveChangesAsync();
        }
    }
}
