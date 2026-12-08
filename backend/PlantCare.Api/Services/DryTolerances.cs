namespace PlantCare.Api.Services;

/// <summary>
/// How long a plant endures without water before showing harm. A species'
/// curated <c>DryToleranceDays</c> profile value wins; otherwise the
/// tolerance is estimated from the watering interval — a plant typically
/// survives its interval plus a species-agnostic dry buffer (thirsty tropicals
/// get a few extra days, slow-drying species scale proportionally).
/// </summary>
public static class DryTolerances
{
    /// <summary>Minimum dry buffer beyond the watering interval, in days.</summary>
    public const int MinBufferDays = 4;

    /// <summary>Portion of the interval added on top of the minimum buffer.</summary>
    public const double IntervalBufferRatio = 0.6;

    public static int EstimatedDays(int wateringIntervalDays)
    {
        var interval = Math.Max(1, wateringIntervalDays);
        var buffer = Math.Max(
            MinBufferDays,
            (int)Math.Round(interval * IntervalBufferRatio, MidpointRounding.AwayFromZero));
        return interval + buffer;
    }
}
