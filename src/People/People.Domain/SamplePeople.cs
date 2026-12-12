using System.Security.Cryptography;
using System.Text;

namespace MyShell.PeopleDomain;

/// <summary>
/// AC-10: labelled sample people for developers, loaded without manual entry. It holds Organisation's 25 sample people under the
/// same ids, so the two widgets describe one company, plus a departed person, a re-hire after a gap, a contractor who became an
/// employee, a future starter, a person deleted in error and pending requests, one of which matches the departed person.
/// Until Organisation feeds the replica (slice 2), the sample also seeds the Organisation replica to match Organisation's
/// sample: reporting lines and the People &amp; Culture unit's HR designation. Running it again adds and changes nothing.
/// </summary>
public sealed partial class PeopleDirectory
{
    /// <summary>Organisation's sample people with their managers, as Organisation's sample organisation resolves them.</summary>
    private static readonly (string Name, string[] Managers)[] OrganisationSample =
    [
        ("Olivia Hart", []),
        ("Marcus Webb", ["Olivia Hart"]),
        ("Priya Nair", ["Olivia Hart"]),
        ("Tom Fischer", ["Priya Nair"]),
        ("Claire Dubois", ["Olivia Hart"]),
        ("Julien Moreau", ["Claire Dubois"]),
        ("Amelie Laurent", ["Claire Dubois"]),
        ("Grace Okafor", ["Marcus Webb"]),
        ("Daniel Kim", ["Grace Okafor"]),
        ("Sofia Rossi", ["Grace Okafor"]),
        ("Liam O'Brien", ["Marcus Webb"]),
        ("Mei Chen", ["Liam O'Brien"]),
        ("Hannah Scott", ["Liam O'Brien"]),
        ("Ravi Patel", ["Liam O'Brien"]),
        ("Jack Wilson", ["Hannah Scott", "Ravi Patel"]),
        ("Zara Ahmed", ["Hannah Scott", "Ravi Patel"]),
        ("Noah Taylor", ["Priya Nair"]),
        ("Emma Clarke", ["Noah Taylor"]),
        ("Lucas Brown", ["Noah Taylor"]),
        ("Isla Murphy", ["Noah Taylor"]),
        ("Ethan Wright", ["Claire Dubois"]),
        ("Chloe Martin", ["Ethan Wright"]),
        ("Oliver Green", ["Chloe Martin"]),
        ("Ava Thompson", ["Chloe Martin"]),
        ("Mia Robinson", ["Julien Moreau"]),
    ];

    /// <summary>People &amp; Culture, the unit Organisation's sample designates HR.</summary>
    private static readonly string[] SampleHr = ["Grace Okafor", "Daniel Kim", "Sofia Rossi"];

    /// <summary>Support has no lead, so its officers escalate to the Delivery Manager, covered by Tom Fischer while Noah Taylor is on leave.</summary>
    private static readonly string[] SampleSupport = ["Emma Clarke", "Lucas Brown", "Isla Murphy"];

    public Result<PeopleDirectory> WithSamplePeople(DateOnly today)
    {
        var hr = new Access(null, null, true, false, today);
        var baseline = new DateOnly(today.Year - 1, 1, 1);
        var directory = this;
        Rejection? failure = null;
        var created = new HashSet<string>();

        void Apply(Func<PeopleDirectory, Result<PeopleDirectory>> change)
        {
            if (failure is not null) return;
            var result = change(directory);
            if (result is Result<PeopleDirectory>.Accepted ok) directory = ok.Value;
            else failure = ((Result<PeopleDirectory>.Rejected)result).Reason;
        }

        void Person(string name, DateOnly start, EmploymentType type = EmploymentType.Employee, int birthYear = 1985)
        {
            var id = SamplePerson(name);
            if (directory.people.ContainsKey(id)) return;
            var (given, family) = Split(name);
            var login = Login(name);
            var details = new PersonDetails(given, family,
                WorkEmail: Email.Parse(login + "@nova.example"),
                WorkPhone: Phone.Parse("+61 7 3000 " + (1000 + name.Sum(c => c) % 9000).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                PersonalEmail: Email.Parse(login + "@home.example"),
                HomeAddress: ["1 Sample Street", "Brisbane QLD 4000"],
                DateOfBirth: new DateOnly(birthYear, 1 + name.Length % 12, 1 + name.Length % 28),
                EmergencyContacts: [new EmergencyContact(Name.Parse("Sample Contact of " + given.Value)!.Value, Name.Parse("Partner"), Phone.Parse("+61 400 000 000")!.Value)]);
            Apply(d => d.Register(id, details, type, start, today));
            Apply(d => d.LinkLogin(hr, id, d.people[id].Revision, LoginSubject.Parse(login)));
            created.Add(name);
        }

        void End(string name, DateOnly lastDay) => Apply(d =>
        {
            var p = d.people[SamplePerson(name)];
            return d.ChangePeriod(hr, p.Id, p.Revision, p.Current.Start, p.Current.Type, p.Current.Start, lastDay);
        });

        void Rehire(string name, EmploymentType type, DateOnly start) =>
            Apply(d => d.Rehire(hr, SamplePerson(name), d.people[SamplePerson(name)].Revision, type, start));

        foreach (var (name, _) in OrganisationSample) Person(name, baseline);

        if (!directory.people.ContainsKey(SamplePerson("Ben Carter")))
        {
            Person("Ben Carter", new DateOnly(today.Year - 4, 2, 1), birthYear: 1988);
            End("Ben Carter", today.AddMonths(-3));
        }
        if (!directory.people.ContainsKey(SamplePerson("Rosa Diaz")))
        {
            Person("Rosa Diaz", new DateOnly(today.Year - 6, 2, 1));
            End("Rosa Diaz", new DateOnly(today.Year - 3, 6, 30));
            Rehire("Rosa Diaz", EmploymentType.Employee, new DateOnly(today.Year - 1, 3, 1));
        }
        if (!directory.people.ContainsKey(SamplePerson("Kai Nguyen")))
        {
            var switched = new DateOnly(today.Year, today.Month, 1).AddMonths(-6);
            Person("Kai Nguyen", baseline, EmploymentType.Contractor);
            End("Kai Nguyen", switched.AddDays(-1));
            Rehire("Kai Nguyen", EmploymentType.Employee, switched);
        }
        Person("Leo Park", today.AddDays(21));
        if (!directory.people.ContainsKey(SamplePerson("Pat Error")))
        {
            Person("Pat Error", today);
            Apply(d => d.Delete(hr, SamplePerson("Pat Error"), d.people[SamplePerson("Pat Error")].Revision));
        }

        // Pending requests: a new starter, and Ben Carter returning, which the duplicate warning finds.
        var submitted = new DateTimeOffset(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(10));
        var ben = directory.people[SamplePerson("Ben Carter")].Details;
        foreach (var (key, requester, request) in new[]
        {
            ("Nina Novak", "Priya Nair", new NewPerson(new PersonDetails(Name.Parse("Nina")!.Value, Name.Parse("Novak")!.Value), EmploymentType.Employee, today.AddDays(28), "Sample request: a new operations analyst.")),
            ("Ben Carter", "Noah Taylor", new NewPerson(new PersonDetails(ben.LegalGivenNames, ben.FamilyName, DateOfBirth: ben.DateOfBirth), EmploymentType.Contractor, today.AddDays(14), "Sample request: Ben returns as a contractor.")),
        })
        {
            var id = new RequestId(SampleGuid("request:" + key));
            if (!directory.state.Requests.ContainsKey(id))
                Apply(d => d.SubmitRequest(new Access(LoginSubject.Parse(Login(requester)), SamplePerson(requester), false, false, today), id, request, submitted));
        }

        // Once Organisation feeds the replica, who manages whom and who holds HR come only from it (People slice 2, S2-6).
        if (directory.FedByOrganisation) return failure is { } refused ? Rejected(refused) : Accepted(directory);

        // The Organisation replica, only for people this run created, so a rerun on any later day changes nothing.
        var restructure = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        foreach (var (name, managers) in OrganisationSample.Where(p => created.Contains(p.Name)))
            directory = directory.KnowReportingLine(SamplePerson(name), baseline, managers.Select(SamplePerson));
        foreach (var name in SampleHr.Where(created.Contains))
            directory = directory.KnowDesignation(SamplePerson(name), Designation.Hr, baseline, true);
        foreach (var name in SampleSupport.Where(created.Contains))
            directory = directory
                .KnowReportingLine(SamplePerson(name), today.AddDays(-14), [SamplePerson("Tom Fischer")])
                .KnowReportingLine(SamplePerson(name), today.AddDays(61), [SamplePerson("Noah Taylor")]);
        if (created.Contains("Chloe Martin"))
            directory = directory.KnowReportingLine(SamplePerson("Chloe Martin"), restructure, [SamplePerson("Claire Dubois")]);

        return failure is { } reason ? Rejected(reason) : Accepted(directory);
    }

    private static (Name Given, Name Family) Split(string name)
    {
        var space = name.IndexOf(' ');
        return (Name.Parse(name[..space])!.Value, Name.Parse(name[(space + 1)..])!.Value);
    }

    /// <summary>A sample login subject, such as liam.obrien.</summary>
    private static string Login(string name) =>
        string.Join('.', name.ToLowerInvariant().Split(' ').Select(part => new string([.. part.Where(char.IsLetter)])));

    /// <summary>The id Organisation's sample gives a person of this name, so both samples describe the same people.</summary>
    private static PersonId SamplePerson(string name) => new(SampleGuid("person:" + name));

    private static Guid SampleGuid(string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("myshell-organisation-sample:" + key)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80); // a fixed, name-based version nibble, as Organisation's sample uses
        return new Guid(bytes);
    }
}
