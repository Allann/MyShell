namespace MyShell.LeaveDomain;

/// <summary>Entity id of a calendar, owned by Calendar. Leave refers to calendars only by this id.</summary>
public readonly record struct CalendarId(Guid Value)
{
    public static CalendarId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Why a change or calculation was refused. Expected failures are values, not exceptions.</summary>
public enum Rejection
{
    InvalidRange,
    CalendarYearUnknown,
    CalendarRetired,
    Forbidden,
    StaleRevision,
    UnknownLeaveType,
    InvalidLeaveType,
    OpeningBalanceExists,
    ReasonRequired,
    UnknownPerson,
    InvalidHours,
    NotLinked,
    LeaveTypeInactive,
    NotEligible,
    NoWorkCalendar,
    NotWorkingDay,
    NoWorkingDays,
    InvalidPartDay,
    Overlap,
    ExceedsLimit,
    UnknownRequest,
    RequestNotOpen,
}

public abstract record Result<T>
{
    private Result() { }
    public sealed record Accepted(T Value) : Result<T>;
    public sealed record Rejected(Rejection Reason) : Result<T>;
}

/// <summary>Entity id of a person, owned by People. Leave refers to people only by this id.</summary>
public readonly record struct PersonId(Guid Value)
{
    public static PersonId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Entity id of a placement, owned by Organisation.</summary>
public readonly record struct PlacementId(Guid Value)
{
    public static PlacementId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>An amount of leave in hours, stored to 4 decimal places and shown to 2 (decided 2026-12-19).</summary>
public readonly record struct Hours
{
    public decimal Value { get; }
    private Hours(decimal value) => Value = value;
    public static Hours Zero { get; } = new(0m);
    public static Hours Of(decimal value) => new(Math.Round(value, 4, MidpointRounding.AwayFromZero));
    public static Hours operator +(Hours a, Hours b) => new(a.Value + b.Value);
    public static Hours operator -(Hours a, Hours b) => new(a.Value - b.Value);
    public override string ToString() => Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

public enum EmploymentType { Employee, Contractor }

/// <summary>Optimistic-concurrency revision of a record; every accepted change increments it.</summary>
public readonly record struct Revision
{
    public long Value { get; }
    private Revision(long value) => Value = value;
    public static Revision Initial => new(1);
    public Revision Next() => new(checked(Value + 1));
    public static Revision? Parse(long value) => value < 1 ? null : new(value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A name or other short free text: trimmed, not empty, at most 200 characters.</summary>
public readonly record struct Name
{
    public string Value { get; }
    private Name(string value) => Value = value;
    public static Name? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200 ? null : new(value.Trim());
    public override string ToString() => Value;
}

/// <summary>The login identity the ingress forwards. Compared exactly.</summary>
public readonly record struct LoginSubject
{
    public string Value { get; }
    private LoginSubject(string value) => Value = value;
    public static LoginSubject? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 200 ? null : new(value.Trim());
    public override string ToString() => Value;
}

/// <summary>A named role Organisation publishes for the people filling positions in a unit, such as HR. Stored upper case.</summary>
public readonly record struct Designation
{
    public string Value { get; }
    private Designation(string value) => Value = value;
    public static Designation? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 50 ? null : new(value.Trim().ToUpperInvariant());
    public static Designation Hr { get; } = new("HR");
    public override string ToString() => Value;
}

/// <summary>A leave type's business key, such as ANNUAL. Stored upper case.</summary>
public readonly record struct LeaveTypeCode
{
    public string Value { get; }
    private LeaveTypeCode(string value) => Value = value;
    public static LeaveTypeCode? Parse(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > 20 || value.Trim().Any(char.IsWhiteSpace) ? null : new(value.Trim().ToUpperInvariant());
    public static LeaveTypeCode Annual { get; } = new("ANNUAL");
    public static LeaveTypeCode Personal { get; } = new("PERSONAL");
    public override string ToString() => Value;
}

/// <summary>Entity id of a leave request: a UUIDv7, never shown on screen. Its business key is the request number.</summary>
public readonly record struct RequestId(Guid Value)
{
    public static RequestId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Entity id of a position, owned by Organisation.</summary>
public readonly record struct PositionId(Guid Value)
{
    public static PositionId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Entity id of an organisation unit, owned by Organisation.</summary>
public readonly record struct UnitId(Guid Value)
{
    public static UnitId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}
