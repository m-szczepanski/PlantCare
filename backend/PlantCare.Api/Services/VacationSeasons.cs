namespace PlantCare.Api.Services;

/// <summary>
/// Sun-exposure seasonality for vacation planning: how long a watering keeps a
/// pot covered relative to the schedule (1.0 = the schedule's own pace) and the
/// resulting deep-watering volume. Summer light and heat dry pots faster;
/// winter light and cool air slower. Deliberate coarse monthly factors — the
/// plant's schedule (soil, health, winter rest) stays owned by
/// <see cref="WateringScheduleService"/>; this only models the stay window.
/// </summary>
public static class VacationSeasons
{
    /// <summary>Relative days the water lasts, indexed by month (1 = January).</summary>
    private static readonly double[] CoverageByMonth =
    [
        1.10, 1.05, 1.00, 0.98, 0.95, 0.90, 0.88, 0.88, 0.95, 1.00, 1.05, 1.10,
    ];

    /// <summary>Share of the pot volume a thorough pre-trip watering should deliver.</summary>
    private const double DeepWateringShare = 0.2;

    /// <summary>Cylinder approximation of a nursery pot: height ≈ 0.9 × diameter.</summary>
    private const double PotVolumeFactor = Math.PI / 4 * 0.9;

    public static double CoverageFor(DateOnly day) => CoverageByMonth[day.Month - 1];

    /// <summary>Mean coverage factor across the stay window (both ends inclusive).</summary>
    public static double AverageCoverage(DateOnly start, DateOnly end)
    {
        var last = end.DayNumber < start.DayNumber ? start.DayNumber : end.DayNumber;
        var days = 0;
        var sum = 0.0;
        for (var day = start.DayNumber; day <= last; day++)
        {
            sum += CoverageFor(DateOnly.FromDayNumber(day));
            days++;
        }

        return days == 0 ? 1.0 : sum / days;
    }

    /// <summary>How much faster (+) or slower (−) pots dry than the schedule assumes, in percent.</summary>
    public static int DryingPercent(double coverage)
        => (int)Math.Round((1 / coverage - 1) * 100, MidpointRounding.AwayFromZero);

    /// <summary>Faster drying earns a proportionally bigger drink, clamped to a sane band.</summary>
    public static double VolumeFactor(double coverage) => Math.Clamp(1 / coverage, 0.9, 1.2);

    /// <summary>
    /// Milliliters for one thorough pre-departure watering: a share of the pot
    /// volume scaled by the season. Null when the pot size is unknown — the UI
    /// then falls back to "water until it drains".
    /// </summary>
    public static int? WaterAmountMilliliters(int? potSizeCm, double coverage)
    {
        if (potSizeCm is not { } diameter || diameter <= 0)
        {
            return null;
        }

        var potVolumeMl = PotVolumeFactor * diameter * diameter * diameter;
        var milliliters = potVolumeMl * DeepWateringShare * VolumeFactor(coverage);
        return Math.Max(50, (int)(Math.Round(milliliters / 25, MidpointRounding.AwayFromZero) * 25));
    }
}
