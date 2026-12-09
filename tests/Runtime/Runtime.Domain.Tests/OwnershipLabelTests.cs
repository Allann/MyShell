using MyShell.Runtime.Domain;
using Xunit;

namespace Runtime.Domain.Tests;

/// <summary>Ownership is proved by this runtime's label only, never by a container's name.</summary>
public class OwnershipLabelTests
{
    private static readonly RuntimeIdentity Owner = new("r0000000000000001");

    [Fact]
    public void LabelsNameTheOwningRuntimeAndTheInstallation() =>
        Assert.Equal(new Dictionary<string, string> { ["io.myshell.runtime"] = "r0000000000000001", ["io.myshell.installation"] = "i0102030405060708" },
            OwnershipLabels.For(Owner, new InstallationId("i0102030405060708")));

    [Fact]
    public void AContainerLabelledByThisRuntimeIsOwned() =>
        Assert.True(OwnershipLabels.OwnedBy(new("any-name", true, OwnershipLabels.For(Owner, new InstallationId("i0102030405060708"))), Owner));

    [Theory]
    [InlineData("r0000000000000002")]
    [InlineData(null)]
    public void AContainerWithAnotherOrNoRuntimeLabelIsNotOwnedWhateverItsName(string? label)
    {
        var labels = label is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [OwnershipLabels.Runtime] = label };
        Assert.False(OwnershipLabels.OwnedBy(new("myshell-local-i0102030405060708", true, labels), Owner));
    }
}
