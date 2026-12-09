using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using Xunit;

namespace Widget.Events.Tests;

public sealed class OutboxTests : IDisposable
{
    private readonly string _path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "myshell-events-tests", Guid.NewGuid().ToString("N"), "widget.db");
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private async Task<SqliteConnection> Open()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        var connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        await connection.OpenAsync();
        await SqliteOutbox.EnsureAsync(connection, null);
        return connection;
    }

    private static async Task<long> Append(SqliteConnection connection, string type, string data = "{}")
    {
        using var transaction = connection.BeginTransaction();
        var position = await SqliteOutbox.AppendAsync(connection, transaction, type, data, Now);
        await transaction.CommitAsync();
        return position;
    }

    [Fact]
    public async Task Events_are_appended_in_order_with_increasing_positions_and_unique_version_7_ids()
    {
        await using var connection = await Open();

        var first = await Append(connection, "calendar.created", """{"name":"A"}""");
        var second = await Append(connection, "calendar.changed", """{"name":"B"}""");

        Assert.True(second > first);
        var pending = await SqliteOutbox.PendingAsync(connection, 10);
        Assert.Equal(["calendar.created", "calendar.changed"], pending.Select(e => e.Type));
        Assert.Equal([first, second], pending.Select(e => e.Position));
        Assert.Equal("""{"name":"A"}""", pending[0].Data);
        Assert.Equal(Now, pending[0].Time);
        Assert.All(pending, e => Assert.Equal(7, e.Id.Version));
        Assert.NotEqual(pending[0].Id, pending[1].Id);
    }

    [Fact]
    public async Task An_event_appended_in_a_rolled_back_transaction_is_never_published()
    {
        await using var connection = await Open();
        using (var transaction = connection.BeginTransaction())
        {
            await SqliteOutbox.AppendAsync(connection, transaction, "calendar.created", "{}", Now);
            await transaction.RollbackAsync();
        }

        Assert.Empty(await SqliteOutbox.PendingAsync(connection, 10));
        Assert.Equal(0, await SqliteOutbox.PositionAsync(connection, null));
    }

    [Fact]
    public async Task Sent_events_leave_the_pending_list_but_the_position_still_counts_them()
    {
        await using var connection = await Open();
        var first = await Append(connection, "calendar.created");
        var second = await Append(connection, "calendar.retired");

        await SqliteOutbox.MarkSentAsync(connection, first);

        Assert.Equal([second], (await SqliteOutbox.PendingAsync(connection, 10)).Select(e => e.Position));
        Assert.Equal(second, await SqliteOutbox.PositionAsync(connection, null));
    }

    [Fact]
    public async Task Pending_events_are_read_in_batches_from_the_oldest()
    {
        await using var connection = await Open();
        for (var i = 0; i < 5; i++) await Append(connection, "calendar.changed");

        var batch = await SqliteOutbox.PendingAsync(connection, 2);

        var all = await SqliteOutbox.PendingAsync(connection, 5);
        Assert.Equal(5, all.Count);
        Assert.Equal(all.Take(2).Select(e => e.Position), batch.Select(e => e.Position));
    }

    [Fact]
    public async Task Ensuring_the_outbox_twice_keeps_its_events_and_positions_are_never_reused()
    {
        await using var connection = await Open();
        var first = await Append(connection, "calendar.created");
        await SqliteOutbox.MarkSentAsync(connection, first);
        await using (var command = connection.CreateCommand()) { command.CommandText = "DELETE FROM event_outbox"; await command.ExecuteNonQueryAsync(); }

        await SqliteOutbox.EnsureAsync(connection, null);
        var second = await Append(connection, "calendar.changed");

        Assert.True(second > first);
    }

    public void Dispose()
    {
        var folder = System.IO.Path.GetDirectoryName(_path)!;
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}
