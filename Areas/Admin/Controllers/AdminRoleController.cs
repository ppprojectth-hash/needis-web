using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Helpers;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Needis.Web.ViewModels.Admin;

namespace Needis.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
public class AdminRoleController : Controller
{
    private const string ConflictMessage = "Another change was saved at the same time. Please review and try again.";

    private readonly AppDbContext _db;
    private readonly IPermissionService _perm;

    public AdminRoleController(AppDbContext db, IPermissionService perm)
    {
        _db = db;
        _perm = perm;
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private int ActorId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private async Task<bool> IsActorSuperAdminAsync() =>
        await _db.AdminUsers.AsNoTracking().AnyAsync(u => u.Id == ActorId && u.IsActive && u.Role == "SuperAdmin");

    /// <summary>Keys the actor may hand out: everything for SuperAdmin, otherwise exactly what they hold.</summary>
    private async Task<HashSet<string>?> GrantableKeysAsync() =>
        await IsActorSuperAdminAsync() ? null : (await _perm.GetUserPermissionsAsync(User)).ToHashSet();

    private async Task<bool> ActorUsesRoleAsync(AdminRole role) =>
        await _db.AdminUsers.AsNoTracking()
            .AnyAsync(u => u.Id == ActorId && (u.AdminRoleId == role.Id || u.Role == role.RoleKey));

    private async Task<string?> ValidateNewRoleAsync(string key, string name, int? ignoreId = null)
    {
        // RoleKey has a unique index that also covers soft-deleted rows; compare case-insensitively.
        var keyLower = key.ToLower();
        if (await _db.AdminRoles.AnyAsync(r => r.RoleKey.ToLower() == keyLower))
            return "This role key is already in use.";

        var nameLower = name.ToLower();
        if (await _db.AdminRoles.AnyAsync(r => !r.IsDelete && r.Id != ignoreId && r.RoleName.ToLower() == nameLower))
            return "A role with this name already exists.";
        return null;
    }

    // ── Index ────────────────────────────────────────────────────────────────

    [RequirePermission("Role.View")]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Roles & Permissions";

        var roles = await _db.AdminRoles.AsNoTracking()
            .Where(r => !r.IsDelete)
            .Select(r => new AdminRoleListItemViewModel
            {
                Id              = r.Id,
                RoleKey         = r.RoleKey,
                RoleName        = r.RoleName,
                Description     = r.Description,
                IsSystem        = r.IsSystem,
                IsActive        = r.IsActive,
                PermissionCount = r.RolePermissions.Count(rp => rp.AdminPermission!.IsActive && !rp.AdminPermission.IsDelete),
                UserCount       = r.AdminUsers.Count(u => u.IsActive),
            })
            .OrderBy(r => r.Id)
            .ToListAsync();

        return View(roles);
    }

    // ── Details ──────────────────────────────────────────────────────────────

    [RequirePermission("Role.View")]
    public async Task<IActionResult> Details(int id)
    {
        var role = await _db.AdminRoles.AsNoTracking()
            .Include(r => r.RolePermissions)
                .ThenInclude(rp => rp.AdminPermission)
            .FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);

        if (role is null) return NotFound();

        var assignedKeys = role.RolePermissions
            .Where(rp => rp.AdminPermission != null)
            .Select(rp => rp.AdminPermission!.PermissionKey)
            .ToHashSet();

        var vm = new AdminRoleDetailsViewModel
        {
            Id          = role.Id,
            RoleKey     = role.RoleKey,
            RoleName    = role.RoleName,
            Description = role.Description,
            IsSystem    = role.IsSystem,
            IsActive    = role.IsActive,
            UserCount   = await _db.AdminUsers.CountAsync(u => u.AdminRoleId == role.Id && u.IsActive),
            PermissionGroups = await BuildGroupsAsync(
                role.RoleKey == "SuperAdmin" ? null : assignedKeys.Select(k => k).ToHashSet(),
                role.RoleKey == "SuperAdmin"),
        };

        return View(vm);
    }

    private async Task<List<AdminPermissionGroupViewModel>> BuildGroupsAsync(
        HashSet<string>? selectedKeys, bool allSelected, HashSet<string>? grantable = null, bool restrict = false)
    {
        var allPerms = await _db.AdminPermissions.AsNoTracking()
            .Where(p => p.IsActive && !p.IsDelete)
            .OrderBy(p => p.DisplayOrder)
            .ToListAsync();

        return allPerms
            .GroupBy(p => p.PermissionGroup)
            .Select(g => new AdminPermissionGroupViewModel
            {
                GroupName = g.Key,
                Permissions = g.Select(p => new AdminPermissionSelectItemViewModel
                {
                    Id             = p.Id,
                    PermissionKey  = p.PermissionKey,
                    PermissionName = p.PermissionName,
                    Description    = p.Description,
                    IsSelected     = allSelected || (selectedKeys?.Contains(p.PermissionKey) ?? false),
                    CanGrant       = !restrict || (grantable?.Contains(p.PermissionKey) ?? true),
                }).ToList(),
            })
            .ToList();
    }

    // ── Create ───────────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("Role.Create")]
    public IActionResult Create() => View(new AdminRoleCreateViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    [RequirePermission("Role.Create")]
    public async Task<IActionResult> Create(AdminRoleCreateViewModel vm)
    {
        vm.RoleKey  = (vm.RoleKey  ?? string.Empty).Trim();
        vm.RoleName = (vm.RoleName ?? string.Empty).Trim();
        if (!ModelState.IsValid) return View(vm);

        AdminRole? role = null;
        string? error = null;
        var ok = await SerializableTx.TryRunAsync(_db, async () =>
        {
            error = await ValidateNewRoleAsync(vm.RoleKey, vm.RoleName);
            if (error is not null) return;
            role = new AdminRole
            {
                RoleKey = vm.RoleKey, RoleName = vm.RoleName, Description = vm.Description,
                IsActive = vm.IsActive, IsSystem = false, CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name,
            };
            _db.AdminRoles.Add(role);
            await _db.SaveChangesAsync();
        });

        if (!ok)
        {   // lost a race against a concurrent create with the same key/name
            ModelState.AddModelError(nameof(vm.RoleKey), "This role key is already in use.");
            return View(vm);
        }
        if (error is not null)
        {
            ModelState.AddModelError(error.Contains("key") ? nameof(vm.RoleKey) : nameof(vm.RoleName), error);
            return View(vm);
        }

        TempData["Success"] = $"Role '{role!.RoleName}' created. Assign its permissions below.";
        return RedirectToAction(nameof(Permissions), new { id = role.Id });
    }

    // ── Clone ────────────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("Role.Create")]
    [RequirePermission("Role.AssignPermissions")]
    public async Task<IActionResult> Clone(int id)
    {
        var source = await _db.AdminRoles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);
        if (source is null) return NotFound();

        return View(new AdminRoleCloneViewModel
        {
            SourceRoleId = source.Id, SourceRoleName = source.RoleName,
            RoleKey = source.RoleKey + "Copy", RoleName = source.RoleName + " (Copy)", Description = source.Description,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequirePermission("Role.Create")]
    [RequirePermission("Role.AssignPermissions")]
    public async Task<IActionResult> Clone(int id, AdminRoleCloneViewModel vm)
    {
        vm.RoleKey  = (vm.RoleKey  ?? string.Empty).Trim();
        vm.RoleName = (vm.RoleName ?? string.Empty).Trim();
        vm.SourceRoleId = id;
        if (!ModelState.IsValid) return View(vm);

        AdminRole? created = null;
        string? error = null;
        string? denied = null;

        var ok = await SerializableTx.TryRunAsync(_db, async () =>
        {
            var source = await _db.AdminRoles.AsNoTracking()
                .Include(r => r.RolePermissions).ThenInclude(rp => rp.AdminPermission)
                .FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);
            if (source is null) { error = "NOTFOUND"; return; }

            // The SuperAdmin role has an implicit "all"; its clone receives every active permission.
            var activePerms = source.RolePermissions
                .Where(rp => rp.AdminPermission is { IsActive: true, IsDelete: false })
                .Select(rp => rp.AdminPermission!).ToList();
            var toCopy = source.RoleKey == "SuperAdmin"
                ? await _db.AdminPermissions.AsNoTracking().Where(p => p.IsActive && !p.IsDelete).ToListAsync()
                : activePerms;

            // Clone must never be a way to gain permissions the actor does not hold.
            if (!await IsActorSuperAdminAsync())
            {
                var mine = (await _perm.GetUserPermissionsAsync(User)).ToHashSet();
                var extra = toCopy.Where(p => !mine.Contains(p.PermissionKey)).Select(p => p.PermissionKey).ToList();
                if (extra.Count > 0) { denied = string.Join(", ", extra); return; }
            }

            error = await ValidateNewRoleAsync(vm.RoleKey, vm.RoleName);
            if (error is not null) return;

            created = new AdminRole
            {
                RoleKey = vm.RoleKey, RoleName = vm.RoleName, Description = vm.Description,
                IsActive = true, IsSystem = false, CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name,
            };
            _db.AdminRoles.Add(created);
            await _db.SaveChangesAsync();
            _db.AdminRolePermissions.AddRange(toCopy.Select(p => new AdminRolePermission
            {
                AdminRoleId = created.Id, AdminPermissionId = p.Id, CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name,
            }));
            await _db.SaveChangesAsync();
        });

        if (!ok) { ModelState.AddModelError(nameof(vm.RoleKey), "This role key is already in use."); return View(vm); }
        if (error == "NOTFOUND") return NotFound();
        if (denied is not null)
        {
            TempData["Warning"] = $"You cannot clone this role because it holds permissions you do not have: {denied}.";
            return RedirectToAction(nameof(Index));
        }
        if (error is not null)
        {
            ModelState.AddModelError(error.Contains("key") ? nameof(vm.RoleKey) : nameof(vm.RoleName), error);
            return View(vm);
        }

        TempData["Success"] = $"Role '{created!.RoleName}' cloned. Review its permissions.";
        return RedirectToAction(nameof(Permissions), new { id = created.Id });
    }

    // ── Delete (soft) ────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    [RequirePermission("Role.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        string? warning = null;
        string? success = null;
        var found = true;

        var ok = await SerializableTx.TryRunAsync(_db, async () =>
        {
            var role = await _db.AdminRoles.FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);
            if (role is null) { found = false; return; }

            if (role.IsSystem || role.RoleKey == "SuperAdmin") { warning = "System roles cannot be deleted."; return; }
            if (await ActorUsesRoleAsync(role)) { warning = "You cannot delete the role you are currently using."; return; }

            var inUse = await _db.AdminUsers.CountAsync(u => u.AdminRoleId == id || u.Role == role.RoleKey);
            if (inUse > 0)
            {
                warning = $"Role '{role.RoleName}' is assigned to {inUse} user(s). Reassign them before deleting.";
                return;
            }

            role.IsDelete  = true;
            role.IsActive  = false;
            role.UpdatedAt = DateTime.UtcNow;
            role.UpdatedBy = User.Identity?.Name;
            await _db.SaveChangesAsync();
            success = $"Role '{role.RoleName}' deleted.";
        });

        if (!ok) { TempData["Warning"] = ConflictMessage; return RedirectToAction(nameof(Index)); }
        if (!found) return NotFound();
        if (warning is not null) TempData["Warning"] = warning;
        if (success is not null) TempData["Success"] = success;
        return RedirectToAction(nameof(Index));
    }

    // ── Edit ─────────────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("Role.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var role = await _db.AdminRoles.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);

        if (role is null) return NotFound();

        return View(new AdminRoleEditViewModel
        {
            Id          = role.Id,
            RoleKey     = role.RoleKey,
            RoleName    = role.RoleName,
            Description = role.Description,
            IsSystem    = role.IsSystem,
            IsActive    = role.IsActive,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequirePermission("Role.Edit")]
    public async Task<IActionResult> Edit(int id, AdminRoleEditViewModel vm)
    {
        if (id != vm.Id) return BadRequest();
        if (!ModelState.IsValid) return View(vm);

        var role = await _db.AdminRoles.FindAsync(id);
        if (role is null || role.IsDelete) return NotFound();

        // Built-in roles (and SuperAdmin) can only be changed by a SuperAdmin.
        if (role.IsSystem && !await IsActorSuperAdminAsync())
        {
            ModelState.AddModelError(string.Empty, "Built-in roles can only be changed by a SuperAdmin.");
            return View(vm);
        }

        if (role.RoleKey == "SuperAdmin" && !vm.IsActive)
        {
            ModelState.AddModelError(nameof(vm.IsActive), "The SuperAdmin role cannot be deactivated.");
            return View(vm);
        }

        // Deactivating your own role would lock you out.
        if (!vm.IsActive && role.IsActive && await ActorUsesRoleAsync(role))
        {
            ModelState.AddModelError(nameof(vm.IsActive), "You cannot deactivate the role you are currently using.");
            return View(vm);
        }

        var nameLower = vm.RoleName.Trim().ToLower();
        if (await _db.AdminRoles.AnyAsync(r => !r.IsDelete && r.Id != id && r.RoleName.ToLower() == nameLower))
        {
            ModelState.AddModelError(nameof(vm.RoleName), "A role with this name already exists.");
            return View(vm);
        }

        // RoleKey is immutable (it is referenced by AdminUser.Role)
        role.RoleName    = vm.RoleName.Trim();
        role.Description = vm.Description;
        role.IsActive    = vm.IsActive;
        role.UpdatedAt   = DateTime.UtcNow;
        role.UpdatedBy   = User.Identity?.Name;

        await _db.SaveChangesAsync();

        TempData["Success"] = $"Role '{role.RoleName}' updated.";
        return RedirectToAction(nameof(Index));
    }

    // ── Permissions ──────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("Role.View")]
    public async Task<IActionResult> Permissions(int id)
    {
        var role = await _db.AdminRoles.AsNoTracking()
            .Include(r => r.RolePermissions).ThenInclude(rp => rp.AdminPermission)
            .FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);

        if (role is null) return NotFound();

        var assigned = role.RolePermissions
            .Where(rp => rp.AdminPermission != null)
            .Select(rp => rp.AdminPermission!.PermissionKey).ToHashSet();

        var grantable = await GrantableKeysAsync();
        var canAssign = await _perm.HasPermissionAsync(User, "Role.AssignPermissions");

        return View(new AdminRolePermissionsViewModel
        {
            RoleId   = role.Id,
            RoleKey  = role.RoleKey,
            RoleName = role.RoleName,
            IsSystem = role.IsSystem,
            CanAssign = canAssign,
            IsOwnRole = await ActorUsesRoleAsync(role),
            Groups   = await BuildGroupsAsync(assigned, false, grantable, restrict: grantable is not null),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequirePermission("Role.AssignPermissions")]
    public async Task<IActionResult> UpdatePermissions(int id, int[]? selectedPermissionIds)
    {
        string? warning = null;
        string? success = null;
        var found = true;

        var ok = await SerializableTx.TryRunAsync(_db, async () =>
        {
            var role = await _db.AdminRoles.FirstOrDefaultAsync(r => r.Id == id && !r.IsDelete);
            if (role is null) { found = false; return; }

            // SuperAdmin must always keep all permissions
            if (role.RoleKey == "SuperAdmin")
            {
                warning = "SuperAdmin permissions are managed automatically and cannot be changed here.";
                return;
            }

            if (role.IsSystem && !await IsActorSuperAdminAsync())
            {
                warning = "Built-in roles can only be changed by a SuperAdmin.";
                return;
            }

            // Only real, active permissions may be assigned (tampered/stale ids, duplicates).
            var requested = (selectedPermissionIds ?? []).Distinct().ToList();
            var valid = await _db.AdminPermissions.AsNoTracking()
                .Where(p => requested.Contains(p.Id) && p.IsActive && !p.IsDelete)
                .Select(p => new { p.Id, p.PermissionKey })
                .ToListAsync();
            if (valid.Count != requested.Count)
            {
                warning = "Some selected permissions do not exist or are inactive. Nothing was saved.";
                return;
            }

            var existing = await _db.AdminRolePermissions
                .Include(rp => rp.AdminPermission)
                .Where(rp => rp.AdminRoleId == id).ToListAsync();

            var grantable = await GrantableKeysAsync();   // null => SuperAdmin, unrestricted
            if (grantable is not null)
            {
                // No self-escalation: not on your own role, not beyond your own permissions.
                if (await ActorUsesRoleAsync(role))
                {
                    warning = "You cannot change the permissions of the role you are currently using.";
                    return;
                }
                var heldAlready = existing.Select(rp => rp.AdminPermissionId).ToHashSet();
                if (valid.Any(p => !grantable.Contains(p.PermissionKey) && !heldAlready.Contains(p.Id)))
                {
                    warning = "You cannot grant permissions you do not hold yourself. Nothing was saved.";
                    return;
                }
                // Permissions the actor cannot manage stay exactly as they are.
                var validIds = valid.Select(p => p.Id).ToHashSet();
                var keep = existing.Where(rp => rp.AdminPermission != null &&
                                               !grantable.Contains(rp.AdminPermission.PermissionKey)).ToList();
                foreach (var k in keep) validIds.Add(k.AdminPermissionId);
                valid = await _db.AdminPermissions.AsNoTracking()
                    .Where(p => validIds.Contains(p.Id)).Select(p => new { p.Id, p.PermissionKey }).ToListAsync();
            }

            // Replace the mapping within ONE SaveChanges (single transaction): no window with zero permissions.
            var wantedIds = valid.Select(p => p.Id).ToHashSet();
            _db.AdminRolePermissions.RemoveRange(existing.Where(rp => !wantedIds.Contains(rp.AdminPermissionId)));
            var haveIds = existing.Select(rp => rp.AdminPermissionId).ToHashSet();
            _db.AdminRolePermissions.AddRange(valid.Where(p => !haveIds.Contains(p.Id)).Select(p => new AdminRolePermission
            {
                AdminRoleId = id, AdminPermissionId = p.Id, CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name,
            }));
            await _db.SaveChangesAsync();

            success = $"Permissions for '{role.RoleName}' updated. {valid.Count} permission(s) assigned.";
        });

        if (!ok) { TempData["Warning"] = ConflictMessage; return RedirectToAction(nameof(Permissions), new { id }); }
        if (!found) return NotFound();
        if (warning is not null) TempData["Warning"] = warning;
        if (success is not null) TempData["Success"] = success;
        return RedirectToAction(nameof(Permissions), new { id });
    }
}
