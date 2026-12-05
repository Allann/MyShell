using Event.Widget.Contracts;
using Grpc.Core;

namespace Event.Widget;

public sealed class WidgetCommandsService(WidgetStore store) : WidgetCommands.WidgetCommandsBase
{
    public override async Task<CommandResult> AddLocation(AddLocationRequest request, ServerCallContext context)
    {
        try
        {
            await Task.Delay(request.DelayMs, context.CancellationToken);
            context.CancellationToken.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            var status = DateTime.UtcNow >= context.Deadline ? StatusCode.DeadlineExceeded : StatusCode.Cancelled;
            throw new RpcException(new Status(status, "Command cancelled before committing."));
        }
        store.Add(new(request.Id, request.Name));
        return new CommandResult { Id = request.Id, Protocol = context.GetHttpContext().Request.Protocol };
    }
}
