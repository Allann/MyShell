using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.People;
using MyShell.WidgetContracts;
using Xunit;

namespace People.Tests;

/// <summary>People slice 2, S2-1, S2-2, S2-6 and S2-8: the Organisation replica fed by Organisation's snapshot and events.</summary>
public class OrganisationEventTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UtcNow;
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);
    private static readonly string LongAgo = Today.AddYears(-5).ToString("yyyy-MM-dd");

    /// <summary>The id both samples give a person.</summary>
    private static Guid SampleId(string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("myshell-organisation-sample:person:" + name)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        return new Guid(bytes);
    }

    private static EventConsumer Organisation(PeopleHost host) => host.Services.GetRequiredService<PeopleEvents>().Organisation;

    private static object Line(Guid person, string effective, params Guid[] managers) =>
        new { type = "reportingLine.changed", effective, person, managingPosition = managers.Length == 0 ? (Guid?)null : Guid.CreateVersion7(), managers };

    private static object Hr(Guid person, string effective, bool held) =>
        new { type = "designation.changed", effective, person, designation = "HR", held };

    private static CloudEvent Event(long sequence, object data) =>
        new(Guid.CreateVersion7(), "organisation", JsonSerializer.SerializeToElement(data).GetProperty("type").GetString()!, At, sequence, JsonSerializer.SerializeToElement(data));

    private static byte[] Snapshot(long position, object[] reportingLines, object[] designations) =>
        JsonSerializer.SerializeToUtf8Bytes(new { structure = new { units = Array.Empty<object>() }, reportingLines, designations, position });

    private static async Task<bool> HrRights(PeopleHost host, string subject) =>
        (await host.As(subject).GetFromJsonAsync<JsonObject>("/api/me"))!["hrRights"]!.GetValue<bool>();

    private static async Task<string> SeenBy(PeopleHost host, string subject, string person) =>
        (await host.As(subject).GetFromJsonAsync<JsonObject>($"/api/people/{SampleId(person)}"))!["visibility"]!.GetValue<string>();

    [Fact]
    public async Task Organisations_snapshot_replaces_the_sample_replica_and_later_events_apply()
    {
        using var host = new PeopleHost();
        Assert.Equal(System.Net.HttpStatusCode.OK, (await host.CreateClient().PostAsync("/api/sample", null)).StatusCode);
        Assert.True(await HrRights(host, "grace.okafor"));
        var consumer = Organisation(host);

        await consumer.ApplySnapshotAsync(Snapshot(7,
            [Line(SampleId("Mia Robinson"), LongAgo, SampleId("Ravi Patel"))],
            [Hr(SampleId("Mia Robinson"), LongAgo, true)]), CancellationToken.None);

        Assert.False(await HrRights(host, "grace.okafor"));
        Assert.True(await HrRights(host, "mia.robinson"));
        Assert.Equal("manager", await SeenBy(host, "ravi.patel", "Mia Robinson"));
        Assert.Equal("basic", await SeenBy(host, "liam.obrien", "Mei Chen"));

        Assert.False(await consumer.ApplyAsync(Event(7, Hr(SampleId("Grace Okafor"), LongAgo, true)), CancellationToken.None));
        Assert.True(await consumer.ApplyAsync(Event(8, Hr(SampleId("Grace Okafor"), LongAgo, true)), CancellationToken.None));
        Assert.True(await consumer.ApplyAsync(Event(9, Line(SampleId("Mei Chen"), LongAgo, SampleId("Liam O'Brien"))), CancellationToken.None));
        Assert.True(await HrRights(host, "grace.okafor"));
        Assert.Equal("manager", await SeenBy(host, "liam.obrien", "Mei Chen"));
    }

    [Fact]
    public async Task Gaining_HR_in_Organisation_ends_bootstrap_mode_and_the_sample_then_seeds_no_replica()
    {
        using var host = new PeopleHost();
        var consumer = Organisation(host);
        await consumer.ApplySnapshotAsync(Snapshot(0, [], []), CancellationToken.None);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await host.CreateClient().PostAsync("/api/sample", null)).StatusCode);

        var me = (await host.CreateClient().GetFromJsonAsync<JsonObject>("/api/me"))!;
        Assert.True(me["bootstrap"]!.GetValue<bool>());
        Assert.False(await HrRights(host, "grace.okafor"));

        Assert.True(await consumer.ApplyAsync(Event(1, Hr(SampleId("Grace Okafor"), LongAgo, true)), CancellationToken.None));

        Assert.False((await host.CreateClient().GetFromJsonAsync<JsonObject>("/api/me"))!["bootstrap"]!.GetValue<bool>());
        Assert.True(await HrRights(host, "grace.okafor"));
    }

    [Fact]
    public async Task An_event_type_Organisation_adds_later_is_recorded_and_otherwise_ignored()
    {
        using var host = new PeopleHost();
        var consumer = Organisation(host);

        var later = new CloudEvent(Guid.CreateVersion7(), "organisation", "orgUnit.created", At, 1, JsonSerializer.SerializeToElement(new { }));

        Assert.True(await consumer.ApplyAsync(later, CancellationToken.None));
        Assert.False(await consumer.ApplyAsync(later, CancellationToken.None));
    }

    [Fact]
    public async Task The_manifest_declares_that_People_consumes_Organisations_reporting_lines_and_designations()
    {
        using var host = new PeopleHost();
        var manifest = (await host.CreateClient().GetFromJsonAsync<JsonObject>("/widget.json"))!;

        var consumes = Assert.Single(manifest["events"]!["consumes"]!.AsArray())!;
        Assert.Equal("organisation", consumes["from"]!.GetValue<string>());
        Assert.Equal(["reportingLine.changed", "designation.changed"], consumes["types"]!.AsArray().Select(t => t!.GetValue<string>()));
        Assert.Empty(WidgetContractValidation.ValidateManifest(PeopleDefinition.Manifest));
    }
}
