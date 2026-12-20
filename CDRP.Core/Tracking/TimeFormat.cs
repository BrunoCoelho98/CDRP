namespace CDRP.Core.Tracking;

public static class TimeFormat
{
    /// <summary>"2h 05m", "12m", "45s"</summary>
    public static string Short(TimeSpan t)
    {
        if (t < TimeSpan.Zero)
            t = TimeSpan.Zero;
        var hours = (int)t.TotalHours;
        if (hours > 0)
            return $"{hours}h {t.Minutes:00}m";
        if (t.Minutes > 0)
            return $"{t.Minutes}m";
        return $"{t.Seconds}s";
    }
}
