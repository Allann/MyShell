using MyShell.Runtime.Domain;
using Xunit;

namespace Runtime.Domain.Tests;

public class AllocationTests
{
    private static readonly AllocationSettings Settings = new(new Uri("https://shell.dev.localhost:7443"), "myshell-local");

    [Fact]
    public void InstallationIdsAreOpaqueHostnameSafeAndDistinct()
    {
        var ids = Enumerable.Range(0, 500).Select(_ => InstallationId.New(() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(8))).ToArray();
        Assert.All(ids, id => Assert.Matches("^i[0-9a-f]{16}$", id.Value));
        Assert.Equal(ids.Length, ids.Select(id => id.Value).Distinct().Count());
    }

    [Fact]
    public void AnIdIsDerivedOnlyFromRandomnessNeverFromNames() =>
        Assert.Equal("i0102030405060708", InstallationId.New(() => [1, 2, 3, 4, 5, 6, 7, 8]).Value);

    [Theory]
    [InlineData("i0102030405060708", true)]
    [InlineData("I0102030405060708", false)]
    [InlineData("calculator", false)]
    [InlineData("i01020304050607", false)]
    [InlineData(null, false)]
    public void OnlyWellFormedInstallationIdsAreValid(string? value, bool valid) => Assert.Equal(valid, InstallationId.IsValid(value));

    [Fact]
    public void TheOriginIsTheInstallationHostnameUnderTheShellDomainAndPort() =>
        Assert.Equal("https://i0102030405060708.dev.localhost:7443", Settings.Origin(new("i0102030405060708")));

    [Fact]
    public void AnOriginOnTheDefaultPortHasNoPort() =>
        Assert.Equal("https://i0102030405060708.example.test", (Settings with { ShellOrigin = new("https://shell.example.test") }).Origin(new("i0102030405060708")));

    [Fact]
    public void OwnedResourceNamesUseThePrefixAndInstallationIdOnly()
    {
        var id = new InstallationId("i0102030405060708");
        Assert.Equal("myshell-local-i0102030405060708", Settings.Container(id));
        Assert.Equal("localhost/myshell-local-i0102030405060708:installed", Settings.OwnedImage(id));
    }
}
