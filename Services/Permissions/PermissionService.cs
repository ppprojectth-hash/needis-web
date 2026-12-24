using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;

namespace Needis.Web.Services.Permissions;

public class PermissionService : IPermissionService
{
    private readonly AppDbContext _db;

    // Per-request cache (service is Scoped)
    private int?          _cachedUserId;
    private bool          _cachedIsActiveSuperAdmin;
    private List<string>? _cachedPermissions;

    public PermissionService(AppDbContext db) => _db = db;

    // Claim-based check is only a UI hint; authorization decisions use HasPermissionAsync,
    // which re-validates the account against the database (BUG-002).
    public bool IsSuperAdmin(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Role) == "SuperAdmin";

    public async Task<bool> HasPermissionAsync(ClaimsPrincipal user, string permissionKey)
    {
        if (user.Identity?.IsAuthenticated != true) return false;

        var permissions = await GetUserPermissionsAsync(user);
        if (_cachedIsActiveSuperAdmin) return true;
        return permissions.Contains(permissionKey);
    }

    public async Task<List<string>> GetUserPermissionsAsync(ClaimsPrincipal user)
    {
        var userIdStr = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
            return [];

        if (_cachedUserId == userId && _cachedPermissions is not null)
            return _cachedPermissions;

        _cachedUserId = userId;
        _cachedIsActiveSuperAdmin = false;

        var adminUser = await _db.AdminUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId);

        // Deactivated / removed accounts lose access immediately, even with a live cookie.
        if (adminUser is null || !adminUser.IsActive)
        {
            _cachedPermissions = [];
            return _cachedPermissions;
        }

        // Role is read from the database, not from the (possibly stale) cookie claim.
        if (adminUser.Role == "SuperAdmin")
            _cachedIsActiveSuperAdmin = true;

        // Prefer linked AdminRoleId; fall back to Role string lookup.
        // BUG-007: a deactivated/deleted role must grant nothing (it used to stay effective).
        int? roleId = null;
        if (adminUser.AdminRoleId is not null)
        {
            roleId = await _db.AdminRoles.AsNoTracking()
                .Where(r => r.Id == adminUser.AdminRoleId && r.IsActive && !r.IsDelete)
                .Select(r => (int?)r.Id).FirstOrDefaultAsync();
        }
        else if (!string.IsNullOrEmpty(adminUser.Role))
        {
            var fallback = await _db.AdminRoles.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RoleKey == adminUser.Role && r.IsActive && !r.IsDelete);
            roleId = fallback?.Id;
        }

        if (roleId is null)
        {
            _cachedPermissions = [];
            return _cachedPermissions;
        }

        _cachedPermissions = await _db.AdminRolePermissions
            .AsNoTracking()
            .Where(rp => rp.AdminRoleId == roleId)
            .Join(_db.AdminPermissions,
                  rp => rp.AdminPermissionId,
                  p  => p.Id,
                  (rp, p) => new { p.PermissionKey, p.IsActive, p.IsDelete })
            .Where(x => x.IsActive && !x.IsDelete)
            .Select(x => x.PermissionKey)
            .ToListAsync();

        return _cachedPermissions;
    }
}
