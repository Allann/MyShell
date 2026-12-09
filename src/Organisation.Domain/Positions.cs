namespace MyShell.OrganisationDomain;

/// <summary>What a position is during one version of its history.</summary>
/// <param name="IsHead">The unit's head position; at most one per unit on any date.</param>
/// <param name="ReportsTo">Optional override of the unit rule for the reporting line.</param>
public sealed record PositionDetails(Code Code, Name Title, Fte Fte, UnitId Unit, bool IsHead, PositionId? ReportsTo);

/// <summary>A position as it stands on one date.</summary>
public sealed record PositionView(PositionId Id, Revision Revision, PositionDetails Details);
