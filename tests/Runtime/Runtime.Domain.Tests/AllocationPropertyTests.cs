using CsCheck;
using MyShell.Runtime.Domain;
using Xunit;

namespace Runtime.Domain.Tests;

/// <summary>Allocation invariants over arbitrary randomness, shell origins and prefixes.</summary>
public class AllocationPropertyTests
{
    private static readonly Gen<byte[]> Bytes = Gen.Byte.Array[8];
    private static readonly Gen<string> Prefix = Gen.Select(Gen.Char["abcdefghijklmnopqrstuvwxyz"], Gen.String[Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789-"], 0, 63])
        .Select((first, rest) => first + rest);
    private static readonly Gen<Uri> ShellOrigin = Gen.Select(
            Gen.OneOf(Gen.Const("http"), Gen.Const("https")), Gen.OneOf(Gen.Const("shell"), Gen.Const("app"), Gen.Const("x")), Gen.OneOf(Gen.Const("dev.localhost"), Gen.Const("example.test"), Gen.Const("a.b.c.test")),
            Gen.OneOf(Gen.Const(-1), Gen.Int[1, 65535]))
        .Select((scheme, label, domain, port) => new UriBuilder(scheme, label + "." + domain, port).Uri);

    [Fact]
    public void EveryRandomIdIsValidAndDeterminedByItsBytesAlone() => Bytes.Sample(bytes =>
    {
        var id = InstallationId.New(() => bytes);
        Assert.True(InstallationId.IsValid(id.Value), id.Value);
        Assert.Equal(bytes, Convert.FromHexString(id.Value[1..]));
    });

    [Fact]
    public void DistinctRandomnessNeverSharesAnyAllocatedName() =>
        Gen.Select(Bytes, Bytes, ShellOrigin, Prefix).Where((a, b, _, _) => !a.AsSpan().SequenceEqual(b)).Sample((a, b, shell, prefix) =>
        {
            var settings = new AllocationSettings(shell, prefix);
            var (first, second) = (InstallationId.New(() => a), InstallationId.New(() => b));
            Assert.NotEqual(settings.Origin(first), settings.Origin(second));
            Assert.NotEqual(settings.Container(first), settings.Container(second));
            Assert.NotEqual(settings.OwnedImage(first), settings.OwnedImage(second));
        });

    [Fact]
    public void AnOriginIsTheIdAsOneLabelUnderTheShellParentDomainKeepingSchemeAndPort() =>
        Gen.Select(Bytes, ShellOrigin, Prefix).Sample((bytes, shell, prefix) =>
        {
            var id = InstallationId.New(() => bytes);
            var origin = new Uri(new AllocationSettings(shell, prefix).Origin(id));
            Assert.Equal((shell.Scheme, shell.Port), (origin.Scheme, origin.Port));
            Assert.Equal(id.Value + "." + shell.Host[(shell.Host.IndexOf('.') + 1)..], origin.Host);
            Assert.Equal(origin.GetLeftPart(UriPartial.Authority), new AllocationSettings(shell, prefix).Origin(id));
        });

    [Fact]
    public void OwnedNamesAreThePrefixAndIdOnly() => Gen.Select(Bytes, Prefix).Sample((bytes, prefix) =>
    {
        var settings = new AllocationSettings(new Uri("https://shell.dev.localhost:7443"), prefix);
        var id = InstallationId.New(() => bytes);
        Assert.Equal(prefix + "-" + id.Value, settings.Container(id));
        Assert.Equal("localhost/" + settings.Container(id) + ":installed", settings.OwnedImage(id));
    });
}
