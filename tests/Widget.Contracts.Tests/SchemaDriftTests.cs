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
    };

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

    [Theory, MemberData(nameof(Records))]
    public void EveryPropertyIsRequiredAndNoOthersAreAllowed(string definition, Type _)
    {
        var declared = Definition(definition);
        Assert.Equal(declared["properties"]!.AsObject().Select(p => p.Key).Order(), declared["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
        Assert.False(declared["additionalProperties"]!.GetValue<bool>());
    }

    [Fact]
    public void ValidationRulesAreTheSchemaRules()
    {
        Assert.Equal(WidgetContractValidation.IdPatternText, Definition("Id")["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.OriginRelativePatternText, Definition("OriginRelativePath")["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.Sha256PatternText, Definition("WidgetRelease")["properties"]!["sha256"]!["pattern"]!.GetValue<string>());
        Assert.Equal(WidgetContractValidation.CurrentVersion, Definition("ContractVersion")["const"]!.GetValue<int>());
        var port = Definition("WidgetHosting")["properties"]!["containerPort"]!;
        Assert.Equal((WidgetContractValidation.MinimumPort, WidgetContractValidation.MaximumPort), (port["minimum"]!.GetValue<int>(), port["maximum"]!.GetValue<int>()));
        Assert.Equal(WidgetContractValidation.Methods.Order(),
            Definition("WidgetCapability")["properties"]!["method"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
    }

    [Fact]
    public void TheSchemaDescribesARelease() =>
        Assert.Equal("#/$defs/WidgetRelease", Schema["$ref"]!.GetValue<string>());
}
