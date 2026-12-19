using AcCareerCore.Models;

namespace AcCareerCore.Services;

/// <summary>
/// Evaluates whether a car satisfies championship or race entry conditions.
/// Uses CareerCarEntry overrides when available and falls back to installed AC CarInfo metadata.
/// </summary>
public class RaceEligibilityService
{
    public EligibilityResult Check(
        string carId,
        RaceEntryConditions conditions,
        CareerCarEntry? careerEntry,
        CarInfo? installedInfo)
    {
        var reasons = new List<string>();

        if (!conditions.HasAnyRestriction)
        {
            return new EligibilityResult(true, reasons);
        }

        var brand = FirstNonEmpty(careerEntry?.Brand, installedInfo?.Brand);
        var country = FirstNonEmpty(careerEntry?.Country, installedInfo?.Country);
        var carClass = FirstNonEmpty(careerEntry?.CarClass, installedInfo?.CarClass);
        var drivetrain = FirstNonEmpty(careerEntry?.Drivetrain, installedInfo?.Drivetrain);
        var bhp = careerEntry?.Bhp ?? installedInfo?.Bhp;
        var weightKg = careerEntry?.WeightKg ?? installedInfo?.WeightKg;
        var year = careerEntry?.Year ?? installedInfo?.Year;
        var tags = new HashSet<string>(
            (careerEntry?.Tags ?? Enumerable.Empty<string>())
            .Concat(installedInfo?.Tags ?? Enumerable.Empty<string>()),
            StringComparer.OrdinalIgnoreCase);

        if (conditions.AllowedCarIds.Count > 0 &&
            !conditions.AllowedCarIds.Any(id => string.Equals(id, carId, StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add("Car is not on the allowed models list.");
        }

        if (conditions.ExcludedCarIds.Any(id => string.Equals(id, carId, StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add("Car is explicitly excluded.");
        }

        if (conditions.AllowedCountries.Count > 0 &&
            !conditions.AllowedCountries.Any(c => CountriesMatch(c, country)))
        {
            reasons.Add($"Country must be {string.Join(" / ", conditions.AllowedCountries)} (car: {OrUnknown(country)}).");
        }

        if (conditions.AllowedBrands.Count > 0 &&
            !conditions.AllowedBrands.Any(b => string.Equals(b.Trim(), brand.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add($"Brand must be {string.Join(" / ", conditions.AllowedBrands)} (car: {OrUnknown(brand)}).");
        }

        if (conditions.AllowedClasses.Count > 0 &&
            !conditions.AllowedClasses.Any(cl => string.Equals(cl.Trim(), carClass.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add($"Class must be {string.Join(" / ", conditions.AllowedClasses)} (car: {OrUnknown(carClass)}).");
        }

        if (conditions.AllowedDrivetrains.Count > 0 &&
            !conditions.AllowedDrivetrains.Any(d => string.Equals(d.Trim(), drivetrain.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add($"Drivetrain must be {string.Join(" / ", conditions.AllowedDrivetrains)} (car: {OrUnknown(drivetrain)}).");
        }

        if (conditions.RequiredTags.Count > 0 &&
            !conditions.RequiredTags.Any(t => tags.Contains(t.Trim())))
        {
            reasons.Add($"Requires tag: {string.Join(" / ", conditions.RequiredTags)}.");
        }

        if (conditions.MinBhp.HasValue && (!bhp.HasValue || bhp.Value < conditions.MinBhp.Value))
        {
            reasons.Add($"Power must be ≥ {conditions.MinBhp.Value} bhp (car: {bhp?.ToString() ?? "?"}).");
        }

        if (conditions.MaxBhp.HasValue && (!bhp.HasValue || bhp.Value > conditions.MaxBhp.Value))
        {
            reasons.Add($"Power must be ≤ {conditions.MaxBhp.Value} bhp (car: {bhp?.ToString() ?? "?"}).");
        }

        if (conditions.MinWeightKg.HasValue && (!weightKg.HasValue || weightKg.Value < conditions.MinWeightKg.Value))
        {
            reasons.Add($"Weight must be ≥ {conditions.MinWeightKg.Value} kg (car: {weightKg?.ToString() ?? "?"}).");
        }

        if (conditions.MaxWeightKg.HasValue && (!weightKg.HasValue || weightKg.Value > conditions.MaxWeightKg.Value))
        {
            reasons.Add($"Weight must be ≤ {conditions.MaxWeightKg.Value} kg (car: {weightKg?.ToString() ?? "?"}).");
        }

        if (conditions.MinYear.HasValue && (!year.HasValue || year.Value < conditions.MinYear.Value))
        {
            reasons.Add($"Year must be ≥ {conditions.MinYear.Value} (car: {year?.ToString() ?? "?"}).");
        }

        if (conditions.MaxYear.HasValue && (!year.HasValue || year.Value > conditions.MaxYear.Value))
        {
            reasons.Add($"Year must be ≤ {conditions.MaxYear.Value} (car: {year?.ToString() ?? "?"}).");
        }

        return new EligibilityResult(reasons.Count == 0, reasons);
    }

    private static bool CountriesMatch(string required, string actual)
    {
        var r = NormalizeCountry(required);
        var a = NormalizeCountry(actual);
        return !string.IsNullOrEmpty(a) && string.Equals(r, a, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeCountry(string country)
    {
        var trimmed = country.Trim().ToLowerInvariant();
        return trimmed switch
        {
            "uk" or "u.k." or "great britain" or "united kingdom" or "england" or "britain" or "gbr" => "gbr",
            "us" or "u.s." or "usa" or "u.s.a." or "united states" or "america" => "usa",
            "jp" or "jpn" or "japan" => "jpn",
            "de" or "ger" or "germany" => "ger",
            "it" or "ita" or "italy" => "ita",
            "fr" or "fra" or "france" => "fra",
            "es" or "esp" or "spain" => "esp",
            _ => trimmed
        };
    }

    private static string FirstNonEmpty(string? a, string? b)
    {
        return !string.IsNullOrWhiteSpace(a) ? a : (b ?? string.Empty);
    }

    private static string OrUnknown(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "unknown" : value;
    }
}

public record EligibilityResult(bool IsEligible, IReadOnlyList<string> Reasons)
{
    public string Summary => IsEligible ? "Eligible" : string.Join(" ", Reasons);
}
