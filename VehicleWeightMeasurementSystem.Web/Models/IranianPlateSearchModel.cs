namespace VehicleWeightMeasurementSystem.Web.Models;

/// <summary>
/// Rendering options for the shared Iranian plate search component. The
/// component keeps a single real input so existing IDs, names, live search
/// handlers and report form submission continue to work unchanged.
/// </summary>
public sealed class IranianPlateSearchModel
{
    public string Id { get; init; } = "searchInput";

    public string? Name { get; init; }

    public string Label { get; init; } = "جستجو بر اساس پلاک";

    public bool ShowLabel { get; init; }

    public string Placeholder { get; init; } = "۶۸ ایران ۱۱۴ ع ۹۸";

    public string? Hint { get; init; }

    public string? HintId { get; init; }

    public string? AriaDescribedBy { get; init; }

    public string InputType { get; init; } = "search";

    public int MaxLength { get; init; } = 60;

    public bool ShowIcon { get; init; } = true;

    /// <summary>
    /// Renders the realistic Iranian plate skin (country column with flag,
    /// section order and region column) used by the Home dashboard search.
    /// </summary>
    public bool UseRealisticPlate { get; init; }

    public string? CssClass { get; init; }
}
