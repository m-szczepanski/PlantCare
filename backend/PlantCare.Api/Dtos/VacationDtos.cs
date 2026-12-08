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

public class UpdateVacationDto
{
    public bool Enabled { get; set; }

    public DateTime? DepartureDate { get; set; }

    public DateTime? ReturnDate { get; set; }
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
    bool HasDevice);

public sealed record VacationResponseDto(
    bool Enabled,
    VacationPhase Phase,
    DateTime? DepartureDate,
    DateTime? ReturnDate,
    int? LengthDays,
    DateTime? PreWaterDay,
    int? DryingPercent,
    IReadOnlyList<VacationPlanItemDto> Plan);
