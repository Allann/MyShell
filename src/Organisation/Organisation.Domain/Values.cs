namespace MyShell.OrganisationDomain;

/// <summary>Entity id of an organisation unit: a UUIDv7, never shown on screen (see the vault's Identifiers note).</summary>
public readonly record struct UnitId(Guid Value)
{
    public static UnitId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Optimistic-concurrency revision of one entity; every accepted change increments it.</summary>
public readonly record struct Revision
{
    public long Value { get; }
    private Revision(long value) => Value = value;
    public static Revision Initial => new(1);
    public Revision Next() => new(checked(Value + 1));
    public static Revision? Parse(long value) => value < 1 ? null : new(value);
}

/// <summary>A changeable business key. Compared without regard to case.</summary>
public readonly record struct Code
{
    public string Value { get; }
    private Code(string value) => Value = value;
    public static Code? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 50 ? null : new(value.Trim());
    public bool Matches(Code other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    public override string ToString() => Value;
}

public readonly record struct Name
{
    public string Value { get; }
    private Name(string value) => Value = value;
    public static Name? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200 ? null : new(value.Trim());
    public override string ToString() => Value;
}

public enum UnitType { Company, Division, Department, Team }

/// <summary>Why a change was refused. Expected failures are values, not exceptions.</summary>
public enum Rejection
{
    DuplicateCode,
    UnknownUnit,
    UnknownParent,
    Cycle,
    StaleRevision,
    NotOpen,
    OpenChildUnits,
    NoVersionFrom,
    SecondHead,
    OpenPositions,
    UnknownPosition,
    UnknownReportsTo,
    ReportedTo,
    UnknownLocation,
    OpenChildLocations,
    UnknownCalendar,
    RetiredCalendar,
    AlreadyLinked,
    NotLinked,
    OpenUnitLinks,
    UnknownPerson,
    PersonNotActive,
    UnknownPlacement,
    LocationNotLinked,
    SecondPrimary,
    FteExceeded,
    InvalidCover,
    AlreadyCovered,
    OpenPlacements,
    LinkInUse,
    DuplicateDesignation,
}

public abstract record Result<T>
{
    private Result() { }
    public sealed record Accepted(T Value) : Result<T>;
    public sealed record Rejected(Rejection Reason) : Result<T>;
}

/// <summary>Entity id of a position: a UUIDv7, never shown on screen.</summary>
public readonly record struct PositionId(Guid Value)
{
    public static PositionId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Full-time equivalent of a position or a placement's share of it.</summary>
public readonly record struct Fte
{
    public decimal Value { get; }
    private Fte(decimal value) => Value = value;
    /// <summary>Positive, with at most two decimal places (for example 0.5 or 0.25).</summary>
    public static Fte? Parse(decimal value) => value <= 0 || decimal.Round(value, 2) != value ? null : new(value);
}

/// <summary>Entity id of a location: a UUIDv7, never shown on screen.</summary>
public readonly record struct LocationId(Guid Value)
{
    public static LocationId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Calendar's entity id, as published by the Calendar widget.</summary>
public readonly record struct CalendarId(Guid Value)
{
    public static CalendarId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public enum LocationType { Site, Building, Floor }

/// <summary>A known time-zone id, such as Australia/Brisbane.</summary>
public readonly record struct Zone
{
    public string Value { get; }
    private Zone(string value) => Value = value;
    public static Zone? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return new(TimeZoneInfo.FindSystemTimeZoneById(value.Trim()).Id); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
    }
}

/// <summary>People's entity id for a person, as published by the People widget.</summary>
public readonly record struct PersonId(Guid Value)
{
    public static PersonId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Entity id of a placement: a UUIDv7, never shown on screen.</summary>
public readonly record struct PlacementId(Guid Value)
{
    public static PlacementId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public enum PlacementType { Substantive, Acting }

/// <summary>A named role a unit carries, such as HR, that other widgets use. Stored upper case.</summary>
public readonly record struct Designation
{
    public string Value { get; }
    private Designation(string value) => Value = value;
    public static Designation? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 50 ? null : new(value.Trim().ToUpperInvariant());
    public override string ToString() => Value;

    /// <summary>Human resources: whoever holds it may change Organisation.</summary>
    public static Designation Hr { get; } = new("HR");
}

/// <summary>The login identity the ingress forwards. Compared exactly.</summary>
public readonly record struct LoginSubject
{
    public string Value { get; }
    private LoginSubject(string value) => Value = value;
    public static LoginSubject? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200 ? null : new(value.Trim());
    public override string ToString() => Value;
}
