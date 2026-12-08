using PlantCare.Api.Models;

namespace PlantCare.Api.Services;

/// <summary>
/// Passive watering aids for vacation mode — the single source of truth for
/// how long each method typically carries a plant (days of slow supply),
/// assuming the aid is set up together with the pre-departure deep watering.
/// The user can override the reach per choice (reservoir size varies);
/// <see cref="All"/> feeds the picker on the vacation page.
/// </summary>
public static class PassiveWaterings
{
    private static readonly Dictionary<PassiveWateringMethod, int> ReachDays = new()
    {
        [PassiveWateringMethod.DripBag] = 10,
        [PassiveWateringMethod.WickingRope] = 14,
        [PassiveWateringMethod.TerracottaSpike] = 12,
        [PassiveWateringMethod.CapillaryMat] = 7,
    };

    public const int MaxDays = 365;

    public static IReadOnlyList<(PassiveWateringMethod Method, int DefaultDays)> All { get; } =
        [.. ReachDays.Select(kv => (kv.Key, kv.Value)).OrderBy(e => e.Key)];

    /// <summary>Effective reach: the user's override clamped, else the method default.</summary>
    public static int Reach(PassiveWateringMethod method, int? overrideDays)
        => overrideDays is { } days
            ? Math.Clamp(days, 1, MaxDays)
            : ReachDays[method];
}
