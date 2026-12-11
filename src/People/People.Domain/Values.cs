namespace MyShell.PeopleDomain;

/// <summary>Entity id of a person: a UUIDv7, never shown on screen, kept for life including re-hires (see the vault's Identifiers note).</summary>
public readonly record struct PersonId(Guid Value)
{
    public static PersonId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Entity id of a new-person request. A request is not a person until it is approved.</summary>
public readonly record struct RequestId(Guid Value)
{
    public static RequestId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Optimistic-concurrency revision of a person, also published as its entity version; every accepted change increments it.</summary>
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
    public bool Matches(Name other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    public override string ToString() => Value;
}

/// <summary>An email address: one @ with text either side and no spaces. Compared without regard to case.</summary>
public readonly record struct Email
{
    public string Value { get; }
    private Email(string value) => Value = value;
    public static Email? Parse(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 254 || text.Any(char.IsWhiteSpace)) return null;
        var at = text.IndexOf('@');
        return at > 0 && at == text.LastIndexOf('@') && at < text.Length - 1 ? new(text) : null;
    }
    public bool Matches(Email other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    public override string ToString() => Value;
}

/// <summary>A phone number as entered: trimmed, not empty, at most 50 characters.</summary>
public readonly record struct Phone
{
    public string Value { get; }
    private Phone(string value) => Value = value;
    public static Phone? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 50 ? null : new(value.Trim());
    public override string ToString() => Value;
}

/// <summary>The person's business key: changeable, unique and never reused. Compared without regard to case.</summary>
public readonly record struct EmployeeNumber
{
    public string Value { get; }
    private EmployeeNumber(string value) => Value = value;
    public static EmployeeNumber? Parse(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > 20 || value.Trim().Any(char.IsWhiteSpace) ? null : new(value.Trim());
    public bool Matches(EmployeeNumber other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    internal string Key => Value.ToUpperInvariant();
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

/// <summary>How People formats the employee numbers it assigns: a prefix and a zero-padded sequence, such as E000123.</summary>
public sealed record EmployeeNumbering(string Prefix, int Digits)
{
    public static EmployeeNumbering Default { get; } = new("E", 6);
    public EmployeeNumber Format(long sequence) =>
        EmployeeNumber.Parse(Prefix + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(Digits, '0'))
        ?? throw new InvalidOperationException("The employee number format produces invalid numbers.");
}

public enum EmploymentType { Employee, Contractor }

public enum Status { Pending, Active, Departed }

/// <summary>Why a change was refused. Expected failures are values, not exceptions.</summary>
public enum Rejection
{
    Forbidden,
    UnknownPerson,
    StaleRevision,
    DuplicateWorkEmail,
    DuplicateEmployeeNumber,
    DuplicateLoginSubject,
    FutureDateOfBirth,
    InvalidPeriod,
    OverlappingPeriods,
    UnknownPeriod,
    NotEnded,
    Deleted,
    UnknownRequest,
    RequestNotPending,
}

public abstract record Result<T>
{
    private Result() { }
    public sealed record Accepted(T Value) : Result<T>;
    public sealed record Rejected(Rejection Reason) : Result<T>;
}
