namespace AcCareerCore.Models;

/// <summary>
/// Metadata discovered from an installed Assetto Corsa track layout (ui_track.json and preview image).
/// </summary>
public class TrackInfo
{
    public required string TrackId { get; init; }
    public string ConfigId { get; init; } = string.Empty;
    public required string DisplayName { get; init; }
    public string Country { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string LengthText { get; init; } = "-";
    public int? PitBoxes { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string? PreviewImagePath { get; init; }
    public string? OutlineImagePath { get; init; }

    public string Key => string.IsNullOrEmpty(ConfigId) ? TrackId : $"{TrackId}/{ConfigId}";
}
