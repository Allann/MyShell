using MyShell.Identity;
using MyShell.CalculatorDomain;
namespace MyShell.Calculator;
public static class CalculatorEndpoints
{
    public static IServiceCollection AddCalculator(this IServiceCollection services) => services;
    public static WebApplication MapCalculator(this WebApplication app)
    {
        app.UseWidgetIdentity(CalculatorDefinition.Hosting);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/health", () => Results.Ok());
        app.MapGet("/widget.json", () => Results.Json(CalculatorDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = ValidOrigin(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapPost("/api/evaluate", (EvaluateRequest request) => Evaluation.Evaluate(request.Left, request.Operator, request.Right) switch
        {
            Evaluated result => Results.Ok(new { result = result.Text }),
            EvaluationError error => Results.Problem(statusCode: 400, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code }),
            _ => Results.StatusCode(500)
        });
        return app;
    }
    private static string? ValidOrigin(string? value) => MyShell.WidgetContracts.PresentationOrigin.Normalize(value);
}
public sealed record EvaluateRequest(string? Left, string? Operator, string? Right);
