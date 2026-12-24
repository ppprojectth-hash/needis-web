using System.Text;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Services.Permissions;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>Generates docs/qa/admin-audit/ROLE_PERMISSION_MATRIX.md from the real seeder output
/// (set NEEDIS_WRITE_MATRIX=1). Also asserts the matrix invariants that must always hold.</summary>
public class RolePermissionMatrixGenerator
{
    [Fact]
    public async Task Matrix_matches_policy_and_is_exportable()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await RolePermissionSeeder.SeedAsync(db);

        var roles = await db.AdminRoles.OrderBy(r => r.Id).ToListAsync();
        var map = (await db.AdminRolePermissions.Select(rp => new { rp.AdminRole!.RoleKey, rp.AdminPermission!.PermissionKey }).ToListAsync())
            .GroupBy(x => x.RoleKey).ToDictionary(g => g.Key, g => g.Select(x => x.PermissionKey).ToHashSet());

        // invariants
        Assert.DoesNotContain("Role.AssignPermissions", map["Admin"]);
        Assert.DoesNotContain("Role.Create", map["Editor"]);
        Assert.Contains("FooterContact.Edit", map["Editor"]);
        Assert.DoesNotContain("Product.Edit", map["Sales"]);
        Assert.All(map["Viewer"], k => Assert.True(k.EndsWith(".View"), $"Viewer holds write permission {k}"));

        if (Environment.GetEnvironmentVariable("NEEDIS_WRITE_MATRIX") != "1") return;

        var sb = new StringBuilder("# Role-Permission Matrix (generated from RolePermissionSeeder)\n\n");
        sb.AppendLine("Custom roles start empty and receive only what an authorised admin assigns. Existing custom roles keep their mapping; new keys were mapped once from their legacy source (see PermissionCatalog.InheritedFrom).\n");
        sb.Append("| Module | Permission |");
        foreach (var r in roles) sb.Append($" {r.RoleKey} |");
        sb.Append("\n|---|---|"); foreach (var _ in roles) sb.Append("---|"); sb.AppendLine();
        foreach (var p in PermissionCatalog.All)
        {
            sb.Append($"| {p.Module} | `{p.Key}` |");
            foreach (var r in roles)
                sb.Append(r.RoleKey == "SuperAdmin" || (map.TryGetValue(r.RoleKey, out var s) && s.Contains(p.Key)) ? " ✔ |" : " |");
            sb.AppendLine();
        }
        File.WriteAllText(Path.Combine(PermissionCatalogTests.RepoRoot(), "docs", "qa", "admin-audit", "ROLE_PERMISSION_MATRIX.md"), sb.ToString());
    }
}
