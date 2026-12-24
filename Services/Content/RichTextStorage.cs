using System.Text.RegularExpressions;
using Ganss.Xss;
using Needis.Web.Models;

namespace Needis.Web.Services.Content;

/// <summary>
/// Save-time sanitisation for every admin rich-text field (defence in depth: public views sanitise again on render).
/// Plain text / legacy Markdown is stored unchanged; only values that contain a tag-like construct are cleaned.
/// Applied centrally from <see cref="Data.AppDbContext"/> so no controller can forget it.
/// </summary>
public static class RichTextStorage
{
    private static readonly Regex TagLike = new(@"<[/!?]?[a-zA-Z]", RegexOptions.Compiled);
    private static readonly HtmlSanitizer Sanitizer = RichContentService.BuildSanitizer();

    /// <summary>Entity → rich-text properties (the ones edited through the WYSIWYG partial).</summary>
    public static readonly IReadOnlyDictionary<Type, string[]> Fields = new Dictionary<Type, string[]>
    {
        [typeof(AboutSection)]         = [nameof(AboutSection.DescriptionTH), nameof(AboutSection.DescriptionEN)],
        [typeof(Activity)]             = [nameof(Activity.ShortDescriptionTH), nameof(Activity.ShortDescriptionEN), nameof(Activity.SummaryTH), nameof(Activity.SummaryEN)],
        [typeof(ActivityDetailBlock)]  = [nameof(ActivityDetailBlock.BlockContentTH), nameof(ActivityDetailBlock.BlockContentEN)],
        [typeof(Product)]              = [nameof(Product.ShortDescriptionTH), nameof(Product.ShortDescriptionEN), nameof(Product.FullDescriptionTH), nameof(Product.FullDescriptionEN), nameof(Product.SpecificationTH), nameof(Product.SpecificationEN)],
        [typeof(ProductCategory)]      = [nameof(ProductCategory.ShortDescriptionTH), nameof(ProductCategory.ShortDescriptionEN)],
        [typeof(Service)]              = [nameof(Service.ShortDescriptionTH), nameof(Service.ShortDescriptionEN), nameof(Service.FullDescriptionTH), nameof(Service.FullDescriptionEN)],
        [typeof(SiteText)]             = [nameof(SiteText.TextTH), nameof(SiteText.TextEN)],
        [typeof(StaffProfile)]         = [nameof(StaffProfile.BiographyTH), nameof(StaffProfile.BiographyEN), nameof(StaffProfile.AchievementTH), nameof(StaffProfile.AchievementEN)],
    };

    public static string? Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value) || !TagLike.IsMatch(value)) return value;
        return Sanitizer.Sanitize(value).Trim();
    }
}
