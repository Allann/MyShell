using System.Text.RegularExpressions;

namespace MyShell.WidgetContracts;

/// <summary>An expected, diagnosable defect in a widget declaration.</summary>
public sealed record ContractProblem(string Code, string Message);

/// <summary>Pure validation of release declarations. Returns problems; never throws for bad input.</summary>
public static partial class WidgetContractValidation
{
    public const int CurrentVersion = 1;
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

    public static IReadOnlyList<ContractProblem> ValidateManifest(WidgetManifest manifest, int releaseContractVersion = CurrentVersion)
    {
        var problems = new List<ContractProblem>();
        if (releaseContractVersion != CurrentVersion || manifest.ContractVersion != CurrentVersion)
            problems.Add(new("unsupported_contract_version", $"Only widget contract version {CurrentVersion} is supported."));
        if (!SafeId(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Title) || string.IsNullOrWhiteSpace(manifest.Version))
            problems.Add(new("invalid_identity", "Widget id, title or version is invalid."));
        problems.AddRange(ValidateViews(manifest.Views));
        problems.AddRange(ValidateCapabilities(manifest.Capabilities));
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
}
