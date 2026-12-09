using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

public sealed class PresentationOriginTests
{
    [Theory]
    [InlineData("http://localhost:5184", "http://localhost:5184")]
    [InlineData("https://shell.example/", "https://shell.example")]
    [InlineData("https://SHELL.example:443", "https://shell.example")]
    [InlineData("https://[::1]:7443/", "https://[::1]:7443")]
    public void AcceptsAndNormalizesAnHttpAuthority(string value, string expected) =>
        Assert.Equal(expected, PresentationOrigin.Normalize(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/relative")]
    [InlineData("ftp://shell.example")]
    [InlineData("https://shell.example/path")]
    [InlineData("https://shell.example/?query=1")]
    [InlineData("https://shell.example/#fragment")]
    [InlineData("https://user:password@shell.example/")]
    public void RejectsValuesThatAreNotPlainHttpOrigins(string? value) =>
        Assert.Null(PresentationOrigin.Normalize(value));
}
