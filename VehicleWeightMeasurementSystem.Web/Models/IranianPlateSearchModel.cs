namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// Rendering options for the shared Iranian plate search component. The
/// component renders four real, independently editable section inputs in the
/// order part1 -> letter -> part2 -> part3.
/// </summary>
public sealed class IranianPlateSearchModel
{
    public string Label { get; init; } = "جستجو بر اساس پلاک";

    public bool ShowLabel { get; init; }

    public string? Hint { get; init; }

    public string? HintId { get; init; }

    public string? AriaDescribedBy { get; init; }

    public bool ShowIcon { get; init; } = true;

    /// <summary>
    /// Renders the realistic Iranian plate skin (country column with flag and
    /// the region column) used by the Home dashboard search.
    /// </summary>
    public bool UseRealisticPlate { get; init; }

    public string? CssClass { get; init; }

    public string Part1Id { get; init; } = "part1";

    public string? Part1Name { get; init; } = "part1";

    public string LetterId { get; init; } = "letter";

    public string? LetterName { get; init; } = "letter";

    public string Part2Id { get; init; } = "part2";

    public string? Part2Name { get; init; } = "part2";

    public string Part3Id { get; init; } = "part3";

    public string? Part3Name { get; init; } = "part3";

    public string Part1Placeholder { get; init; } = "۶۸";

    public string LetterPlaceholder { get; init; } = "ع";

    public string Part2Placeholder { get; init; } = "۱۱۴";

    public string Part3Placeholder { get; init; } = "۹۸";
}
