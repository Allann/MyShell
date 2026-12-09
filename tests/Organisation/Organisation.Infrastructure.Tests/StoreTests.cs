using System.Text.Json;
using System.Text.Json.Nodes;
using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;
using Xunit;

namespace Organisation.Infrastructure.Tests;

public sealed class TempDatabase : IDisposable
{
    private readonly string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "myshell-organisation-tests", Guid.NewGuid().ToString("N"));
    public string Path => System.IO.Path.Combine(folder, "organisation.db");
    public SqliteOrganisationStore Open() => new(Path, TimeProvider.System);
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
}

public class StoreTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1), Mar1 = new(2026, 3, 1);

    private static UnitDetails Unit(string code, UnitId? parent = null, Designation? designation = null) =>
        new(Code.Parse(code)!.Value, Name.Parse(code)!.Value, UnitType.Team, parent, designation);

    private static Structure Ok(Result<Structure> result) => Assert.IsType<Result<Structure>.Accepted>(result).Value;

    /// <summary>A structure that uses every kind of record, so a round trip exercises all of the document.</summary>
    private static Structure Rich()
    {
        var (unit, head, staff, site, floor, place, acting) = (UnitId.New(), PositionId.New(), PositionId.New(), LocationId.New(), LocationId.New(), PlacementId.New(), PlacementId.New());
        var (ann, bob, calendar) = (PersonId.New(), PersonId.New(), CalendarId.New());
        var s = Structure.Empty
            .KnowCalendar(calendar, 4, Code.Parse("AUS")!.Value, Name.Parse("Aussie")!.Value)
            .KnowPerson(ann, 2, Name.Parse("Ann")!.Value, Jan1, null)
            .KnowPerson(bob, 1, Name.Parse("Bob")!.Value, Jan1, new DateOnly(2027, 1, 1));
        s = Ok(s.CreateUnit(unit, Unit("PC", designation: Designation.Parse("HR")), Jan1));
        s = Ok(s.ChangeUnit(unit, Revision.Initial, Unit("PC", designation: Designation.Parse("HR")) with { Name = Name.Parse("People & Culture")!.Value }, Mar1));
        s = Ok(s.CreatePosition(head, new(Code.Parse("HEAD")!.Value, Name.Parse("Head")!.Value, Fte.Parse(1m)!.Value, unit, true, null), Jan1));
        s = Ok(s.CreatePosition(staff, new(Code.Parse("STAFF")!.Value, Name.Parse("Staff")!.Value, Fte.Parse(0.8m)!.Value, unit, false, head), Jan1));
        s = Ok(s.CreateLocation(site, new(Code.Parse("BNE")!.Value, Name.Parse("Brisbane")!.Value, LocationType.Site, null, "1 Queen St", Zone.Parse("Australia/Brisbane"), calendar), Jan1));
        s = Ok(s.CreateLocation(floor, new(Code.Parse("F1")!.Value, Name.Parse("Floor 1")!.Value, LocationType.Floor, site, null, null, null), Jan1));
        s = Ok(s.LinkUnitLocation(unit, floor, Jan1));
        s = Ok(s.StartPlacement(place, new(ann, head, floor, Fte.Parse(1m)!.Value, PlacementType.Substantive, null, true), Jan1, null));
        s = Ok(s.StartPlacement(acting, new(bob, head, floor, Fte.Parse(1m)!.Value, PlacementType.Acting, place, false), Mar1, new DateOnly(2026, 4, 30)));
        return s.RetireCalendar(calendar, 5);
    }

    private static string Json(StructureDocument document) => JsonSerializer.Serialize(document, OrganisationJson.Options);

    [Fact]
    public async Task An_accepted_change_is_durable_and_its_facts_are_recorded_in_order()
    {
        using var db = new TempDatabase();
        var (a, b) = (UnitId.New(), UnitId.New());

        await db.Open().ChangeAsync(s => s.CreateUnit(a, Unit("A"), Jan1));
        await db.Open().ChangeAsync(s => s.CreateUnit(b, Unit("B", a), Jan1));

        var reopened = db.Open();
        Assert.Equal(2, (await reopened.ReadAsync()).UnitsAsAt(Jan1).Count);
        var facts = await reopened.FactsAfterAsync(0, 100);
        Assert.Equal([(1L, "orgUnit.created"), (2L, "orgUnit.created")], facts.Select(f => (f.Position, f.Type)));
    }

    [Fact]
    public async Task A_rejected_change_writes_nothing()
    {
        using var db = new TempDatabase();
        var store = db.Open();
        await store.ChangeAsync(s => s.CreateUnit(UnitId.New(), Unit("A"), Jan1));

        var result = await store.ChangeAsync(s => s.CreateUnit(UnitId.New(), Unit("A"), Jan1));

        Assert.Equal(Rejection.DuplicateCode, Assert.IsType<Result<Structure>.Rejected>(result).Reason);
        Assert.Single((await store.ReadAsync()).UnitsAsAt(Jan1));
        Assert.Single(await store.FactsAfterAsync(0, 100));
    }

    [Fact]
    public async Task The_snapshot_carries_the_position_to_follow_facts_from()
    {
        using var db = new TempDatabase();
        var store = db.Open();
        await store.ChangeAsync(s => s.CreateUnit(UnitId.New(), Unit("A"), Jan1));

        var snapshot = await store.SnapshotAsync();
        await store.ChangeAsync(s => s.CreateUnit(UnitId.New(), Unit("B"), Jan1));

        Assert.Equal(1, snapshot.Position);
        Assert.Single(snapshot.Structure.Units);
        Assert.Equal(["orgUnit.created"], (await store.FactsAfterAsync(snapshot.Position, 100)).Select(f => f.Type));
    }

    [Fact]
    public async Task Concurrent_changes_from_the_same_revision_let_exactly_one_win()
    {
        using var db = new TempDatabase();
        var id = UnitId.New();
        await db.Open().ChangeAsync(s => s.CreateUnit(id, Unit("A"), Jan1));

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            Task.Run(() => db.Open().ChangeAsync(s => s.ChangeUnit(id, Revision.Initial, Unit("A") with { Name = Name.Parse("Name " + i)!.Value }, Mar1)))));

        Assert.Single(attempts.OfType<Result<Structure>.Accepted>());
        Assert.All(attempts.OfType<Result<Structure>.Rejected>(), r => Assert.Equal(Rejection.StaleRevision, r.Reason));
    }

    [Fact]
    public async Task Every_kind_of_record_survives_a_round_trip()
    {
        using var db = new TempDatabase();
        var rich = Rich();

        await db.Open().ChangeAsync(_ => new Result<Structure>.Accepted(rich));

        var restored = await db.Open().ReadAsync();
        Assert.Equal(Json(rich.ToDocument()), Json(restored.ToDocument()));
        Assert.Empty(restored.FactsSince(rich));
    }

    [Fact]
    public async Task Facts_are_published_as_plain_json_with_ids_codes_and_dates()
    {
        using var db = new TempDatabase();
        var (unit, position) = (UnitId.New(), PositionId.New());
        var store = db.Open();
        await store.ChangeAsync(s => s.CreateUnit(unit, Unit("OPS"), Jan1));

        await store.ChangeAsync(s => s.CreatePosition(position, new(Code.Parse("LEAD")!.Value, Name.Parse("Lead")!.Value, Fte.Parse(0.5m)!.Value, unit, true, null), Mar1));

        var fact = (await store.FactsAfterAsync(1, 100)).Single();
        var data = JsonNode.Parse(fact.Data)!;
        Assert.Equal(("position.created", Mar1), (fact.Type, fact.Effective));
        Assert.Equal(position.Value.ToString(), data["position"]!.GetValue<string>());
        Assert.Equal("LEAD", data["details"]!["code"]!.GetValue<string>());
        Assert.Equal(0.5m, data["details"]!["fte"]!.GetValue<decimal>());
        Assert.Equal(unit.Value.ToString(), data["details"]!["unit"]!.GetValue<string>());
        Assert.Equal("2026-03-01", data["effective"]!.GetValue<string>());
    }
}
