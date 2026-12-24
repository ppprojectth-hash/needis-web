# Admin Module Inventory (from source, baseline commit f7551ef)

Stack: ASP.NET Core MVC (net10.0), EF Core + Npgsql (PostgreSQL), cookie auth, permission policies (`Permission:<Key>`), Area `Admin`.
Baseline: `git status` clean at start; build OK. No Postgres / connection string available locally (see BLOCKED).

| Module | Controller(s) | Permission keys | Audit depth this round |
|---|---|---|---|
| Auth | Account | (anonymous login) | Static read |
| Dashboard | Dashboard | Dashboard.View | Attribute check only |
| Admin Users | AdminUser | AdminUser.* | Attribute check only |
| Roles & Permissions | AdminRole | Role.View/Edit | Attribute check only |
| Site Settings / Footer | SiteSetting, FooterContact | SiteSetting.* | Static (FooterContact read, fixed BUG-001) |
| Banner | Banner | Banner.* | Attribute check only |
| Home Popup | HomePopup | HomePopup.* | Attribute check only |
| Website Text | SiteText | SiteText.* | Attribute check (fixed BUG-001) |
| Category / Product | Category, Product, ProductSpecification | Category.*, Product.* | Attribute check only |
| Product Sale (marketing) | ProductSale | About.* (mapping odd, see NOD-001) | Attribute check (fixed) |
| About Us | AboutSection, AboutHistory, AboutStatCard, BrandPartner, StaffProfile | About.* | Attribute check (fixed BUG-001) |
| Services | Service, ServicePage, ServiceDetailSection, ServiceScopeItem, ServiceContactCard | Service.* | Attribute check (fixed BUG-001) |
| Activity / News | Activity, ActivityPage, ActivityTag, ActivityImage, ActivityDetailBlock, ActivityRelatedItem | Activity.* | Attribute check (fixed BUG-001) |
| Quotation | QuotationRequest | Quotation.* | Static read (fixed BUG-001) |
| Contact Messages | ContactMessage | ContactMessage.* | Attribute check only |
| Email Log | EmailLog | EmailLog.View | Attribute check only |
| Media Library | MediaLibrary | Media.* | Attribute check only |
| SEO | SeoSetting, SeoRedirect | Seo.* | Attribute check only |
| Usage Statistics | UsageStatistic | UsageStatistic.View | Attribute check only |
| Manuals | Manual | Manual.View | Attribute check only |

No separate "Audit Log" module exists in source (only Usage Statistics and Email Log). Recorded as gap, not a bug.
