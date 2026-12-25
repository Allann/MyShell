using MyShell.LeaveDomain;

namespace MyShell.Leave;

// Transport documents are deliberately permissive; Input is the single conversion into domain values.
internal sealed record RequestInput(string? Type, DateOnly? From, DateOnly? To, decimal? PartDayHours);
internal sealed record RevisionInput(long? Revision);
internal sealed record DeclineInput(long? Revision, string? Reason);
internal sealed record LeaveTypeInput(long? Revision, string? Name, decimal? AnnualRateAtFullTime, decimal? NegativeLimit, bool? RequiresApproval, bool? IsActive);
internal sealed record BalanceInput(string? Type, DateOnly? Date, decimal? Hours, string? Reason);
internal sealed record OpeningInput(string? Type, decimal? Hours);
internal sealed record HoursInput(DateOnly? Effective, decimal? Hours);

/// <summary>Converts permissive transport documents into domain values; null means the input is invalid.</summary>
internal static class Input
{
    public static Revision? Revision(long? value) => value is { } v ? LeaveDomain.Revision.Parse(v) : null;

    public static (LeaveTypeCode Type, DateOnly From, DateOnly To, Hours? PartDayHours)? Request(RequestInput input) =>
        LeaveTypeCode.Parse(input.Type) is { } type && input.From is { } from && input.To is { } to
            ? (type, from, to, input.PartDayHours is { } hours ? Hours.Of(hours) : null)
            : null;

    public static LeaveTypeSettings? Settings(LeaveTypeInput input) =>
        Name.Parse(input.Name) is { } name && input.AnnualRateAtFullTime is { } rate && input.NegativeLimit is { } limit && input.RequiresApproval is { } approval && input.IsActive is { } active
            ? new(name, rate, Hours.Of(limit), approval, active)
            : null;

    public static (LeaveTypeCode Type, Hours Hours)? Opening(OpeningInput input) =>
        LeaveTypeCode.Parse(input.Type) is { } type && input.Hours is { } hours ? (type, Hours.Of(hours)) : null;

    public static (LeaveTypeCode Type, DateOnly Date, Hours Hours)? Balance(BalanceInput input) =>
        LeaveTypeCode.Parse(input.Type) is { } type && input.Date is { } date && input.Hours is { } hours ? (type, date, Hours.Of(hours)) : null;
}
