using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>
/// RH13: capability invocation through the runtime's relay to a real HTTP backend. Each action is dispatched at most
/// once: never queued while unavailable, never sent after cancellation, never repeated when its outcome is lost.
/// </summary>
[Binding, Scope(Tag = "RH13")]
public sealed class CapabilityInvocationSteps(RuntimeWorld world)
{
    private const string Widget = "calculator", Capability = RuntimeWorld.Capability;
    private static readonly IServiceProvider Services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private WidgetBackend? _backend;
    private CancellationTokenSource _caller = new();
    private Task<int>? _invocation;
    private int _status;

    [AfterScenario]
    public async Task StopBackend()
    {
        _caller.Dispose();
        if (_backend is not null) await _backend.DisposeAsync();
    }


    private IEnumerable<Interaction> Logs => world.Registry.Read().Logs;
    private SimulatedContainers.Container Container => world.Containers.Containers.Single(c => c.Image.Contains(world.Allocation.ResourcePrefix, StringComparison.Ordinal));

    private async Task ReadyWidgetWithCapability()
    {
        _backend = await WidgetBackend.Start();
        await world.PublishWithBackend(Widget, _backend);
        await world.Start();
        await world.Until(Widget, "ready");
    }

    /// <summary>Invokes the capability as the runtime's HTTP endpoint does and returns the status the caller receives.</summary>
    private async Task<int> Invoke(CancellationToken token)
    {
        var context = new DefaultHttpContext { RequestServices = Services };
        context.Features.Set(MyShell.Runtime.Viewer.LocalOwner);
        context.Request.Method = "POST";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"expression":"1+2"}"""));
        context.Response.Body = new MemoryStream();
        var result = await world.Endpoints!.InvokeCapability(Widget, Capability, context.Request, token);
        await result.ExecuteAsync(context);
        return context.Response.StatusCode;
    }

    private static async Task Eventually(Func<bool> condition, string because)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), because);
    }

    // ---- unavailable ----

    [Given("an unavailable installed widget declaring a domain capability")]
    public async Task GivenAnUnavailableWidgetWithACapability()
    {
        await ReadyWidgetWithCapability();
        Container.Responsive = false;
        await world.Rescan();
        Assert.Equal("unavailable", world.Status(Widget)!.State);
    }

    [When("an authorized caller invokes that capability")]
    public async Task WhenACallerInvokes() => _status = await Invoke(CancellationToken.None);

    [Then("the caller receives an unavailable problem")]
    public void ThenTheCallerReceivesUnavailable() => Assert.Equal(StatusCodes.Status409Conflict, _status);

    [Then("no request is dispatched to the widget")]
    public void ThenNoRequestIsDispatched()
    {
        Assert.Equal(0, _backend!.Actions);
        Assert.DoesNotContain(Logs, log => log.Message.StartsWith("Capability invoked", StringComparison.Ordinal));
    }

    [When("the widget becomes ready again")]
    public async Task WhenTheWidgetBecomesReadyAgain()
    {
        Container.Responsive = true;
        await world.Until(Widget, "ready");
    }

    [Then("the rejected invocation is never queued or retried")]
    public async Task ThenTheRejectedInvocationIsNeverRetried()
    {
        await world.Rescan();
        await world.Rescan();
        await Task.Delay(200);
        ThenNoRequestIsDispatched();
    }

    // ---- cancellation before dispatch ----

    [Given("a ready widget with an observable domain capability")]
    public Task GivenAReadyWidgetWithAnObservableCapability() => ReadyWidgetWithCapability();

    [Given("the invocation is held before dispatch")]
    public async Task GivenTheInvocationIsHeldBeforeDispatch()
    {
        // The relay checks readiness immediately before dispatch; holding that check holds the invocation.
        world.Probe.HealthGate.Hold();
        _invocation = Invoke(_caller.Token);
        await Eventually(() => world.Probe.HealthGate.InFlight == 1, "The invocation never reached its pre-dispatch check.");
    }

    [When("the caller cancels the invocation")]
    public Task WhenTheCallerCancels() => _caller.CancelAsync();

    [When("the held invocation is released")]
    public void WhenTheHeldInvocationIsReleased() => world.Probe.HealthGate.Release();

    [Then("cancellation reaches pending work")]
    public async Task ThenCancellationReachesPendingWork()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _invocation!);
        Assert.Equal(0, world.Probe.HealthGate.InFlight);
    }

    [Then("no request is dispatched, including after two safety rescans")]
    public async Task ThenNoRequestIsDispatchedAfterRescans()
    {
        await world.Rescan();
        await world.Rescan();
        await Task.Delay(200);
        ThenNoRequestIsDispatched();
    }

    // ---- lost outcome ----

    [Given("one invocation has reached the widget but its reply is held")]
    public async Task GivenOneInvocationHasReachedTheWidget()
    {
        _backend!.HoldReplies();
        _invocation = Invoke(_caller.Token);
        await Eventually(() => _backend.Actions == 1, "The invocation never reached the widget.");
    }

    [When("^(the caller cancels|the invocation deadline expires) occurs$")]
    public async Task WhenTheOutcomeIsLost(string interruption)
    {
        if (interruption == "the caller cancels") await _caller.CancelAsync();
        // Otherwise the relay's own deadline expires while the reply is held.
        try { _status = await _invocation!; }
        catch (OperationCanceledException) { _status = 0; }
    }

    [Then("the recorded invocation outcome is unknown rather than unavailable or successful")]
    public void ThenTheRecordedOutcomeIsUnknown()
    {
        Assert.Contains(Logs, log => log.Id == Widget && log.Message.StartsWith("Capability outcome unknown: " + Capability, StringComparison.Ordinal));
        Assert.DoesNotContain(Logs, log => log.Message.StartsWith("Capability completed", StringComparison.Ordinal));
        Assert.NotEqual(StatusCodes.Status409Conflict, _status);
        Assert.NotEqual(StatusCodes.Status200OK, _status);
    }

    [Then("the runtime does not dispatch that invocation again")]
    public async Task ThenItIsNotDispatchedAgain()
    {
        await Task.Delay(200);
        Assert.Equal(1, _backend!.Actions);
        Assert.Single(Logs, log => log.Message == "Capability invoked: " + Capability);
    }

    [Then("the action count remains one after its delayed completion and two safety rescans")]
    public async Task ThenTheActionCountRemainsOne()
    {
        _backend!.ReleaseReplies();
        await world.Rescan();
        await world.Rescan();
        await Task.Delay(200);
        Assert.Equal(1, _backend.Actions);
        Assert.DoesNotContain(Logs, log => log.Message.StartsWith("Capability completed", StringComparison.Ordinal));
    }
}
