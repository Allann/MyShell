using MyShell.PeopleDomain;

namespace MyShell.People;

// Transport documents are deliberately permissive; Input is the single conversion into domain values.
internal sealed record ContactInput(string? Name, string? Relationship, string? Phone, string? Email);
internal sealed record PersonInput(
    string? LegalGivenNames, string? FamilyName, string? PreferredName, string? WorkEmail, string? WorkPhone, string? PersonalEmail,
    string? PersonalPhone, string[]? HomeAddress, DateOnly? DateOfBirth, ContactInput[]? EmergencyContacts,
    string? EmploymentType, DateOnly? Start, string? Note, long? Revision);
internal sealed record PeriodInput(long? Revision, string? EmploymentType, DateOnly? Start, DateOnly? End);
internal sealed record NumberInput(long? Revision, string? EmployeeNumber);
internal sealed record LoginInput(long? Revision, string? LoginSubject);
internal sealed record RevisionInput(long? Revision);
internal sealed record DeclineInput(string? Reason);
internal sealed record ApproveInput(string? As, Guid? Person, long? Revision, PersonInput? Corrected);

/// <summary>Converts permissive transport documents into domain values; null means the input is invalid.</summary>
internal static class Input
{
    public static Revision? Revision(long? value) => value is { } v ? PeopleDomain.Revision.Parse(v) : null;

    /// <summary>Legal names are required; every other field is optional, but must be valid when given.</summary>
    public static PersonDetails? Person(PersonInput input)
    {
        if (Name.Parse(input.LegalGivenNames) is not { } given || Name.Parse(input.FamilyName) is not { } family) return null;
        if (!Optional(input.PreferredName, Name.Parse, out var preferred) || !Optional(input.WorkEmail, Email.Parse, out var workEmail)
            || !Optional(input.WorkPhone, Phone.Parse, out var workPhone) || !Optional(input.PersonalEmail, Email.Parse, out var personalEmail)
            || !Optional(input.PersonalPhone, Phone.Parse, out var personalPhone))
            return null;
        var address = (input.HomeAddress ?? []).Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim()).ToList();
        if (address.Count > 10 || address.Any(line => line.Length > 200)) return null;
        var contacts = new List<EmergencyContact>();
        foreach (var contact in input.EmergencyContacts ?? [])
        {
            if (Name.Parse(contact.Name) is not { } name || PeopleDomain.Phone.Parse(contact.Phone) is not { } phone
                || !Optional(contact.Relationship, Name.Parse, out var relationship) || !Optional(contact.Email, Email.Parse, out var email))
                return null;
            contacts.Add(new(name, relationship, phone, email));
        }
        return new(given, family, preferred, workEmail, workPhone, personalEmail, personalPhone, address, input.DateOfBirth, contacts);
    }

    /// <summary>A request, or a correction of one: the person's record plus employment type and start date.</summary>
    public static NewPerson? NewPerson(PersonInput input) =>
        Person(input) is { } details && Type(input.EmploymentType) is { } type && input.Start is { } start && (input.Note?.Length ?? 0) <= 2000
            ? new(details, type, start, string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim())
            : null;

    public static EmploymentType? Type(string? value) =>
        Enum.TryParse<EmploymentType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type) ? type : null;

    public static bool TryStatus(string? value, out Status? status)
    {
        status = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!Enum.TryParse<Status>(value, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed)) return false;
        status = parsed;
        return true;
    }

    /// <summary>Blank means absent; anything else must parse.</summary>
    private static bool Optional<T>(string? value, Func<string?, T?> parse, out T? result) where T : struct
    {
        result = string.IsNullOrWhiteSpace(value) ? null : parse(value);
        return string.IsNullOrWhiteSpace(value) || result is not null;
    }
}
