using System.ComponentModel.DataAnnotations;
using PlantCare.Api.Models;

namespace PlantCare.Api.Dtos;

public class PlantProfileRequestDto
{
    [Required]
    [StringLength(120, MinimumLength = 1)]
    public required string CommonName { get; set; }

    [StringLength(200)]
    public string? ScientificName { get; set; }

    [Range(1, 3650)]
    public int DefaultWateringIntervalDays { get; set; } = 7;

    /// <summary>Days this species tolerates without water before showing harm; null = estimated.</summary>
    [Range(1, 365)]
    public int? DryToleranceDays { get; set; }

    [Range(0, 3)]
    public LightRequirement LightRequirement { get; set; }

    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public required string HumidityNotes { get; set; }

    [Required]
    [StringLength(10000, MinimumLength = 1)]
    public required string CareTips { get; set; }

    public bool ToxicToPets { get; set; }

    public bool ToxicToChildren { get; set; }

    public string? DiagnosisChecklist { get; set; }
}
