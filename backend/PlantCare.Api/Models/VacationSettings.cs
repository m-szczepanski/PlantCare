namespace PlantCare.Api.Models;

/// <summary>
/// Single-row vacation settings (Id is always <see cref="SingletonId"/>).
/// The user flips it on when leaving for a longer time; the app then plans a
/// pre-departure watering round and pauses the watering reminders while away.
/// </summary>
public class VacationSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; }

    public bool Enabled { get; set; }

    /// <summary>Day the user leaves (midnight UTC, date-only contract).</summary>
    public DateTime? DepartureDate { get; set; }

    /// <summary>Day the user is back (midnight UTC, date-only contract).</summary>
    public DateTime? ReturnDate { get; set; }

    /// <summary>When the pre-departure watering reminder was sent (dedup per trip).</summary>
    public DateTime? PreWaterReminderSentAt { get; set; }

    /// <summary>
    /// JSON array of per-plant watering aids left for this trip
    /// (<c>[{plantId, method, days}]</c>, <see cref="PassiveWateringMethod"/> stored
    /// as text); null or blank means no aids.
    /// </summary>
    public string? PassiveWateringJson { get; set; }
}
