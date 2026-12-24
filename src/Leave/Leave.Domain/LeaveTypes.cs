namespace MyShell.LeaveDomain;

/// <summary>
/// What an HR administrator configures for a leave type. The unit is hours and accrual is posted monthly (slice 1).
/// <paramref name="NegativeLimit"/> is how far below zero the projected balance may go.
/// </summary>
public sealed record LeaveTypeSettings(Name Name, decimal AnnualRateAtFullTime, Hours NegativeLimit, bool RequiresApproval, bool IsActive)
{
    public bool IsValid => AnnualRateAtFullTime >= 0 && NegativeLimit.Value >= 0;
}

/// <summary>A leave type. Slice 1 has only the two accruing NES types; other types come in later slices.</summary>
public sealed record LeaveType(LeaveTypeCode Code, LeaveTypeSettings Settings, Revision Revision)
{
    /// <summary>Paid annual leave (4 weeks of 38 hours) and paid personal/carer's leave (10 days of 7.6 hours) at 1.0 FTE, neither allowed below zero.</summary>
    public static IReadOnlyList<LeaveType> Nes { get; } =
    [
        new(LeaveTypeCode.Annual, new(Name.Parse("Annual leave")!.Value, 152m, Hours.Zero, RequiresApproval: true, IsActive: true), Revision.Initial),
        new(LeaveTypeCode.Personal, new(Name.Parse("Personal/carer's leave")!.Value, 76m, Hours.Zero, RequiresApproval: true, IsActive: true), Revision.Initial),
    ];
}

public sealed partial class LeaveBook
{
    /// <summary>The leave types in a stable order: annual first, then personal/carer's.</summary>
    public IReadOnlyList<LeaveType> LeaveTypes => MyShell.LeaveDomain.LeaveType.Nes.Select(t => state.LeaveTypes[t.Code]).ToList();

    public LeaveType? LeaveType(LeaveTypeCode code) => state.LeaveTypes.GetValueOrDefault(code);

    /// <summary>AC-2: an HR administrator changes a leave type, given the revision they last saw.</summary>
    public Result<LeaveBook> ChangeLeaveType(Access access, LeaveTypeCode code, Revision revision, LeaveTypeSettings settings)
    {
        if (!access.IsHrAdministrator) return Rejected(Rejection.Forbidden);
        if (LeaveType(code) is not { } type) return Rejected(Rejection.UnknownLeaveType);
        if (type.Revision != revision) return Rejected(Rejection.StaleRevision);
        if (!settings.IsValid) return Rejected(Rejection.InvalidLeaveType);
        return Accepted(state with { LeaveTypes = state.LeaveTypes.SetItem(code, type with { Settings = settings, Revision = revision.Next() }) });
    }
}
