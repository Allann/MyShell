using System.Text.Json;
using System.Text.Json.Serialization;
using MyShell.OrganisationDomain;

namespace MyShell.OrganisationInfrastructure;

/// <summary>
/// JSON settings for stored documents and published facts: camelCase names, enums as camelCase strings,
/// dates as ISO dates, and value objects as their plain values. Reading re-validates every value object.
/// </summary>
public static class OrganisationJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.Converters.Add(new GuidValue<UnitId>(g => new(g), v => v.Value));
        options.Converters.Add(new GuidValue<PositionId>(g => new(g), v => v.Value));
        options.Converters.Add(new GuidValue<LocationId>(g => new(g), v => v.Value));
        options.Converters.Add(new GuidValue<PlacementId>(g => new(g), v => v.Value));
        options.Converters.Add(new GuidValue<PersonId>(g => new(g), v => v.Value));
        options.Converters.Add(new GuidValue<CalendarId>(g => new(g), v => v.Value));
        options.Converters.Add(new StringValue<Code>(Code.Parse, v => v.Value));
        options.Converters.Add(new StringValue<Name>(Name.Parse, v => v.Value));
        options.Converters.Add(new StringValue<Zone>(Zone.Parse, v => v.Value));
        options.Converters.Add(new StringValue<Designation>(Designation.Parse, v => v.Value));
        options.Converters.Add(new StringValue<LoginSubject>(LoginSubject.Parse, v => v.Value));
        options.Converters.Add(new FteValue());
        options.Converters.Add(new RevisionValue());
        options.MakeReadOnly();
        return options;
    }

    private sealed class GuidValue<T>(Func<Guid, T> create, Func<T, Guid> value) : JsonConverter<T> where T : struct
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => create(reader.GetGuid());
        public override void Write(Utf8JsonWriter writer, T item, JsonSerializerOptions options) => writer.WriteStringValue(value(item));
    }

    private sealed class StringValue<T>(Func<string?, T?> parse, Func<T, string> value) : JsonConverter<T> where T : struct
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            parse(reader.GetString()) ?? throw new JsonException($"Invalid {typeof(T).Name}.");
        public override void Write(Utf8JsonWriter writer, T item, JsonSerializerOptions options) => writer.WriteStringValue(value(item));
    }

    private sealed class RevisionValue : JsonConverter<Revision>
    {
        public override Revision Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Revision.Parse(reader.GetInt64()) ?? throw new JsonException("Invalid revision.");
        public override void Write(Utf8JsonWriter writer, Revision item, JsonSerializerOptions options) => writer.WriteNumberValue(item.Value);
    }

    private sealed class FteValue : JsonConverter<Fte>
    {
        public override Fte Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Fte.Parse(reader.GetDecimal()) ?? throw new JsonException("Invalid FTE.");
        public override void Write(Utf8JsonWriter writer, Fte item, JsonSerializerOptions options) => writer.WriteNumberValue(item.Value);
    }
}
