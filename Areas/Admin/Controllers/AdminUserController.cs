using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Needis.Web.Data;
using Needis.Web.Helpers;
using Needis.Web.Models;
using Needis.Web.Services.Permissions;
using Needis.Web.ViewModels.Admin;

namespace Needis.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
public class AdminUserController : Controller
{
    private const string SuperAdminKey = "SuperAdmin";

    private readonly AppDbContext               _db;
    private readonly IPasswordHasher<AdminUser> _hasher;
    private readonly IPermissionService         _perm;

    public AdminUserController(AppDbContext db, IPasswordHasher<AdminUser> hasher, IPermissionService perm)
    {
        _db     = db;
        _hasher = hasher;
        _perm   = perm;
    }

    private async Task PopulateRolesAsync(int? selectedRoleId = null)
    {
        var roles = await _db.AdminRoles.AsNoTracking()
            .Where(r => r.IsActive && !r.IsDelete)
            .OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.RoleKey, r.RoleName })
            .ToListAsync();

        ViewBag.AdminRoles = new SelectList(roles, "Id", "RoleName", selectedRoleId);
    }

    /// <summary>Current account as stored in the DB (never trust cookie claims for decisions).</summary>
    private async Task<AdminUser?> GetActorAsync()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        return await _db.AdminUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
    }

    /// <summary>
    /// Validates a role selection. The role must exist, be active and not deleted; a non-SuperAdmin
    /// actor may only hand out roles whose permissions are a subset of their own (no self-escalation).
    /// </summary>
    private async Task<(AdminRole? Role, string? Error)> ResolveRoleAsync(int? roleId, AdminUser? actor)
    {
        if (roleId is null) return (null, "Please select a role.");

        var role = await _db.AdminRoles.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == roleId && r.IsActive && !r.IsDelete);
        if (role is null) return (null, "The selected role does not exist or is inactive.");

        if (actor?.Role != SuperAdminKey)
        {
            if (role.RoleKey == SuperAdminKey)
                return (null, "Only SuperAdmin can assign the SuperAdmin role.");

            var mine = (await _perm.GetUserPermissionsAsync(User)).ToHashSet();
            var wanted = await _db.AdminRolePermissions.AsNoTracking()
                .Where(rp => rp.AdminRoleId == role.Id)
                .Select(rp => rp.AdminPermission!.PermissionKey)
                .ToListAsync();
            if (wanted.Any(k => !mine.Contains(k)))
                return (null, "You cannot assign a role that grants permissions you do not have.");
        }

        return (role, null);
    }

    // ── GET Index ────────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("AdminUser.View")]
    public async Task<IActionResult> Index()
    {
        var users = await _db.AdminUsers.AsNoTracking()
            .Include(u => u.AdminRole)
            .OrderBy(u => u.Username)
            .Select(u => new AdminUserListItemViewModel
            {
                Id          = u.Id,
                Username    = u.Username,
                Email       = u.Email,
                DisplayName = u.DisplayName,
                Role        = u.AdminRole != null ? u.AdminRole.RoleName : u.Role,
                IsActive    = u.IsActive,
                LastLoginAt = u.LastLoginAt,
                CreatedAt   = u.CreatedAt,
            })
            .ToListAsync();

        return View(users);
    }

    // ── GET Create ───────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("AdminUser.Create")]
    public async Task<IActionResult> Create()
    {
        await PopulateRolesAsync();
        return View(new AdminUserCreateViewModel());
    }

    // ── POST Create ──────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("AdminUser.Create")]
    public async Task<IActionResult> Create(AdminUserCreateViewModel vm)
    {
        var (ok, res) = await SerializableTxOf.TryRunAsync(_db, () => CreateCore(vm));
        if (ok) return res!;
        ModelState.AddModelError(string.Empty, "Another change was saved at the same time. Please review and try again.");
        await PopulateRolesAsync(vm.AdminRoleId);
        return View(vm);
    }

    private async Task<IActionResult> CreateCore(AdminUserCreateViewModel vm)
    {
        if (!ModelState.IsValid) { await PopulateRolesAsync(vm.AdminRoleId); return View(vm); }

        if (await _db.AdminUsers.AnyAsync(u => u.Username == vm.Username))
        {
            ModelState.AddModelError(nameof(vm.Username), "Username already exists.");
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        if (await _db.AdminUsers.AnyAsync(u => u.Email == vm.Email))
        {
            ModelState.AddModelError(nameof(vm.Email), "Email already exists.");
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        // BUG-005: a missing/invalid role used to silently fall back to "Admin".
        var (role, roleError) = await ResolveRoleAsync(vm.AdminRoleId, await GetActorAsync());
        if (role is null)
        {
            ModelState.AddModelError(nameof(vm.AdminRoleId), roleError!);
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        var user = new AdminUser
        {
            Username    = vm.Username,
            Email       = vm.Email,
            DisplayName = !string.IsNullOrWhiteSpace(vm.DisplayName) ? vm.DisplayName : vm.Username,
            Role        = role.RoleKey,
            AdminRoleId = role.Id,
            IsActive    = vm.IsActive,
            CreatedAt   = DateTime.UtcNow,
        };
        user.PasswordHash = _hasher.HashPassword(user, vm.Password);

        _db.AdminUsers.Add(user);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"User '{user.Username}' created successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── GET Edit ─────────────────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("AdminUser.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var user = await _db.AdminUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (user.Role == SuperAdminKey && (await GetActorAsync())?.Role != SuperAdminKey) return Forbid();

        // Legacy users may only carry the Role string; preselect the matching role.
        var selectedRoleId = user.AdminRoleId ??
            (await _db.AdminRoles.AsNoTracking()
                .Where(r => r.RoleKey == user.Role && !r.IsDelete)
                .Select(r => (int?)r.Id).FirstOrDefaultAsync());

        await PopulateRolesAsync(selectedRoleId);
        return View(new AdminUserEditViewModel
        {
            Id          = user.Id,
            Username    = user.Username,
            Email       = user.Email,
            DisplayName = user.DisplayName,
            Role        = user.Role,
            AdminRoleId = selectedRoleId,
            IsActive    = user.IsActive,
        });
    }

    // ── POST Edit ────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("AdminUser.Edit")]
    public async Task<IActionResult> Edit(int id, AdminUserEditViewModel vm)
    {
        var (ok, res) = await SerializableTxOf.TryRunAsync(_db, () => EditCore(id, vm));
        if (ok) return res!;
        TempData["Error"] = "Another change was saved at the same time. Please review and try again.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> EditCore(int id, AdminUserEditViewModel vm)
    {
        if (id != vm.Id) return BadRequest();
        if (!ModelState.IsValid) { await PopulateRolesAsync(vm.AdminRoleId); return View(vm); }

        if (await _db.AdminUsers.AnyAsync(u => u.Username == vm.Username && u.Id != id))
        {
            ModelState.AddModelError(nameof(vm.Username), "Username already taken by another user.");
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        if (await _db.AdminUsers.AnyAsync(u => u.Email == vm.Email && u.Id != id))
        {
            ModelState.AddModelError(nameof(vm.Email), "Email already taken by another user.");
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        var user = await _db.AdminUsers.FindAsync(id);
        if (user is null) return NotFound();

        var actor = await GetActorAsync();
        var actorIsSuper = actor?.Role == SuperAdminKey;

        // BUG-006: only SuperAdmin may touch SuperAdmin accounts.
        if (user.Role == SuperAdminKey && !actorIsSuper) return Forbid();

        var (role, roleError) = await ResolveRoleAsync(vm.AdminRoleId, actor);
        if (role is null)
        {
            ModelState.AddModelError(nameof(vm.AdminRoleId), roleError!);
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        var isSelf = actor is not null && user.Id == actor.Id;
        var roleChanged = user.AdminRoleId != role.Id || user.Role != role.RoleKey;

        // BUG-006: no self role change for non-SuperAdmin (self-escalation).
        if (isSelf && roleChanged && !actorIsSuper)
        {
            ModelState.AddModelError(nameof(vm.AdminRoleId), "You cannot change your own role.");
            await PopulateRolesAsync(vm.AdminRoleId); return View(vm);
        }

        if (isSelf && user.Role == SuperAdminKey && role.RoleKey != SuperAdminKey)
        {
            TempData["Error"] = "You cannot remove your own SuperAdmin role.";
            return RedirectToAction(nameof(Index));
        }

        if (isSelf && !vm.IsActive)
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        // BUG-006: the Edit form bypassed the "last SuperAdmin" guard that ToggleActive has.
        if (user.Role == SuperAdminKey && user.IsActive &&
            (role.RoleKey != SuperAdminKey || !vm.IsActive))
        {
            var activeSuperAdmins = await _db.AdminUsers.CountAsync(u => u.Role == SuperAdminKey && u.IsActive);
            if (activeSuperAdmins <= 1)
            {
                TempData["Error"] = "Cannot demote or deactivate the last active SuperAdmin account.";
                return RedirectToAction(nameof(Index));
            }
        }

        user.Username    = vm.Username;
        user.Email       = vm.Email;
        user.DisplayName = !string.IsNullOrWhiteSpace(vm.DisplayName) ? vm.DisplayName : vm.Username;
        user.Role        = role.RoleKey;
        user.AdminRoleId = role.Id;
        user.IsActive    = vm.IsActive;

        await _db.SaveChangesAsync();

        TempData["Success"] = $"User '{user.Username}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── GET ChangePassword ───────────────────────────────────────────────────

    [HttpGet]
    [RequirePermission("AdminUser.Edit")]
    public async Task<IActionResult> ChangePassword(int id)
    {
        var user = await _db.AdminUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (user.Role == SuperAdminKey && (await GetActorAsync())?.Role != SuperAdminKey) return Forbid();

        return View(new AdminUserChangePasswordViewModel { Id = user.Id, Username = user.Username });
    }

    // ── POST ChangePassword ──────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("AdminUser.Edit")]
    public async Task<IActionResult> ChangePassword(int id, AdminUserChangePasswordViewModel vm)
    {
        if (id != vm.Id) return BadRequest();
        if (!ModelState.IsValid) return View(vm);

        var user = await _db.AdminUsers.FindAsync(id);
        if (user is null) return NotFound();

        // BUG-006: an Admin could reset a SuperAdmin's password and take the account over.
        if (user.Role == SuperAdminKey && (await GetActorAsync())?.Role != SuperAdminKey) return Forbid();

        user.PasswordHash = _hasher.HashPassword(user, vm.NewPassword);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Password for '{user.Username}' changed successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── POST ToggleActive ────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("AdminUser.Edit")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var (ok, res) = await SerializableTxOf.TryRunAsync(_db, () => ToggleActiveCore(id));
        if (ok) return res!;
        TempData["Error"] = "Another change was saved at the same time. Please review and try again.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> ToggleActiveCore(int id)
    {
        var user = await _db.AdminUsers.FindAsync(id);
        if (user is null) return NotFound();

        var actor = await GetActorAsync();
        if (user.Role == SuperAdminKey && actor?.Role != SuperAdminKey) return Forbid();

        if (actor is not null && user.Id == actor.Id && user.IsActive)
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        if (user.Role == SuperAdminKey && user.IsActive)
        {
            var activeSuperAdminCount = await _db.AdminUsers
                .CountAsync(u => u.Role == SuperAdminKey && u.IsActive);

            if (activeSuperAdminCount <= 1)
            {
                TempData["Error"] = "Cannot deactivate the last active SuperAdmin account.";
                return RedirectToAction(nameof(Index));
            }
        }

        user.IsActive = !user.IsActive;
        await _db.SaveChangesAsync();

        TempData["Success"] = user.IsActive
            ? $"User '{user.Username}' has been activated."
            : $"User '{user.Username}' has been deactivated.";

        return RedirectToAction(nameof(Index));
    }
}
