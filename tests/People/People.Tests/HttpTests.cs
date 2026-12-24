using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyShell.People;
using MyShell.PeopleDomain;
using Xunit;

namespace People.Tests;

public sealed class PeopleHost : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), "myshell-people-tests", Guid.NewGuid().ToString("N"), "people.db");
    private readonly string? overridePath;
    private readonly Dictionary<string, string?> settings;

    public PeopleHost(string? databasePath = null, Dictionary<string, string?>? settings = null)
    {
        overridePath = databasePath;
        this.settings = settings ?? [];
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureAppConfiguration((_, config) =>
        config.AddInMemoryCollection(new Dictionary<string, string?>(settings)
        {
            ["MYSHELL_STANDALONE"] = "true",
            ["PEOPLE_DATA_PATH"] = overridePath ?? DatabasePath,
            ["PEOPLE_ADMINISTRATOR_SUBJECT"] = settings.GetValueOrDefault("PEOPLE_ADMINISTRATOR_SUBJECT", "installer"),
        }));

    /// <summary>A client whose requests carry <paramref name="subject"/> as the forwarded login identity.</summary>
    public HttpClient As(string subject)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-MyShell-Subject", subject);
        return client;
    }

    /// <summary>Stands in for Organisation's event stream, which slice 1 does not receive (see Delivery slices).</summary>
    public async Task Replicate(Func<PeopleDirectory, PeopleDirectory> apply)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IPeopleStore>().ChangeAsync(d => new Result<PeopleDirectory>.Accepted(apply(d)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        var folder = Path.GetDirectoryName(DatabasePath)!;
        if (disposing && overridePath is null && Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}

public class HttpTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    private static async Task<JsonObject> Created(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonObject> Ok(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
    }

    private static string Id(JsonNode node) => node["id"]!.GetValue<string>();
    private static long Revision(JsonNode node) => node["revision"]!.GetValue<long>();

    private static object NewPerson(string given, string family, string? workEmail = null, DateOnly? start = null) => new
    {
        legalGivenNames = given, familyName = family, workEmail, employmentType = "employee", start = start ?? Today.AddYears(-1),
    };

    private static async Task<JsonObject> FindPerson(HttpClient client, string text) =>
        (await Ok(await client.GetAsync($"/api/people?text={Uri.EscapeDataString(text)}")))["items"]!.AsArray().Single()!.AsObject();

    private static async Task<HttpClient> WithSample(PeopleHost host)
    {
        var client = host.CreateClient();
        await Ok(await client.PostAsync("/api/sample", null));
        return client;
    }

    [Fact]
    public async Task The_manifest_declares_three_views_with_unique_commands_and_events_and_each_view_serves_html()
    {
        using var host = new PeopleHost();
        using var client = host.CreateClient();

        var manifest = (await client.GetFromJsonAsync<JsonObject>("/widget.json"))!;

        Assert.Equal("people", manifest["id"]!.GetValue<string>());
        Assert.Equal(2, manifest["contractVersion"]!.GetValue<int>());
        var views = manifest["views"]!.AsArray().Select(v => v!["id"]!.GetValue<string>()).ToArray();
        Assert.Equal(["directory", "profile", "requests"], views);
        var commands = manifest["views"]!.AsArray().SelectMany(v => v!["commands"]!.AsArray()).ToArray();
        Assert.Equal(commands.Length, commands.Select(c => c!["id"]!.GetValue<string>()).Distinct().Count());
        Assert.Contains(commands, c => c!["id"]!.GetValue<string>() == "load-sample-people" && c["developerOnly"]!.GetValue<bool>());
        Assert.Equal(["person.registered", "person.profileChanged", "person.employmentChanged", "person.departed", "person.deleted", "login.linked", "login.unlinked"],
            manifest["events"]!["publishes"]!.AsArray().Select(t => t!.GetValue<string>()));
        Assert.Equal("/api/snapshot", manifest["events"]!["snapshot"]!.GetValue<string>());
        foreach (var view in views) Assert.Equal("text/html", (await client.GetAsync("/views/" + view)).Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/views/unknown")).StatusCode);
        Assert.Equal("disconnected", (await Ok(await client.GetAsync("/health")))["events"]!.GetValue<string>());
    }

    [Fact]
    public async Task Every_declared_command_is_wired_in_the_page_the_views_load()
    {
        using var host = new PeopleHost();
        using var client = host.CreateClient();

        var html = await client.GetStringAsync("/views/directory");
        Assert.Contains("src=\"/people.js\"", html);
        var page = await client.GetStringAsync("/people.js");
        foreach (var command in PeopleDefinition.Manifest.Views.SelectMany(v => v.Commands))
            Assert.Contains($"\"{command.Id}\"", page);
    }

    [Fact]
    public async Task Without_a_subject_header_the_viewer_is_the_installing_administrator_who_creates_people_in_bootstrap_mode()
    {
        using var host = new PeopleHost();
        using var admin = host.CreateClient();
        using var stranger = host.As("stranger");

        var me = await Ok(await admin.GetAsync("/api/me"));
        Assert.True(me["hrRights"]!.GetValue<bool>());
        Assert.True(me["bootstrap"]!.GetValue<bool>());
        var ann = await Created(await admin.PostAsJsonAsync("/api/people", NewPerson("Ann", "Lee", "ann@example.com")));
        Assert.Equal("E000001", ann["employeeNumber"]!.GetValue<string>());
        Assert.Equal("Ann Lee", ann["displayName"]!.GetValue<string>());
        Assert.Equal(1, Revision(ann));
        await AssertProblem(await stranger.PostAsJsonAsync("/api/people", NewPerson("Bo", "Ng")), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await admin.PostAsJsonAsync("/api/people", new { familyName = "Ng", employmentType = "employee", start = Today }), HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblem(await admin.PostAsJsonAsync("/api/people", NewPerson("Bo", "Ng", "not-an-email")), HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblem(await admin.PostAsJsonAsync("/api/people", NewPerson("Anne", "Leigh", "ANN@example.com")), HttpStatusCode.BadRequest, "duplicate_work_email");
    }

    [Fact]
    public async Task HR_edits_records_with_revision_checks_records_departures_and_rehires()
    {
        using var host = new PeopleHost();
        using var hr = host.CreateClient();
        var ann = await Created(await hr.PostAsJsonAsync("/api/people", NewPerson("Ann", "Lee", start: Today.AddYears(-2))));
        var id = Id(ann);

        var changed = await Ok(await hr.PutAsJsonAsync($"/api/people/{id}", new
        {
            revision = 1, legalGivenNames = "Ann", familyName = "Lee", preferredName = "Annie", dateOfBirth = "1990-02-03",
            homeAddress = new[] { "1 Home St" }, emergencyContacts = new[] { new { name = "Sam Lee", relationship = "Partner", phone = "0400 000 000" } },
        }));
        Assert.Equal("Annie Lee", changed["displayName"]!.GetValue<string>());
        Assert.Equal("Sam Lee", changed["emergencyContacts"]![0]!["name"]!.GetValue<string>());
        await AssertProblem(await hr.PutAsJsonAsync($"/api/people/{id}", new { revision = 1, legalGivenNames = "Ann", familyName = "Lee" }), HttpStatusCode.Conflict, "stale_revision");

        var start = Today.AddYears(-2).ToString("yyyy-MM-dd");
        var ended = await Ok(await hr.PutAsJsonAsync($"/api/people/{id}/periods/{start}", new { revision = 2, employmentType = "employee", start, end = Today.AddDays(-1) }));
        Assert.Equal("departed", ended["profile"]!["status"]!.GetValue<string>());
        var rehired = await Ok(await hr.PostAsJsonAsync($"/api/people/{id}/rehire", new { revision = 3, employmentType = "contractor", start = Today }));
        Assert.Equal(id, Id(rehired));
        Assert.Equal("E000001", rehired["employeeNumber"]!.GetValue<string>());
        Assert.Equal(2, rehired["periods"]!.AsArray().Count);
        var renumbered = await Ok(await hr.PutAsJsonAsync($"/api/people/{id}/employee-number", new { revision = 4, employeeNumber = "A-17" }));
        Assert.Equal("A-17", renumbered["employeeNumber"]!.GetValue<string>());
        var linked = await Ok(await hr.PutAsJsonAsync($"/api/people/{id}/login", new { revision = 5, loginSubject = "ann" }));
        Assert.Equal("ann", linked["login"]!.GetValue<string>());
        await AssertProblem(await hr.PutAsJsonAsync($"/api/people/{Guid.NewGuid()}/login", new { revision = 1, loginSubject = "x" }), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_soft_deleted_person_disappears_from_search_but_still_resolves_to_a_name()
    {
        using var host = new PeopleHost();
        using var hr = host.CreateClient();
        using var other = host.As("someone");
        var ann = await Created(await hr.PostAsJsonAsync("/api/people", NewPerson("Ann", "Lee")));

        await Ok(await hr.PostAsJsonAsync($"/api/people/{Id(ann)}/delete", new { revision = 1 }));

        Assert.Equal(0, (await Ok(await hr.GetAsync("/api/people?text=ann")))["total"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/people/{Id(ann)}")).StatusCode);
        var name = await Ok(await other.GetAsync($"/api/people/{Id(ann)}/name"));
        Assert.Equal("Ann Lee", name["displayName"]!.GetValue<string>());
        Assert.True(name["deleted"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/people/{Guid.NewGuid()}/name")).StatusCode);
    }

    [Fact]
    public async Task Each_viewer_sees_only_what_the_visibility_table_allows_over_HTTP()
    {
        using var host = new PeopleHost();
        using var _ = await WithSample(host);
        using var hr = host.As("grace.okafor");
        var jack = Id(await FindPerson(hr, "Jack Wilson"));

        var self = await Ok(await host.As("jack.wilson").GetAsync($"/api/people/{jack}"));
        var manager = await Ok(await host.As("hannah.scott").GetAsync($"/api/people/{jack}"));
        var colleague = await Ok(await host.As("mei.chen").GetAsync($"/api/people/{jack}"));
        var full = await Ok(await hr.GetAsync($"/api/people/{jack}"));

        Assert.Equal(["full", "manager", "basic", "full"], new[] { self, manager, colleague, full }.Select(v => v["visibility"]!.GetValue<string>()));
        Assert.NotNull(self["details"]!["dateOfBirth"]);
        Assert.NotNull(manager["emergencyContacts"]);
        Assert.NotNull(manager["profile"]!["workEmail"]);
        Assert.Null(manager["details"]);
        Assert.Null(colleague["profile"]);
        Assert.Null(colleague["emergencyContacts"]);
        Assert.Equal("Jack Wilson", colleague["displayName"]!.GetValue<string>());
        Assert.Contains("dateOfBirth", full["details"]!.ToJsonString());
        await AssertProblem(await host.As("mei.chen").PutAsJsonAsync($"/api/people/{jack}", new { revision = 2, legalGivenNames = "J", familyName = "W" }), HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task HR_access_follows_the_replicated_designation()
    {
        using var host = new PeopleHost();
        using var _ = await WithSample(host);
        var grace = Id(await FindPerson(host.As("grace.okafor"), "Grace Okafor"));

        await host.Replicate(d => d.KnowDesignation(new PersonId(Guid.Parse(grace)), Designation.Hr, Today, false));

        Assert.False((await Ok(await host.As("grace.okafor").GetAsync("/api/me")))["hrRights"]!.GetValue<bool>());
        Assert.True((await Ok(await host.As("daniel.kim").GetAsync("/api/me")))["hrRights"]!.GetValue<bool>());
        Assert.False((await Ok(await host.CreateClient().GetAsync("/api/me")))["hrRights"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Search_pages_filters_by_status_and_shows_each_result_as_the_viewer_may_see_it()
    {
        using var host = new PeopleHost();
        using var _ = await WithSample(host);
        using var hr = host.As("grace.okafor");
        using var mei = host.As("mei.chen");

        var page = await Ok(await hr.GetAsync("/api/people?page=2&size=10"));
        Assert.Equal(29, page["total"]!.GetValue<int>());
        Assert.Equal(10, page["items"]!.AsArray().Count);
        Assert.Equal(["Ben Carter"], (await Ok(await hr.GetAsync("/api/people?status=departed")))["items"]!.AsArray().Select(p => p!["displayName"]!.GetValue<string>()));
        Assert.Empty((await Ok(await mei.GetAsync("/api/people?status=departed")))["items"]!.AsArray());
        Assert.Equal("basic", (await FindPerson(mei, "Ben Carter"))["visibility"]!.GetValue<string>());
        Assert.Equal("Mei Chen", (await FindPerson(mei, "E000012"))["displayName"]!.GetValue<string>());
        await AssertProblem(await hr.GetAsync("/api/people?status=retired"), HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblem(await hr.GetAsync("/api/people?size=0"), HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task WhoAmI_returns_the_linked_person_or_no_person_without_an_error()
    {
        using var host = new PeopleHost();
        using var _ = await WithSample(host);

        var linked = await Ok(await host.As("mei.chen").GetAsync("/api/me"));
        var unlinked = await Ok(await host.As("nobody").GetAsync("/api/me"));

        Assert.Equal("Mei Chen", linked["person"]!["displayName"]!.GetValue<string>());
        Assert.Equal("full", linked["person"]!["visibility"]!.GetValue<string>());
        Assert.False(linked["hrRights"]!.GetValue<bool>());
        Assert.Null(unlinked["person"]);
        Assert.Equal("nobody", unlinked["subject"]!.GetValue<string>());
    }

    [Fact]
    public async Task Requests_are_submitted_by_anyone_and_approved_or_declined_by_HR_with_duplicate_warnings()
    {
        using var host = new PeopleHost();
        using var _ = await WithSample(host);
        using var hr = host.As("grace.okafor");
        using var mei = host.As("mei.chen");

        var request = await Created(await mei.PostAsJsonAsync("/api/requests", new { legalGivenNames = "Nina", familyName = "Nowak", employmentType = "employee", start = Today.AddDays(30), note = "Finance graduate" }));
        Assert.Equal("pending", request["state"]!.GetValue<string>());
        Assert.Single((await Ok(await mei.GetAsync("/api/requests")))["items"]!.AsArray());
        Assert.Empty((await Ok(await host.As("jack.wilson").GetAsync("/api/requests")))["items"]!.AsArray());
        await AssertProblem(await mei.PostAsJsonAsync($"/api/requests/{Id(request)}/approve", new { @as = "new" }), HttpStatusCode.Forbidden, "forbidden");

        var queue = (await Ok(await hr.GetAsync("/api/requests")))["items"]!.AsArray();
        var returning = queue.Single(r => r!["submitted"]!["details"]!["familyName"]!.GetValue<string>() == "Carter")!;
        var duplicates = (await Ok(await hr.GetAsync($"/api/requests/{Id(returning)}/duplicates")))["items"]!.AsArray();
        var ben = duplicates.Single()!;
        Assert.Equal("Ben Carter", ben["displayName"]!.GetValue<string>());
        var approved = await Ok(await hr.PostAsJsonAsync($"/api/requests/{Id(returning)}/approve", new { @as = "rehire", person = Id(ben), revision = Revision(ben) }));
        Assert.Equal("approved", approved["state"]!.GetValue<string>());
        Assert.Equal(Id(ben), approved["person"]!.GetValue<string>());

        var created = await Ok(await hr.PostAsJsonAsync($"/api/requests/{Id(request)}/approve", new
        {
            @as = "new", corrected = new { legalGivenNames = "Nina", familyName = "Novak", employmentType = "employee", start = Today.AddDays(30) },
        }));
        Assert.Equal("Nowak", created["submitted"]!["details"]!["familyName"]!.GetValue<string>());
        Assert.Equal("Nina Novak", (await Ok(await hr.GetAsync($"/api/people/{created["person"]!.GetValue<string>()}")))["displayName"]!.GetValue<string>());
        await AssertProblem(await hr.PostAsJsonAsync($"/api/requests/{Id(request)}/decline", new { reason = "late" }), HttpStatusCode.Conflict, "request_not_pending");

        var other = await Created(await mei.PostAsJsonAsync("/api/requests", new { legalGivenNames = "Omar", familyName = "Odu", employmentType = "contractor", start = Today }));
        await AssertProblem(await hr.PostAsJsonAsync($"/api/requests/{Id(other)}/decline", new { reason = " " }), HttpStatusCode.BadRequest, "validation_failed");
        var declined = await Ok(await hr.PostAsJsonAsync($"/api/requests/{Id(other)}/decline", new { reason = "Not funded" }));
        Assert.Equal("Not funded", declined["reason"]!.GetValue<string>());
        var withdrawn = await Created(await mei.PostAsJsonAsync("/api/requests", new { legalGivenNames = "Pia", familyName = "Park", employmentType = "employee", start = Today }));
        Assert.Equal("withdrawn", (await Ok(await mei.PostAsync($"/api/requests/{Id(withdrawn)}/withdraw", null)))["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_consumer_that_loads_the_snapshot_then_applies_later_facts_matches_People()
    {
        using var host = new PeopleHost();
        using var hr = await WithSample(host);
        using var grace = host.As("grace.okafor");

        // A consumer bootstraps from the paged snapshot, following facts after the first page's position.
        var replica = new Dictionary<string, JsonObject>();
        var first = await Ok(await hr.GetAsync("/api/snapshot?page=1&size=7"));
        var position = first["position"]!.GetValue<long>();
        for (var page = 1; page <= 5; page++)
        {
            // People changes while the consumer is still paging.
            if (page == 2) await Created(await grace.PostAsJsonAsync("/api/people", NewPerson("Late", "Arrival")));
            foreach (var profile in (await Ok(await hr.GetAsync($"/api/snapshot?page={page}&size=7")))["profiles"]!.AsArray())
                replica[Id(profile!)] = profile!.AsObject();
        }
        var mei = await FindPerson(grace, "Mei Chen");
        await Ok(await grace.PutAsJsonAsync($"/api/people/{Id(mei)}", new { revision = Revision(mei), legalGivenNames = "Mei", familyName = "Chen", preferredName = "May" }));
        var tom = await FindPerson(grace, "Tom Fischer");
        var start = tom["profile"]!["start"]!.GetValue<string>();
        await Ok(await grace.PutAsJsonAsync($"/api/people/{Id(tom)}/periods/{start}", new { revision = Revision(tom), employmentType = "employee", start, end = Today.AddDays(20) }));
        var zara = await FindPerson(grace, "Zara Ahmed");
        await Ok(await grace.PostAsJsonAsync($"/api/people/{Id(zara)}/delete", new { revision = Revision(zara) }));

        foreach (var fact in (await Ok(await hr.GetAsync($"/api/facts?after={position}&limit=500")))["items"]!.AsArray().Where(f => f!["type"]!.GetValue<string>().StartsWith("person.")))
        {
            var data = fact!["data"]!.AsObject();
            if (replica.TryGetValue(Id(data), out var held) && held["version"]!.GetValue<long>() >= data["version"]!.GetValue<long>()) continue;
            data.Remove("lastDay");
            replica[Id(data)] = data;
        }

        var expected = new Dictionary<string, string>();
        for (var page = 1; page <= 5; page++)
            foreach (var profile in (await Ok(await hr.GetAsync($"/api/snapshot?page={page}&size=7")))["profiles"]!.AsArray())
                expected[Id(profile!)] = profile!.ToJsonString();
        Assert.Equal(31, expected.Count);
        Assert.Equal(expected.OrderBy(p => p.Key), replica.ToDictionary(p => p.Key, p => p.Value.ToJsonString()).OrderBy(p => p.Key));
    }

    [Fact]
    public async Task Data_survives_a_restart_and_the_sample_loads_once()
    {
        var path = Path.Combine(Path.GetTempPath(), "myshell-people-tests", Guid.NewGuid().ToString("N"), "people.db");
        try
        {
            using (var host = new PeopleHost(path))
            {
                using var client = host.CreateClient();
                var first = await Ok(await client.PostAsync("/api/sample", null));
                var second = await Ok(await client.PostAsync("/api/sample", null));
                Assert.Equal(30, first["people"]!.GetValue<int>());
                Assert.Equal(30, second["people"]!.GetValue<int>());
                Assert.Equal(first["facts"]!.GetValue<long>(), second["facts"]!.GetValue<long>());
            }
            using (var host = new PeopleHost(path))
                Assert.Equal(29, (await Ok(await host.As("grace.okafor").GetAsync("/api/people")))["total"]!.GetValue<int>());
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public async Task Employee_numbers_follow_the_configured_format()
    {
        using var host = new PeopleHost(settings: new() { ["PEOPLE_EMPLOYEE_NUMBER_PREFIX"] = "NV-", ["PEOPLE_EMPLOYEE_NUMBER_DIGITS"] = "4" });
        using var client = host.CreateClient();

        var ann = await Created(await client.PostAsJsonAsync("/api/people", NewPerson("Ann", "Lee")));

        Assert.Equal("NV-0001", ann["employeeNumber"]!.GetValue<string>());
    }
}
