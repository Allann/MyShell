using System.Security.Cryptography;
using System.Text;

namespace MyShell.OrganisationDomain;

/// <summary>
/// AC-12: a fictional company for developers, loaded without manual entry. It covers every
/// reporting-line case: an explicit Brisbane-to-Paris "reports to", a job-shared head, acting cover for
/// long service leave, a vacant head that escalates, a head reporting to its parent unit's head and a
/// future-dated restructure. Running it again creates nothing new and changes no existing record.
/// </summary>
public sealed partial class Structure
{
    private static readonly (string Code, string Name, UnitType Type, string? Parent, string? Designation)[] SampleUnits =
    [
        ("NOVA", "Nova Holdings", UnitType.Company, null, null),
        ("CORP", "Corporate Services", UnitType.Division, "NOVA", null),
        ("OPS", "Operations", UnitType.Division, "NOVA", null),
        ("TECH", "Technology", UnitType.Division, "NOVA", null),
        ("PC", "People & Culture", UnitType.Department, "CORP", "HR"),
        ("FIN", "Finance", UnitType.Department, "CORP", null),
        ("DEL", "Service Delivery", UnitType.Department, "OPS", null),
        ("ENG", "Engineering", UnitType.Department, "TECH", null),
        ("PAY", "Payroll", UnitType.Team, "FIN", null),
        ("SUP", "Customer Support", UnitType.Team, "DEL", null),
        ("PLAT", "Platform", UnitType.Team, "ENG", null),
    ];

    private static readonly (string Code, string Name, LocationType Type, string? Parent, string? Calendar, string? Zone, string? Address)[] SampleLocations =
    [
        ("BNE", "Brisbane", LocationType.Site, null, "Aussie", "Australia/Brisbane", "100 Example Street, Brisbane"),
        ("BNE-T1", "Tower One", LocationType.Building, "BNE", null, null, null),
        ("BNE-L10", "Level 10", LocationType.Floor, "BNE-T1", null, null, null),
        ("BNE-L11", "Level 11", LocationType.Floor, "BNE-T1", null, null, null),
        ("PAR", "Paris", LocationType.Site, null, null, "Europe/Paris", "1 Rue d'Exemple, Paris"),
    ];

    private static readonly (string Unit, string Location)[] SampleLinks =
    [
        ("NOVA", "BNE-L11"), ("CORP", "BNE-L11"), ("OPS", "BNE-L11"), ("DEL", "BNE-L11"), ("SUP", "BNE-L11"),
        ("PC", "BNE-L10"), ("FIN", "BNE-L10"), ("PAY", "BNE-L10"), ("ENG", "BNE-L10"), ("PLAT", "BNE-L10"),
        ("TECH", "PAR"),
    ];

    /// <summary>Positions and who fills them: (person, location, FTE share). An empty list is a vacancy.</summary>
    private static readonly (string Code, string Title, string Unit, bool Head, string? ReportsTo, (string Person, string Location, decimal Fte)[] Holders)[] SamplePositions =
    [
        ("CEO", "Chief Executive Officer", "NOVA", true, null, [("Olivia Hart", "BNE-L11", 1m)]),
        ("DIR-CORP", "Director, Corporate Services", "CORP", true, null, [("Marcus Webb", "BNE-L11", 1m)]),
        ("DIR-OPS", "Director, Operations", "OPS", true, null, [("Priya Nair", "BNE-L11", 1m)]),
        ("OPS-ANALYST", "Operations Analyst", "OPS", false, null, [("Tom Fischer", "BNE-L11", 1m)]),
        ("CTO", "Chief Technology Officer", "TECH", true, null, [("Claire Dubois", "PAR", 1m)]),
        ("CDO", "Chief Data Officer", "TECH", false, null, [("Julien Moreau", "PAR", 1m)]),
        ("DATA-ENG-PAR", "Data Engineer", "TECH", false, null, [("Amelie Laurent", "PAR", 1m)]),
        ("HEAD-PEOPLE", "Head of People & Culture", "PC", true, null, [("Grace Okafor", "BNE-L10", 1m)]),
        ("HR-ADV-1", "HR Advisor", "PC", false, null, [("Daniel Kim", "BNE-L10", 1m)]),
        ("HR-ADV-2", "HR Advisor", "PC", false, null, [("Sofia Rossi", "BNE-L10", 1m)]),
        ("FIN-MGR", "Finance Manager", "FIN", true, null, [("Liam O'Brien", "BNE-L10", 1m)]),
        ("FIN-OFF", "Finance Officer", "FIN", false, null, [("Mei Chen", "BNE-L10", 1m)]),
        ("PAY-LEAD", "Payroll Lead", "PAY", true, null, [("Hannah Scott", "BNE-L10", 0.5m), ("Ravi Patel", "BNE-L10", 0.5m)]),
        ("PAY-OFF-1", "Payroll Officer", "PAY", false, null, [("Jack Wilson", "BNE-L10", 1m)]),
        ("PAY-OFF-2", "Payroll Officer", "PAY", false, null, [("Zara Ahmed", "BNE-L10", 1m)]),
        ("DEL-MGR", "Delivery Manager", "DEL", true, null, [("Noah Taylor", "BNE-L11", 1m)]),
        ("SUP-LEAD", "Support Lead", "SUP", true, null, []),
        ("SUP-OFF-1", "Support Officer", "SUP", false, null, [("Emma Clarke", "BNE-L11", 1m)]),
        ("SUP-OFF-2", "Support Officer", "SUP", false, null, [("Lucas Brown", "BNE-L11", 1m)]),
        ("SUP-OFF-3", "Support Officer", "SUP", false, null, [("Isla Murphy", "BNE-L11", 1m)]),
        ("ENG-MGR", "Engineering Manager", "ENG", true, null, [("Ethan Wright", "BNE-L10", 1m)]),
        ("PLAT-LEAD", "Platform Lead", "PLAT", true, null, [("Chloe Martin", "BNE-L10", 1m)]),
        ("PLAT-ENG-1", "Platform Engineer", "PLAT", false, null, [("Oliver Green", "BNE-L10", 1m)]),
        ("PLAT-ENG-2", "Platform Engineer", "PLAT", false, null, [("Ava Thompson", "BNE-L10", 1m)]),
        ("DATA-ANALYST", "Data Analyst", "PLAT", false, "CDO", [("Mia Robinson", "BNE-L10", 1m)]),
    ];

    /// <summary>Loads the sample organisation, dated around <paramref name="today"/>, adding only records whose codes are new.</summary>
    public Result<Structure> WithSampleOrganisation(DateOnly today) => WithSampleOrganisation(today, out _);

    /// <summary>
    /// Loads the sample organisation. Once People feeds the person replica (People slice 2, S2-6) the sample adds no people:
    /// it places only sample people People knows and who are active on its baseline, and <paramref name="skipped"/> counts the rest.
    /// </summary>
    public Result<Structure> WithSampleOrganisation(DateOnly today, out int skipped)
    {
        var loader = new SampleLoader(this, new DateOnly(today.Year - 1, 1, 1));
        loader.Load(today);
        skipped = loader.Skipped;
        return loader.Result;
    }

    private sealed class SampleLoader(Structure start, DateOnly baseline)
    {
        private Structure s = start;
        private Rejection? failure;
        private readonly HashSet<string> created = [];
        private readonly Dictionary<string, PlacementId> substantive = [];

        public Result<Structure> Result => failure is { } reason ? Rejected(reason) : Accepted(s);
        public int Skipped { get; private set; }

        /// <summary>Whether a sample placement for <paramref name="person"/> from <paramref name="from"/> can be made; counts it when not.</summary>
        private bool CanPlace(string person, DateOnly from)
        {
            if (!s.FedByPeople || s.Placeable(PersonOf(person), from)) return true;
            Skipped++;
            return false;
        }

        public void Load(DateOnly today)
        {
            if (!s.FedByPeople)
                foreach (var person in SamplePositions.SelectMany(p => p.Holders).Select(h => h.Person).Distinct())
                    s = s.KnowPerson(PersonOf(person), 1, Name.Parse(person + " (sample)")!.Value, baseline, null);

            foreach (var u in SampleUnits)
                Create(u.Code, UnitByCode(u.Code), id => s.CreateUnit(new UnitId(id), new(C(u.Code), N(u.Name), u.Type, u.Parent is { } p ? UnitByCode(p) : null, u.Designation is { } d ? Designation.Parse(d) : null), baseline));
            foreach (var l in SampleLocations)
                Create(l.Code, LocationByCode(l.Code), id => s.CreateLocation(new LocationId(id), new(C(l.Code), N(l.Name), l.Type, l.Parent is { } p ? LocationByCode(p) : null, l.Address, l.Zone is { } z ? Zone.Parse(z) : null, l.Calendar is { } c ? CalendarNamed(c) : null), baseline));
            foreach (var (unit, location) in SampleLinks.Where(link => created.Contains(link.Unit) || created.Contains(link.Location)))
                Apply(s.LinkUnitLocation(UnitByCode(unit)!.Value, LocationByCode(location)!.Value, baseline));
            foreach (var p in SamplePositions)
                Create(p.Code, PositionByCode(p.Code), id => s.CreatePosition(new PositionId(id), new(C(p.Code), N(p.Title), Fte.Parse(1m)!.Value, UnitByCode(p.Unit)!.Value, p.Head, p.ReportsTo is { } r ? PositionByCode(r) : null), baseline));
            foreach (var p in SamplePositions.Where(p => created.Contains(p.Code)))
            {
                foreach (var (person, location, fte) in p.Holders.Where(h => CanPlace(h.Person, baseline)))
                {
                    var id = PlacementId.New();
                    Apply(s.StartPlacement(id, new(PersonOf(person), PositionByCode(p.Code)!.Value, LocationByCode(location)!.Value, Fte.Parse(fte)!.Value, PlacementType.Substantive, null, IsPrimary: true), baseline, null));
                    substantive[person] = id;
                }
            }

            // Follow-ups apply only to records this run created, so a rerun on any later day changes nothing.
            if (substantive.TryGetValue("Noah Taylor", out var onLeave) && created.Contains("OPS-ANALYST") && CanPlace("Tom Fischer", today.AddDays(-14)))
                Apply(s.StartPlacement(PlacementId.New(), new(PersonOf("Tom Fischer"), PositionByCode("DEL-MGR")!.Value, LocationByCode("BNE-L11")!.Value, Fte.Parse(1m)!.Value, PlacementType.Acting, onLeave, IsPrimary: false), today.AddDays(-14), today.AddDays(60)));
            if (created.Contains("PLAT") && UnitByCode("PLAT") is { } platform && s.units[platform].Versions[0].Details is var details)
                Apply(s.ChangeUnit(platform, s.units[platform].Revision, details with { Parent = UnitByCode("TECH") }, new DateOnly(today.Year, today.Month, 1).AddMonths(1)));
        }

        private void Create(string code, object? existing, Func<Guid, Result<Structure>> create)
        {
            if (existing is not null || failure is not null) return;
            Apply(create(Guid.CreateVersion7()));
            created.Add(code);
        }

        private void Apply(Result<Structure> result)
        {
            if (failure is not null) return;
            if (result is Result<Structure>.Accepted ok) s = ok.Value;
            else failure = ((Result<Structure>.Rejected)result).Reason;
        }

        private UnitId? UnitByCode(string code) => s.units.Values.FirstOrDefault(u => u.Versions.Any(v => v.Details.Code.Matches(C(code))))?.Id;
        private LocationId? LocationByCode(string code) => s.locations.Values.FirstOrDefault(l => l.Versions.Any(v => v.Details.Code.Matches(C(code))))?.Id;
        /// <summary>Calendar's unretired calendar of this name, when the copy knows one: the sample never invents calendars (event delivery AC-11).</summary>
        private CalendarId? CalendarNamed(string name) => s.state.Calendars.Values.Where(c => !c.IsRetired && c.Name.Value == name).Select(c => (CalendarId?)c.Id).FirstOrDefault();
        private PositionId? PositionByCode(string code) => s.positions.Values.FirstOrDefault(p => p.Versions.Any(v => v.Details.Code.Matches(C(code))))?.Id;
        private static PersonId PersonOf(string name) => SampleId<PersonId>("person:" + name);
        private static Code C(string value) => Code.Parse(value)!.Value;
        private static Name N(string value) => Name.Parse(value)!.Value;
    }

    /// <summary>A stable id for a sample person or calendar, so reruns find the same replica record.</summary>
    private static T SampleId<T>(string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("myshell-organisation-sample:" + key)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80); // a fixed, name-based version nibble
        var guid = new Guid(bytes);
        return (T)Activator.CreateInstance(typeof(T), guid)!;
    }
}
