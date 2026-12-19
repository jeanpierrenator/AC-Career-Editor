namespace AcCareerCore.Models;

/// <summary>
/// Full metadata discovered from an installed Assetto Corsa car folder (ui_car.json, skins, preview photo).
/// </summary>
public class CarInfo
{
    public required string CarId { get; init; }
    public required string DisplayName { get; init; }
    public string Brand { get; init; } = string.Empty;
    public string Country { get; init; } = string.Empty;
    public string CarClass { get; init; } = "street";
    public string Drivetrain { get; init; } = string.Empty;
    public string BhpText { get; init; } = "-";
    public int? Bhp { get; init; }
    public string WeightText { get; init; } = "-";
    public int? WeightKg { get; init; }
    public int? Year { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public int Price { get; init; }
    public IReadOnlyList<string> AvailableSkins { get; init; } = Array.Empty<string>();
    public string? PreviewImagePath { get; init; }
    public string? BadgeImagePath { get; init; }
}
