namespace AcCareerLauncher.Models;

/// <summary>
/// Metadata and dealership pricing for an installed Assetto Corsa car.
/// </summary>
public class CarInfo
{
    public required string CarId { get; init; }
    public required string DisplayName { get; init; }
    public string Brand { get; init; } = string.Empty;
    public string CarClass { get; init; } = "street";
    public string BhpText { get; init; } = "-";
    public string WeightText { get; init; } = "-";
    public int Price { get; init; }
    public IReadOnlyList<string> AvailableSkins { get; init; } = Array.Empty<string>();
}
