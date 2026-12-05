using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Release.Agent;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class ReleaseTests(StackEnvironment environment) : IClassFixture<StackEnvironment>
{
    [Fact]
    public async Task CompleteReleaseIsInstalledFromFolderWithoutUserAction()
    {
        var directory = Path.Combine(StackEnvironment.Root, "artifacts", environment.Prefix);
        var approved = Path.Combine(directory, "approved");
        Directory.CreateDirectory(approved);
        using var factory = new WebApplicationFactory<Release.Agent.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ApprovedFolder", approved).UseSetting("CacheFolder", Path.Combine(directory, "cache"))
            .UseSetting("Prefix", environment.Prefix).UseSetting("AllowedWidgets", "calendar;peer"));
        using var http = factory.CreateClient();
        // A partial archive without the completion marker must stay invisible.
        var partial = Path.Combine(approved, "partial");
        Directory.CreateDirectory(partial);
        await File.WriteAllTextAsync(Path.Combine(partial, "image.tar"), "incomplete");
        await Task.Delay(750);
        Assert.Empty((await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!);
        var malformed = Path.Combine(approved, "malformed");
        Directory.CreateDirectory(malformed);
        await File.WriteAllTextAsync(Path.Combine(malformed, "release.json"), "{\"Id\":\"calendar\"}");
        await Task.Delay(750);
        await File.WriteAllTextAsync(Path.Combine(partial, "release.json"),
            JsonSerializer.Serialize(new ReleaseDescriptor("calendar", "invalid", environment.Image, new string('0', 64))));
        await Task.Delay(750);
        Assert.Empty((await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!);
        var release = Path.Combine(approved, "calendar-1");
        Directory.CreateDirectory(release);
        var archive = Path.Combine(release, "image.tar");
        await environment.Run("save", "--output", archive, environment.Image);
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(archive)));
        await environment.Run("rmi", environment.Image);
        await File.WriteAllTextAsync(Path.Combine(release, "release.json"),
            JsonSerializer.Serialize(new ReleaseDescriptor("calendar", "1", environment.Image, hash)));
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Length == 1);
        var installed = Assert.Single((await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!);
        using var widget = new HttpClient();
        Assert.Equal("ready", await widget.GetStringAsync(installed.Address + "/health"));
        Assert.True(File.Exists(Path.Combine(directory, "cache/calendar-1/image.tar")));
        (await widget.PostAsync(installed.Address + "/locations/preserved", new StringContent("Brisbane"))).EnsureSuccessStatusCode();

        await Publish(approved, "peer", "1", environment.Image);
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Length == 2);
        var peer = (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Single(item => item.Id == "peer");
        var replacementImage = "localhost/" + environment.Prefix + ":replacement";
        await environment.Run("build", "--tag", replacementImage, "--label", "myshell.release=2",
            "--file", Path.Combine(StackEnvironment.Root, "spikes/Event.Widget/Containerfile"), StackEnvironment.Root);
        await Publish(approved, "calendar", "2", replacementImage);
        await StackEnvironment.Until(async () =>
        {
            Assert.Equal("ready", await widget.GetStringAsync(peer.Address + "/health"));
            return (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Single(item => item.Id == "calendar").Version == "2";
        });
        var updated = (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Single(item => item.Id == "calendar");
        Assert.Equal(1, (await widget.GetFromJsonAsync<Event.Widget.WidgetState>(updated.Address + "/state"))!.Locations);
        Assert.NotEqual(installed.Container, updated.Container);
        Assert.Equal(replacementImage, (await environment.Run("inspect", "--format", "{{.ImageName}}", updated.Container)).Trim());
        await Task.Delay(3000);
        Assert.Empty((await http.GetFromJsonAsync<Dictionary<string, string>>("/errors"))!);
        Assert.Equal("false", (await environment.Run("inspect", "--format", "{{.State.Running}}", installed.Container)).Trim());

        var brokenImage = "localhost/" + environment.Prefix + ":broken";
        await environment.Run("build", "--tag", brokenImage, "--build-arg", "HttpPort=9090",
            "--file", Path.Combine(StackEnvironment.Root, "spikes/Event.Widget/Containerfile"), StackEnvironment.Root);
        Assert.Contains("ASPNETCORE_URLS=http://+:9090", await environment.Run("inspect", "--format", "{{json .Config.Env}}", brokenImage));
        await Publish(approved, "calendar", "3", brokenImage);
        await StackEnvironment.Until(async () =>
        {
            Assert.Equal("ready", await widget.GetStringAsync(peer.Address + "/health"));
            var errors = await http.GetFromJsonAsync<Dictionary<string, string>>("/errors");
            return errors!.TryGetValue("calendar", out var error) && error.Contains("failed readiness", StringComparison.Ordinal);
        });
        await StackEnvironment.Until(async () =>
        {
            try { return await widget.GetStringAsync(updated.Address + "/health") == "ready"; }
            catch (HttpRequestException) { return false; }
        });
        Assert.Equal("2", (await http.GetFromJsonAsync<InstalledRelease[]>("/installed"))!.Single(item => item.Id == "calendar").Version);
        Assert.Equal(1, (await widget.GetFromJsonAsync<Event.Widget.WidgetState>(updated.Address + "/state"))!.Locations);
        Assert.Equal("false", (await environment.Run("inspect", "--format", "{{.State.Running}}", installed.Container)).Trim());
    }

    private async Task Publish(string approved, string id, string version, string image)
    {
        var folder = Path.Combine(approved, id + "-" + version);
        Directory.CreateDirectory(folder);
        var archive = Path.Combine(folder, "image.tar");
        await environment.Run("save", "--output", archive, image);
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(archive)));
        await File.WriteAllTextAsync(Path.Combine(folder, "release.json"),
            JsonSerializer.Serialize(new ReleaseDescriptor(id, version, image, hash)));
    }
}
