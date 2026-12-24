using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.Leave;
using MyShell.Tests;
using Xunit;

namespace Leave.Tests;

/// <summary>Authentication AC-20: the links HR confirms in People reach Leave through People's snapshot and events.</summary>
public sealed class LoginTests : IDisposable
{
    private readonly LeaveHost host = new();
    private readonly WebApplicationFactory<Program> platform;
    private readonly EventConsumer people;

    public LoginTests()
    {
        platform = host.InThePlatform("installing-administrator");
        people = platform.Services.GetRequiredService<LeaveEvents>().People;
    }

    public void Dispose()
    {
        platform.Dispose();
        host.Dispose();
    }

    private static CloudEvent Event(long sequence, string type, string subject, Guid person) =>
        new(Guid.CreateVersion7(), "people", type, DateTimeOffset.UtcNow, sequence, JsonSerializer.SerializeToElement(new { subject, person }));

    private static byte[] Page(params (string Subject, Guid Person)[] logins) =>
        JsonSerializer.SerializeToUtf8Bytes(new { profiles = Array.Empty<object>(), logins = logins.Select(l => new { subject = l.Subject, person = l.Person }), position = 5, page = 1, size = 100, total = 0 });

    private async Task<string?> PersonOfAsync(string subject)
    {
        using var client = platform.SignedIn(subject);
        return (await client.GetFromJsonAsync<JsonObject>("/api/me"))!["person"]?["id"]?.GetValue<string>();
    }

    [Fact]
    public async Task Links_come_from_every_page_of_Peoples_snapshot_then_from_its_events()
    {
        Guid ann = Guid.CreateVersion7(), bo = Guid.CreateVersion7();
        await people.ApplySnapshotAsync([Page(("account-1", ann)), Page(("account-2", bo))], CancellationToken.None);
        Assert.Equal((ann.ToString(), bo.ToString()), (await PersonOfAsync("account-1"), await PersonOfAsync("account-2")));

        Assert.True(await people.ApplyAsync(Event(6, "login.unlinked", "account-1", ann), CancellationToken.None));
        Assert.True(await people.ApplyAsync(Event(7, "login.linked", "account-3", ann), CancellationToken.None));
        Assert.True(await people.ApplyAsync(Event(8, "login.renamed", "account-2", bo), CancellationToken.None));

        Assert.Equal((null, bo.ToString(), ann.ToString()), (await PersonOfAsync("account-1"), await PersonOfAsync("account-2"), await PersonOfAsync("account-3")));
    }

    [Fact]
    public async Task Someone_unlinked_is_told_so()
    {
        using var client = platform.SignedIn("account-1");

        var mine = (await client.GetFromJsonAsync<JsonObject>("/api/my-leave"))!;

        Assert.False(mine["linked"]!.GetValue<bool>());
        Assert.Equal("Your login isn't linked to a person", mine["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_sample_needs_an_hr_administrator()
    {
        using var signedIn = platform.SignedIn("account-1", platformAdministrator: true);
        using var administrator = platform.SignedIn("installing-administrator", platformAdministrator: true);

        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.PostAsync("/api/sample", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await administrator.PostAsync("/api/sample", null)).StatusCode);
    }
}
