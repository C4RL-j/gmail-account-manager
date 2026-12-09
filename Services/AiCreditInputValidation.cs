using System.Globalization;

namespace GoogleAccountManager.Services;

public static class AiCreditInputValidation
{
    public static IReadOnlyList<string> Units { get; } = Array.AsReadOnly(new[] { "Credits", "Generations" });

    public static string? NormalizeUnit(string? unit) => Units.FirstOrDefault(candidate =>
        string.Equals(candidate, unit?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string? ValidateAmount(decimal? value, string? unit, string fieldName = "Amount")
    {
        var canonicalUnit = NormalizeUnit(unit);
        if (canonicalUnit is null) return "Choose Credits or Generations as the balance unit.";
        if (value is null) return null;
        if (value < 0) return $"{fieldName} cannot be negative.";
        if (canonicalUnit == "Generations" && decimal.Truncate(value.Value) != value.Value)
            return $"{fieldName} must be a whole number when the unit is Generations.";
        if (canonicalUnit == "Credits" && decimal.Round(value.Value, 2) != value.Value)
            return $"{fieldName} can have at most two decimal places.";
        return null;
    }

    public static bool TryParseAmount(string? text, string? unit, out decimal? value, out string? error)
    {
        value = null;
        error = ValidateAmount(null, unit);
        if (error is not null) return false;
        var input = text?.Trim();
        if (string.IsNullOrEmpty(input)) return true;
        if (!decimal.TryParse(input, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var parsed))
        {
            error = "Enter a valid number using a decimal point, such as 12 or 12.5.";
            return false;
        }

        error = ValidateAmount(parsed, unit);
        if (error is not null) return false;

        // Decimal.TryParse may round unusually long input; reject any loss of the entered value.
        var magnitude = input.TrimStart('+', '-');
        var parts = magnitude.Split('.');
        var whole = parts[0].TrimStart('0');
        if (whole.Length == 0) whole = "0";
        var fraction = parts.Length > 1 ? parts[1].TrimEnd('0') : string.Empty;
        var normalized = fraction.Length == 0 ? whole : $"{whole}.{fraction}";
        if (normalized != FormatAmount(parsed))
        {
            error = "This number cannot be stored exactly. Enter a smaller value with the supported precision.";
            return false;
        }

        value = parsed;
        return true;
    }

    internal static string FormatAmount(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
