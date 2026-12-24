namespace Needis.Web.Helpers;

public static class BangkokTimeHelper
{
    public static readonly TimeZoneInfo BangkokTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Bangkok");

    public static DateTime NowBangkok() =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BangkokTimeZone);

    /// <summary>Converts a UTC timestamp (as stored) to Bangkok local time for display and day-bucketing.</summary>
    public static DateTime ToBangkok(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), BangkokTimeZone);

    public static DateTime ConvertBangkokDateStartToUtc(DateTime date)
    {
        var localDate = DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localDate, BangkokTimeZone);
    }

    public static DateTime ConvertBangkokDateEndExclusiveToUtc(DateTime date)
    {
        var localDateEndExclusive = DateTime.SpecifyKind(date.Date.AddDays(1), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localDateEndExclusive, BangkokTimeZone);
    }
}
