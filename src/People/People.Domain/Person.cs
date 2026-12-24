using System.Collections.Immutable;

namespace MyShell.PeopleDomain;

/// <summary>Someone to contact in an emergency. Visible to the person, their managers and HR.</summary>
public sealed record EmergencyContact(Name Name, Name? Relationship, Phone Phone, Email? Email = null);

/// <summary>
/// What People records about a person. Personal email and phone, home address and date of birth are protected:
/// only the person and HR see them, and they are never published.
/// </summary>
public sealed record PersonDetails(
    Name LegalGivenNames,
    Name FamilyName,
    Name? PreferredName = null,
    Email? WorkEmail = null,
    Phone? WorkPhone = null,
    Email? PersonalEmail = null,
    Phone? PersonalPhone = null,
    IReadOnlyList<string>? HomeAddress = null,
    DateOnly? DateOfBirth = null,
    IReadOnlyList<EmergencyContact>? EmergencyContacts = null)
{
    public IReadOnlyList<string> HomeAddress { get; init; } = HomeAddress ?? [];
    public IReadOnlyList<EmergencyContact> EmergencyContacts { get; init; } = EmergencyContacts ?? [];

    /// <summary>The preferred name, or else the first legal given name, followed by the family name.</summary>
    public string DisplayName => $"{PreferredName?.Value ?? LegalGivenNames.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]} {FamilyName.Value}";

    public bool Equals(PersonDetails? other) =>
        other is not null && LegalGivenNames == other.LegalGivenNames && FamilyName == other.FamilyName && PreferredName == other.PreferredName
        && WorkEmail == other.WorkEmail && WorkPhone == other.WorkPhone && PersonalEmail == other.PersonalEmail && PersonalPhone == other.PersonalPhone
        && HomeAddress.SequenceEqual(other.HomeAddress) && DateOfBirth == other.DateOfBirth && EmergencyContacts.SequenceEqual(other.EmergencyContacts);

    public override int GetHashCode() => HashCode.Combine(LegalGivenNames, FamilyName, DateOfBirth);
}

/// <summary>One period of employment. <see cref="End"/> is the last day worked; none means open-ended.</summary>
public sealed record EmploymentPeriod(EmploymentType Type, DateOnly Start, DateOnly? End = null)
{
    public bool Overlaps(EmploymentPeriod other) =>
        Start <= (other.End ?? DateOnly.MaxValue) && other.Start <= (End ?? DateOnly.MaxValue);
}

/// <summary>A person as People holds them.</summary>
internal sealed record Person(
    PersonId Id,
    Revision Revision,
    EmployeeNumber EmployeeNumber,
    PersonDetails Details,
    ImmutableList<EmploymentPeriod> Periods,
    LoginSubject? Login,
    bool Deleted)
{
    /// <summary>The login that acts as this person: none once they are deleted.</summary>
    public LoginSubject? ActiveLogin => Deleted ? null : Login;

    /// <summary>The latest period, by start date.</summary>
    public EmploymentPeriod Current => Periods.MaxBy(p => p.Start)!;

    /// <summary>Pending before the current period starts, active through its end date, departed afterwards.</summary>
    public Status StatusOn(DateOnly date) =>
        date < Current.Start ? Status.Pending
        : Current.End is { } end && date > end ? Status.Departed
        : Status.Active;
}
