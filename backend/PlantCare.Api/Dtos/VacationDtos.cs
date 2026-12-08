using System.ComponentModel.DataAnnotations;
using PlantCare.Api.Models;

namespace PlantCare.Api.Dtos;

public enum VacationPhase
{
    Off,
    Planned,
    Active,
    Ended,
}

public enum VacationAction
{
    PreWater,
    PreWaterAtRisk,
    NoAction,
    NotScheduled,
}

/// <summary>A passive watering aid the user plans to leave for one plant during the trip.</summary>
public class PassiveWateringChoiceDto
{
    public int PlantId { get; set; }

    public PassiveWateringMethod Method { get; set; }

    /// <summary>Override of the method's typical reach; null = use the default.</summary>
    [Range(1, 365)]
    public int? Days { get; set; }
}

public sealed record PassiveWateringOptionDto(PassiveWateringMethod Method, int DefaultDays);

public class UpdateVacationDto
{
    public bool Enabled { get; set; }

    public DateTime? DepartureDate { get; set; }

    public DateTime? ReturnDate { get; set; }

    /// <summary>Full replacement list of watering aids for the trip; null = keep the stored ones.</summary>
    public List<PassiveWateringChoiceDto>? PassiveWatering { get; set; }
}

public sealed record VacationPlanItemDto(
    int PlantId,
    string NickName,
    string? RoomName,
    VacationAction Action,
    DateTime? WaterOn,
    int? AmountMilliliters,
    DateTime? CoveredUntil,
    int? ShortfallDays,
    DateTime? NextDueDate,
    string DueMessage,
    bool HasDevice,
    PassiveWateringMethod? PassiveWateringMethod,
    int? PassiveWateringDays,
    int? DryToleranceDays,
    bool ToleranceEstimated);

public sealed record VacationResponseDto(
    bool Enabled,
    VacationPhase Phase,
    DateTime? DepartureDate,
    DateTime? ReturnDate,
    int? LengthDays,
    DateTime? PreWaterDay,
    int? DryingPercent,
    IReadOnlyList<VacationPlanItemDto> Plan,
    IReadOnlyList<PassiveWateringOptionDto> PassiveOptions,
    IReadOnlyList<PassiveWateringChoiceDto> PassiveWatering);
