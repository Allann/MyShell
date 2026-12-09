using MyShell.OrganisationDomain;

namespace MyShell.Organisation;

// Transport documents are deliberately permissive; Input is the single conversion into domain values.
internal sealed record UnitInput(string? Code, string? Name, string? Type, Guid? Parent, string? Designation, long? Revision, DateOnly? EffectiveFrom);
internal sealed record PositionInput(string? Code, string? Title, decimal? Fte, Guid? Unit, bool IsHead, Guid? ReportsTo, long? Revision, DateOnly? EffectiveFrom);
internal sealed record LocationInput(string? Code, string? Name, string? Type, Guid? Parent, string? Address, string? TimeZone, Guid? Calendar, long? Revision, DateOnly? EffectiveFrom);
internal sealed record PlacementInput(Guid? Person, Guid? Position, Guid? Location, decimal? Fte, string? Type, Guid? Covers, bool IsPrimary, long? Revision, DateOnly? Start, DateOnly? End, DateOnly? EffectiveFrom);
internal sealed record CloseInput(long? Revision, DateOnly? LastDay);
internal sealed record LinkInput(Guid? Unit, Guid? Location, DateOnly? From, DateOnly? LastDay);

/// <summary>Converts permissive transport documents into domain values; null means the input is invalid.</summary>
internal static class Input
{
    public static Revision? Revision(long? value) => value is { } v ? OrganisationDomain.Revision.Parse(v) : null;

    public static UnitDetails? Unit(UnitInput input)
    {
        if (Code.Parse(input.Code) is not { } code || Name.Parse(input.Name) is not { } name || !TryEnum<UnitType>(input.Type, out var type)) return null;
        Designation? designation = null;
        if (!string.IsNullOrWhiteSpace(input.Designation) && (designation = OrganisationDomain.Designation.Parse(input.Designation)) is null) return null;
        return new(code, name, type, input.Parent is { } parent ? new UnitId(parent) : null, designation);
    }

    public static PositionDetails? Position(PositionInput input) =>
        Code.Parse(input.Code) is { } code && Name.Parse(input.Title) is { } title && input.Fte is { } value && Fte.Parse(value) is { } fte && input.Unit is { } unit
            ? new(code, title, fte, new UnitId(unit), input.IsHead, input.ReportsTo is { } reportsTo ? new PositionId(reportsTo) : null)
            : null;

    public static LocationDetails? Location(LocationInput input)
    {
        if (Code.Parse(input.Code) is not { } code || Name.Parse(input.Name) is not { } name || !TryEnum<LocationType>(input.Type, out var type)) return null;
        Zone? zone = null;
        if (!string.IsNullOrWhiteSpace(input.TimeZone) && (zone = Zone.Parse(input.TimeZone)) is null) return null;
        var address = string.IsNullOrWhiteSpace(input.Address) ? null : input.Address.Trim();
        if (address is { Length: > 500 }) return null;
        return new(code, name, type, input.Parent is { } parent ? new LocationId(parent) : null, address, zone, input.Calendar is { } calendar ? new CalendarId(calendar) : null);
    }

    public static PlacementDetails? Placement(PlacementInput input) =>
        input is { Person: { } person, Position: { } position, Location: { } location, Fte: { } value } && Fte.Parse(value) is { } fte && TryEnum<PlacementType>(input.Type, out var type)
            ? new(new PersonId(person), new PositionId(position), new LocationId(location), fte, type, input.Covers is { } covers ? new PlacementId(covers) : null, input.IsPrimary)
            : null;

    private static bool TryEnum<T>(string? value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result);
}
