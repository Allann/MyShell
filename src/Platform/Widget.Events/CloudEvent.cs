using System.Globalization;
using System.Text.Json;

namespace MyShell.EventDelivery;

/// <summary>
/// An event as it travels between widgets: a CloudEvents 1.0 envelope in structured JSON mode. <c>source</c> is the
/// publishing widget's id and <c>sequence</c>, an extension attribute, is its outbox position.
/// <c>origin</c>, another, names the database it was published from, so a consumer can tell a reset publisher's restarted
/// positions from the old ones; envelopes from before origins existed have none.
/// </summary>
public sealed record CloudEvent(Guid Id, string Source, string Type, DateTimeOffset Time, long Sequence, JsonElement Data, Guid? Origin = null)
{
    public const string ContentType = "application/cloudevents+json";

    public static byte[] Serialize(OutboxEvent outbox, string source, Guid? origin = null)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("specversion", "1.0");
            writer.WriteString("id", outbox.Id.ToString());
            writer.WriteString("source", source);
            writer.WriteString("type", outbox.Type);
            writer.WriteString("time", outbox.Time.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("datacontenttype", "application/json");
            writer.WriteNumber("sequence", outbox.Position);
            if (origin is { } published) writer.WriteString("origin", published.ToString());
            writer.WritePropertyName("data");
            writer.WriteRawValue(outbox.Data);
            writer.WriteEndObject();
        }
        return buffer.ToArray();
    }

    /// <summary>Reads an envelope; throws <see cref="FormatException"/> for anything that is not one.</summary>
    public static CloudEvent Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.GetProperty("specversion").GetString() != "1.0") throw new FormatException("Unsupported CloudEvents version");
            return new(Guid.Parse(root.GetProperty("id").GetString()!), root.GetProperty("source").GetString()!, root.GetProperty("type").GetString()!,
                DateTimeOffset.Parse(root.GetProperty("time").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                root.GetProperty("sequence").GetInt64(), root.GetProperty("data").Clone(),
                root.TryGetProperty("origin", out var origin) ? Guid.Parse(origin.GetString()!) : null);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentNullException or FormatException)
        {
            throw new FormatException("The message is not a CloudEvents envelope", error);
        }
    }
}
