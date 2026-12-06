using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using MyShell.Runtime;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>RH18: the real host refuses to start without an explicitly configured container connection.</summary>
[Binding, Scope(Tag = "RH18")]
public sealed class ConfigurationSteps(RuntimeWorld world) : IDisposable
{
    private WebApplicationFactory<Program>? _factory;
    private Exception? _startup;

    public void Dispose() => _factory?.Dispose();

    [Given("no container connection is configured")]
    public void GivenNoContainerConnection()
    {
        Assert.Null(new RuntimeOptions().Connection);
        _factory = HostedRuntime.Factory(world, connection: null);
    }

    [When("the runtime starts")]
    public void WhenTheRuntimeStarts() => _startup = Record.Exception(() => _factory!.CreateClient());

    [Then("startup reports a configuration problem")]
    public void ThenStartupReportsAConfigurationProblem()
    {
        var validation = Find(_startup);
        Assert.NotNull(validation);
        Assert.Contains("Shell:Connection is required", validation.Message);
    }

    [Then("no implicit spike connection is used")]
    public void ThenNoImplicitConnectionIsUsed()
    {
        // Nothing reached the container runtime, and no default names a connection.
        Assert.Empty(world.Effects.Entries);
        Assert.Equal((0, 0), (world.Containers.Loads, world.Containers.Starts));
        Assert.DoesNotContain("myshell-spike", _startup!.ToString());
    }

    private static OptionsValidationException? Find(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            if (error is OptionsValidationException validation) return validation;
            if (error is AggregateException aggregate) return aggregate.InnerExceptions.Select(Find).FirstOrDefault(found => found is not null);
        }
        return null;
    }
}
