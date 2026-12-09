using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

/// <summary>The committed JSON Schema is the source of the contract. These tests fail when the C# records or validation rules drift from it.</summary>
public class SchemaDriftTests
{
    private static readonly JsonObject Schema =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "widget-contract.schema.json")))!.AsObject();

    // The contract's own serializer settings, with an explicit resolver so the exporter does not depend on test order.
    private static readonly JsonSerializerOptions ExportOptions = new(WidgetContractJson.Options) { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() };

    private static JsonObject Definition(string name) => Schema["$defs"]![name]!.AsObject();

    private static JsonObject Resolve(JsonNode node) =>
        node["$ref"]?.GetValue<string>() is { } reference ? Definition(reference["#/$defs/".Length..]) : node.AsObject();

    public static TheoryData<string, Type> Records => new()
    {
        { "WidgetRelease", typeof(WidgetRelease) }, { "WidgetManifest", typeof(WidgetManifest) }, { "WidgetHosting", typeof(WidgetHosting) },
        { "WidgetView", typeof(WidgetView) }, { "WidgetCommand", typeof(WidgetCommand) }, { "WidgetCapability", typeof(WidgetCapability) },
        { "RuntimeSnapshot", typeof(RuntimeSnapshot) }, { "Interaction", typeof(Interaction) }, { "ObservedEvent", typeof(ObservedEvent) },
        { "WidgetEvents", typeof(WidgetEvents) }, { "EventSubscription", typeof(EventSubscription) },
    };

    private static IEnumerable<string> StatusBranches() =>
        Definition("WidgetStatus")["oneOf"]!.AsArray().Select(branch => branch!["$ref"]!.GetValue<string>()["#/$defs/".Length..]);

    private static IEnumerable<string> Kinds(JsonNode rule) =>
        rule["oneOf"] is JsonArray options ? options.SelectMany(option => Kinds(option!))
        : rule["$ref"] is not null ? Kinds(Resolve(rule))
        : rule["const"] is not null ? ["string"]
        : rule["type"] is JsonArray many ? many.Select(n => n!.GetValue<string>()) : [rule["type"]!.GetValue<string>()];

    [Fact]
    public void EveryWidgetStatusBranchDescribesTheStatusRecordAndOneLifecycleState()
    {
        var exported = JsonSchemaExporter.GetJsonSchemaAsNode(ExportOptions, typeof(WidgetStatus))["properties"]!.AsObject();
        var states = new List<string>();
        foreach (var name in StatusBranches())
        {
            var branch = Definition(name);
            Assert.Equal(exported.Select(p => p.Key).Order(), branch["properties"]!.AsObject().Select(p => p.Key).Order());
            Assert.Equal(exported.Select(p => p.Key).Order(), branch["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
            Assert.False(branch["additionalProperties"]!.GetValue<bool>());
            foreach (var (property, rule) in branch["properties"]!.AsObject())
            {
                var allowed = Kinds(exported[property]!).Where(kind => kind != "null").Append("null").ToHashSet();
                Assert.True(Kinds(rule!).All(kind => allowed.Contains(kind) || (kind == "object" && allowed.Contains("object"))), $"{name}.{property} allows a kind the record cannot hold.");
            }
            states.Add(branch["properties"]!["state"]!["const"]!.GetValue<string>());
        }
        Assert.Equal(["failed", "importing", "ready", "removed", "removing", "starting", "unavailable"], states.Order());
    }

    private static string KindOf(JsonNode exported)
    {
        var type = exported["type"];
        var names = type is JsonArray array ? array.Select(n => n!.GetValue<string>()) : [type!.GetValue<string>()];
        return names.Single(name => name != "null");
    }

    private static string KindOfSchema(JsonObject property) =>
        property["type"]?.GetValue<string>() ?? (property.ContainsKey("enum") ? "string" : throw new InvalidOperationException("untyped"));

    [Theory, MemberData(nameof(Records))]
    public void EveryRecordPropertyAndItsJsonKindMatchTheSchema(string definition, Type record)
    {
        var exported = JsonSchemaExporter.GetJsonSchemaAsNode(ExportOptions, record)["properties"]!.AsObject();
        var declared = Definition(definition)["properties"]!.AsObject();
        Assert.Equal(declared.Select(p => p.Key).Order(), exported.Select(p => p.Key).Order());
        foreach (var (name, property) in declared)
            Assert.True(KindOfSchema(Resolve(property!)) == KindOf(exported[name]!), $"{definition}.{name} differs in JSON kind.");
    }

    /// <summary>A property may be optional only if the schema gives it a default and the record's constructor has the same default, so older documents still mean the same thing.</summary>
    [Theory, MemberData(nameof(Records))]
    public void EveryPropertyIsRequiredUnlessBothSidesDefaultItAndNoOthersAreAllowed(string definition, Type record)
    {
        var declared = Definition(definition);
        var properties = declared["properties"]!.AsObject();
        // ContainsKey, not a null check: "default": null (an absent optional section) is still a declared default.
        var optional = properties.Where(p => p.Value!.AsObject().ContainsKey("default")).Select(p => p.Key).ToArray();
        Assert.Equal(properties.Select(p => p.Key).Except(optional).Order(), declared["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
        Assert.False(declared["additionalProperties"]!.GetValue<bool>());
        var parameters = record.GetConstructors().Single().GetParameters();
        foreach (var name in optional)
        {
            var parameter = parameters.Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            Assert.True(parameter.HasDefaultValue, $"{definition}.{name} is optional in the schema but required by the record.");
            Assert.Equal(properties[name]!["default"]?.ToJsonString() ?? "null", JsonSerializer.Serialize(parameter.DefaultValue, WidgetContractJson.Options));
        }
    }

    [Fact]
    public void ADeveloperOnlyCommandRoundTripsAndOrdinaryCommandsKeepTheirOriginalShape()
    {
        var command = JsonSerializer.Deserialize<WidgetCommand>("""{"id":"load-samples","title":"Load samples","developerOnly":true}""", WidgetContractJson.Options)!;
        Assert.Equal("""{"id":"load-samples","title":"Load samples","developerOnly":true}""", JsonSerializer.Serialize(command, WidgetContractJson.Options));
        var ordinary = JsonSerializer.Deserialize<WidgetCommand>("""{"id":"clear","title":"Clear"}""", WidgetContractJson.Options)!;
        Assert.Equal("""{"id":"clear","title":"Clear"}""", JsonSerializer.Serialize(ordinary, WidgetContractJson.Options));
    }

    [Fact]
    public void ValidationRulesAreTheSchemaRules()
    {
        Assert.Equal(WidgetContractValidation.IdPatternText, Definition("Id")["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.OriginRelativePatternText, Definition("OriginRelativePath")["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.Sha256PatternText, Definition("WidgetRelease")["properties"]!["sha256"]!["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.SupportedVersions.Order(), Definition("ContractVersion")["enum"]!.AsArray().Select(n => n!.GetValue<int>()).Order());
        Assert.Equal(WidgetContractValidation.EventTypePatternText, Definition("EventType")["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.EventTypeFilterPatternText, Definition("EventTypeFilter")["pattern"]!.GetValue<string>());
        var port = Definition("WidgetHosting")["properties"]!["containerPort"]!;
        Assert.Equal((WidgetContractValidation.MinimumPort, WidgetContractValidation.MaximumPort), (port["minimum"]!.GetValue<int>(), port["maximum"]!.GetValue<int>()));
        Assert.Equal(WidgetContractValidation.Methods.Order(),
            Definition("WidgetCapability")["properties"]!["method"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
    }

    [Fact]
    public void TheSchemaDescribesARelease() =>
        Assert.Equal("#/$defs/WidgetRelease", Schema["$ref"]!.GetValue<string>());
}
