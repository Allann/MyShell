using MyShell.WidgetContracts;
namespace MyShell.Calculator;
public static class CalculatorDefinition
{
    public static WidgetManifest Manifest { get; } = new(1, "calculator", "Calculator", "1.0.0",
        new(8080, "/health", "/widget.json"),
        Array.AsReadOnly(new[] { new WidgetView("main", "Calculator", "/", Array.AsReadOnly(new[] { new WidgetCommand("clear", "Clear calculator") })) }),
        Array.AsReadOnly(new[] { new WidgetCapability("evaluate", "Evaluate", "POST", "/api/evaluate") }));
}
