using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.PeopleDomain;
using MyShell.PeopleInfrastructure;

namespace MyShell.People;

/// <summary>
/// What People consumes (slice 2): Organisation's <c>reportingLine.changed</c> and <c>designation.changed</c>, which keep the
/// Organisation replica in step after bootstrapping it once from Organisation's snapshot timelines. Each is applied in the
/// consumer's transaction; the replica publishes nothing, as it changes no published profile.
/// </summary>
public sealed class PeopleEvents
{
    public const string OrganisationSource = "organisation";
    private readonly SqlitePeopleStore store;

    public PeopleEvents(string databasePath, TimeProvider clock)
    {
        store = new SqlitePeopleStore(databasePath, clock);
        Organisation = new EventConsumer(OrganisationSource, PeopleDefinition.Manifest.Id, () => SqlitePeopleStore.Connect(databasePath), ApplyOrganisationAsync)
        {
            Bootstrap = BootstrapOrganisationAsync,
        };
    }

    public EventConsumer Organisation { get; }

    private async Task ApplyOrganisationAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
    {
        Func<PeopleDirectory, PeopleDirectory>? change = received.Type switch
        {
            "reportingLine.changed" when ReportingLine(received.Data) is var line => d => d.KnowReportingLine(line.Person, line.Effective, line.Managers),
            "designation.changed" when Designation(received.Data) is var held => d => d.KnowDesignation(held.Person, held.Designation, held.Effective, held.Held),
            // A type Organisation adds later is recorded as seen and otherwise ignored.
            _ => null,
        };
        if (change is null) return;
        await store.ChangeWithinAsync(connection, transaction, d => new Result<PeopleDirectory>.Accepted(change(d)), ct).ConfigureAwait(false);
    }

    /// <summary>Organisation's snapshot timelines are authoritative: the replica becomes exactly them; the raw structure is ignored.</summary>
    private async Task BootstrapOrganisationAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var lines = pages.SelectMany(page => page.GetProperty("reportingLines").EnumerateArray()).Select(ReportingLine).ToList();
        var designations = pages.SelectMany(page => page.GetProperty("designations").EnumerateArray()).Select(Designation).ToList();
        await store.ChangeWithinAsync(connection, transaction, d => new Result<PeopleDirectory>.Accepted(d.BootstrapOrganisation(lines, designations)), ct).ConfigureAwait(false);
    }

    private static ReportingLineEntry ReportingLine(JsonElement data) => new(
        new PersonId(data.GetProperty("person").GetGuid()),
        Effective(data),
        [.. data.GetProperty("managers").EnumerateArray().Select(m => new PersonId(m.GetGuid()))]);

    private static DesignationEntry Designation(JsonElement data) => new(
        new PersonId(data.GetProperty("person").GetGuid()),
        PeopleDomain.Designation.Parse(data.GetProperty("designation").GetString()) ?? throw new FormatException("A designation is not valid."),
        Effective(data),
        data.GetProperty("held").GetBoolean());

    private static DateOnly Effective(JsonElement data) =>
        DateOnly.ParseExact(data.GetProperty("effective").GetString()!, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
