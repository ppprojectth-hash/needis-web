namespace Needis.Web.Services.Permissions;

/// <summary>One enforceable permission. Every entry MUST be enforced by a [RequirePermission] or a view check
/// (guarded by PermissionCatalogTests); keys without enforcement must not be added.</summary>
public sealed record PermissionDef(string Key, string Module, string Name, string Description, int Order);

/// <summary>
/// The single source of truth for permissions. Policies (Program.cs), seeding and the role UI all derive from it.
/// Permissions are static on purpose: a key is only meaningful if code enforces it.
/// </summary>
public static class PermissionCatalog
{
    private static PermissionDef P(string key, string module, string name, string desc, int order) =>
        new(key, module, name, desc, order);

    public static readonly IReadOnlyList<PermissionDef> All =
    [
        P("Dashboard.View", "Dashboard", "View dashboard", "See the dashboard summary and charts.", 1),

        P("AdminUser.View",   "Admin Users", "View admin users",   "See the list of admin accounts.", 10),
        P("AdminUser.Create", "Admin Users", "Create admin users", "Add new admin accounts and choose their role.", 11),
        P("AdminUser.Edit",   "Admin Users", "Edit admin users",   "Edit accounts, change role, activate/deactivate, reset passwords.", 12),

        P("Role.View",              "Roles & Permissions", "View roles",         "See roles and the permissions each role holds.", 14),
        P("Role.Create",            "Roles & Permissions", "Create / clone roles","Add a new role or clone an existing role.", 15),
        P("Role.Edit",              "Roles & Permissions", "Edit roles",          "Change role name, description and active status.", 16),
        P("Role.Delete",            "Roles & Permissions", "Delete roles",        "Delete custom roles that have no users.", 17),
        P("Role.AssignPermissions", "Roles & Permissions", "Assign permissions",  "Add or remove permissions of a role (only permissions you hold yourself).", 18),

        P("SiteSetting.View", "Site Settings", "View site settings", "See general website settings.", 20),
        P("SiteSetting.Edit", "Site Settings", "Edit site settings", "Change general website settings.", 21),
        P("FooterContact.View", "Footer Contact", "View footer contact", "See the footer contact details.", 22),
        P("FooterContact.Edit", "Footer Contact", "Edit footer contact", "Change the address, phone, e-mail and social links in the footer.", 23),
        P("UsageStatistic.View", "Site Settings", "View usage statistics", "See website visit statistics.", 24),

        P("Banner.View",   "Banners", "View banners",   "See home banners.", 30),
        P("Banner.Create", "Banners", "Create banners", "Add home banners.", 31),
        P("Banner.Edit",   "Banners", "Edit banners",   "Edit, activate and reorder banners.", 32),
        P("Banner.Delete", "Banners", "Delete banners", "Delete banners.", 33),

        P("HomePopup.View",   "Home Popups", "View popups",   "See home page popups.", 35),
        P("HomePopup.Create", "Home Popups", "Create popups", "Add popups.", 36),
        P("HomePopup.Edit",   "Home Popups", "Edit popups",   "Edit and schedule popups.", 37),
        P("HomePopup.Delete", "Home Popups", "Delete popups", "Delete popups.", 38),

        P("SiteText.View", "Website Texts", "View website texts", "See editable public wording.", 40),
        P("SiteText.Edit", "Website Texts", "Edit website texts", "Change public wording.", 41),

        P("Category.View",   "Product Categories", "View categories",   "See product categories.", 50),
        P("Category.Create", "Product Categories", "Create categories", "Add categories.", 51),
        P("Category.Edit",   "Product Categories", "Edit categories",   "Edit categories.", 52),
        P("Category.Delete", "Product Categories", "Delete categories", "Delete categories.", 53),

        P("Product.View",   "Products", "View products",   "See products, specifications and product sales.", 55),
        P("Product.Create", "Products", "Create products", "Add products.", 56),
        P("Product.Edit",   "Products", "Edit products",   "Edit products, specifications and product sales/promotions.", 57),
        P("Product.Delete", "Products", "Delete products", "Delete products.", 58),

        P("ProductSale.View", "Product Sales", "View product sales", "See product sales / promotions and what counts in About statistics.", 59),
        P("ProductSale.Edit", "Product Sales", "Edit product sales", "Create, edit and delete product sales / promotions.", 59),

        P("About.View", "About Us", "View About Us", "See About Us sections, history, staff and partners.", 60),
        P("About.Edit", "About Us", "Edit About Us", "Create, edit and delete About Us content.", 61),

        P("Service.View", "Services", "View services", "See services and service pages.", 65),
        P("Service.Edit", "Services", "Edit services", "Create, edit and delete services and their sections.", 66),

        P("Activity.View", "Activities", "View activities", "See activities/news.", 70),
        P("Activity.Edit", "Activities", "Edit activities", "Create, edit and delete activities, tags and images.", 71),

        P("Quotation.View", "Sales", "View quotation requests", "See quotation requests.", 80),
        P("Quotation.Edit", "Sales", "Edit quotation requests", "Change status and remarks of quotation requests.", 81),
        P("ContactMessage.View", "Sales", "View contact messages", "Read contact messages.", 82),
        P("ContactMessage.Edit", "Sales", "Edit contact messages", "Update status and notes of contact messages.", 83),
        P("EmailLog.View", "Sales", "View e-mail log", "See outgoing notification e-mails.", 84),

        P("Media.View",   "Media Library", "View media",   "Browse uploaded files.", 90),
        P("Media.Upload", "Media Library", "Upload media", "Upload files.", 91),
        P("Media.Edit",   "Media Library", "Edit media",   "Edit file details.", 92),
        P("Media.Delete", "Media Library", "Delete media", "Delete files.", 93),

        P("Seo.View", "SEO", "View SEO settings", "See SEO settings and redirects.", 95),
        P("Seo.Edit", "SEO", "Edit SEO settings", "Change SEO settings and redirects.", 96),

        P("Manual.View", "Help", "View manuals", "Open the admin and user manuals.", 99),
    ];

    public static readonly IReadOnlyList<string> AllKeys = All.Select(p => p.Key).ToArray();

    public static bool Contains(string key) => AllKeys.Contains(key);

    /// <summary>Permissions that used to exist but are no longer offered (nothing enforced them).</summary>
    public static readonly IReadOnlyList<string> Retired = ["AdminUser.Delete"];

    /// <summary>
    /// Backward-compatibility mapping applied ONCE, when a new key is first created in a database:
    /// roles holding the source key receive the new key so nobody loses an ability they had.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> InheritedFrom = new Dictionary<string, string[]>
    {
        ["Role.Create"]            = ["Role.Edit"],
        ["Role.Delete"]            = ["Role.Edit"],
        ["Role.AssignPermissions"] = ["Role.Edit"],
        ["ProductSale.View"]       = ["Product.View"],
        ["ProductSale.Edit"]       = ["Product.Edit"],
        ["FooterContact.View"]     = ["SiteSetting.View"],
        ["FooterContact.Edit"]     = ["SiteSetting.Edit"],
    };

    /// <summary>Extra grants for built-in roles when a key is first created (Editor must manage footer contact).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> SystemRoleGrantsForNewKeys = new Dictionary<string, string[]>
    {
        ["FooterContact.View"] = ["SuperAdmin", "Admin", "Editor", "Viewer"],
        ["FooterContact.Edit"] = ["SuperAdmin", "Admin", "Editor"],
        ["Role.Create"]            = ["SuperAdmin"],
        ["Role.Delete"]            = ["SuperAdmin"],
        ["Role.AssignPermissions"] = ["SuperAdmin"],
    };
}
