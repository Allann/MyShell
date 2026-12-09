using System.Text.RegularExpressions;

namespace MyShell.WidgetContracts;

/// <summary>An expected, diagnosable defect in a widget declaration.</summary>
public sealed record ContractProblem(string Code, string Message);

/// <summary>Pure validation of release declarations. Returns problems; never throws for bad input.</summary>
public static partial class WidgetContractValidation
{
    /// <summary>Version 2 adds optional event declarations; a version 1 release has none.</summary>
    public static IReadOnlySet<int> SupportedVersions { get; } = new HashSet<int>([1, 2]);
    public const int EventsVersion = 2;
    public const string EventTypePatternText = @"^[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)+$";
    public const string EventTypeFilterPatternText = @"^[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)*\.([a-z][A-Za-z0-9]*|\*)$";
    // These rules are also stated in widget-contract.schema.json; contract tests fail if they drift.
    public const string IdPatternText = "^[a-z][a-z0-9-]{0,62}$";
    public const string OriginRelativePatternText = @"^/(?!/)[^\\]*$";
    public const string Sha256PatternText = "^[a-fA-F0-9]{64}$";
    public const int MinimumPort = 1, MaximumPort = 65535;
    public static IReadOnlySet<string> Methods { get; } = new HashSet<string>(["GET", "POST", "PUT", "PATCH", "DELETE"], StringComparer.Ordinal);

    public static IReadOnlyList<ContractProblem> Validate(WidgetRelease? release)
    {
        if (release is null) return [new("missing_release", "Release declaration is missing or unreadable.")];
        var problems = new List<ContractProblem>();
        if (string.IsNullOrWhiteSpace(release.Image) || release.Sha256 is null || !Sha256Pattern().IsMatch(release.Sha256))
            problems.Add(new("invalid_archive", "Release image name or SHA-256 is invalid."));
        if (release.Manifest is null)
            problems.Add(new("missing_manifest", "Release does not declare a widget manifest."));
        else
            problems.AddRange(ValidateManifest(release.Manifest, release.ContractVersion));
        problems.AddRange(ValidateHosting(release.Hosting));
        return problems;
    }

    public static IReadOnlyList<ContractProblem> ValidateManifest(WidgetManifest manifest, int? releaseContractVersion = null)
    {
        var problems = new List<ContractProblem>();
        if (!SupportedVersions.Contains(manifest.ContractVersion) || (releaseContractVersion is { } release && !SupportedVersions.Contains(release)))
            problems.Add(new("unsupported_contract_version", "Only widget contract versions 1 and 2 are supported."));
        else if (releaseContractVersion is { } declared && declared != manifest.ContractVersion)
            problems.Add(new("contract_version_mismatch", "The release and its manifest must use the same contract version."));
        if (!SafeId(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Title) || string.IsNullOrWhiteSpace(manifest.Version))
            problems.Add(new("invalid_identity", "Widget id, title or version is invalid."));
        problems.AddRange(ValidateViews(manifest.Views));
        problems.AddRange(ValidateCapabilities(manifest.Capabilities));
        if (manifest.Events is { } events)
        {
            if (manifest.ContractVersion < EventsVersion) problems.Add(new("invalid_events", "Event declarations need widget contract version 2."));
            else problems.AddRange(ValidateEvents(events));
        }
        return problems;
    }

    private static IEnumerable<ContractProblem> ValidateHosting(WidgetHosting? hosting)
    {
        if (hosting is null) { yield return new("invalid_port", "Widget hosting is not declared."); yield break; }
        if (hosting.ContainerPort is < MinimumPort or > MaximumPort) yield return new("invalid_port", "Container port must be between 1 and 65535.");
        if (!OriginRelative(hosting.HealthPath) || !OriginRelative(hosting.ManifestPath))
            yield return new("invalid_path", "Health and manifest paths must be origin-relative.");
    }

    private static IEnumerable<ContractProblem> ValidateViews(IReadOnlyList<WidgetView>? views)
    {
        if (views is null || views.Any(view => view is null || !SafeId(view.Id) || string.IsNullOrWhiteSpace(view.Title) ||
                !OriginRelative(view.Path) || view.Commands is null || view.Commands.Any(command => !ValidCommand(command))))
        {
            yield return new("invalid_contribution", "A view or view command contribution is invalid.");
            yield break;
        }
        if (HasDuplicates(views.Select(view => view.Id)) || views.Any(view => HasDuplicates(view.Commands.Select(command => command.Id))))
            yield return new("duplicate_contribution", "Duplicate view or command contribution id.");
    }

    private static IEnumerable<ContractProblem> ValidateCapabilities(IReadOnlyList<WidgetCapability>? capabilities)
    {
        if (capabilities is null || capabilities.Any(capability => capability is null || !SafeId(capability.Id) ||
                string.IsNullOrWhiteSpace(capability.Title) || capability.Method is null || !Methods.Contains(capability.Method) || !OriginRelative(capability.Path)))
        {
            yield return new("invalid_contribution", "A capability contribution is invalid.");
            yield break;
        }
        if (HasDuplicates(capabilities.Select(capability => capability.Id)))
            yield return new("duplicate_contribution", "Duplicate capability contribution id.");
    }

    private static IEnumerable<ContractProblem> ValidateEvents(WidgetEvents events)
    {
        if (events.Publishes is null || events.Consumes is null ||
            events.Publishes.Any(type => type is null || !EventTypePattern().IsMatch(type)) ||
            events.Consumes.Any(source => source is null || !SafeId(source.From) || source.Types is null || source.Types.Count == 0 ||
                source.Types.Any(type => type is null || !EventTypeFilterPattern().IsMatch(type))) ||
            (events.Snapshot is not null && !OriginRelative(events.Snapshot)))
        {
            yield return new("invalid_events", "An event declaration is invalid: types are names such as calendar.created, consumed patterns may end in .*, sources are widget ids and the snapshot route is origin-relative.");
            yield break;
        }
        if (events.Snapshot is not null && events.Publishes.Count == 0)
            yield return new("invalid_events", "A snapshot route needs published event types.");
        if (HasDuplicates(events.Publishes) || HasDuplicates(events.Consumes.Select(source => source.From)))
            yield return new("duplicate_contribution", "Duplicate published event type or consumed source.");
    }

    private static bool ValidCommand(WidgetCommand? command) =>
        command is not null && SafeId(command.Id) && !string.IsNullOrWhiteSpace(command.Title);

    private static bool HasDuplicates(IEnumerable<string> ids)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return ids.Any(id => !seen.Add(id));
    }

    public static bool SafeId(string? id) => id is not null && IdPattern().IsMatch(id);

    public static bool OriginRelative(string? path) =>
        path is not null && OriginRelativePattern().IsMatch(path);

    [GeneratedRegex(IdPatternText)] private static partial Regex IdPattern();
    [GeneratedRegex(OriginRelativePatternText)] private static partial Regex OriginRelativePattern();
    [GeneratedRegex(Sha256PatternText)] private static partial Regex Sha256Pattern();
    [GeneratedRegex(EventTypePatternText)] private static partial Regex EventTypePattern();
    [GeneratedRegex(EventTypeFilterPatternText)] private static partial Regex EventTypeFilterPattern();
}
