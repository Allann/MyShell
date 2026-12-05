using Event.Widget.Contracts;
using Grpc.Net.Client;

using var channel = GrpcChannel.ForAddress(args[0]);
var client = new WidgetCommands.WidgetCommandsClient(channel);
var reply = await client.AddLocationAsync(new() { Id = "container-call", Name = "London" }, deadline: DateTime.UtcNow.AddSeconds(5));
Console.WriteLine(reply.Id + " " + reply.Protocol);
