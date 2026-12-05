using System.Globalization;
using System.Text.RegularExpressions;
namespace MyShell.CalculatorDomain;

public sealed record Operand
{
    private Operand(decimal value) => Value = value;
    public decimal Value { get; }
    public static Operand? Parse(string? text) => text is not null && Regex.IsMatch(text, @"^-?\d+(\.\d+)?$", RegexOptions.CultureInvariant) && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? new(value) : null;
}
public sealed record ArithmeticOperation
{
    private ArithmeticOperation(string symbol) => Symbol = symbol;
    public string Symbol { get; }
    public static ArithmeticOperation? Parse(string? symbol) => symbol is "+" or "-" or "*" or "/" ? new(symbol) : null;
}
public abstract record EvaluationResult;
public sealed record Evaluated(decimal Value) : EvaluationResult
{
    public string Text => Value.ToString("G29", CultureInfo.InvariantCulture);
}
public abstract record EvaluationError(string Code, string Message) : EvaluationResult;
public sealed record InvalidOperand() : EvaluationError("invalid_operand", "Enter a valid invariant decimal operand");
public sealed record InvalidOperator() : EvaluationError("invalid_operator", "Choose a supported operator");
public sealed record DivisionByZero() : EvaluationError("divide_by_zero", "Cannot divide by zero");
public sealed record NumericOverflow() : EvaluationError("overflow", "Result exceeds decimal range");
public static class Evaluation
{
    public static EvaluationResult Evaluate(string? left, string? operation, string? right)
    {
        var first = Operand.Parse(left);
        var second = Operand.Parse(right);
        if (first is null || second is null) return new InvalidOperand();
        var arithmetic = ArithmeticOperation.Parse(operation);
        return arithmetic is null ? new InvalidOperator() : Evaluate(first, arithmetic, second);
    }
    public static EvaluationResult Evaluate(Operand left, ArithmeticOperation operation, Operand right)
    {
        if (operation.Symbol == "/" && right.Value == 0) return new DivisionByZero();
        try
        {
            return new Evaluated(operation.Symbol switch
            {
                "+" => left.Value + right.Value,
                "-" => left.Value - right.Value,
                "*" => left.Value * right.Value,
                _ => left.Value / right.Value
            });
        }
        catch (OverflowException) { return new NumericOverflow(); }
    }
}
