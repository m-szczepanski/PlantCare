namespace PlantCare.Api.Models;

/// <summary>
/// Gravity- or capillary-fed watering aid the user can leave for a plant while
/// away (vacation mode). Effective reach in days comes from
/// <see cref="Services.PassiveWaterings"/>; the choice is per trip, stored on
/// the vacation settings row.
/// </summary>
public enum PassiveWateringMethod
{
    /// <summary>Inverted bottle or water bag with a pinhole drip.</summary>
    DripBag,

    /// <summary>Wicking rope from a water reservoir.</summary>
    WickingRope,

    /// <summary>Terracotta spike pre-filled with water.</summary>
    TerracottaSpike,

    /// <summary>Capillary mat or damp towel (bathtub trick).</summary>
    CapillaryMat,
}
