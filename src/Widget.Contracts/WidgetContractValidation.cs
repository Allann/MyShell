using System.Text.RegularExpressions;

namespace MyShell.WidgetContracts;

/// <summary>An expected, diagnosable defect in a widget declaration.</summary>
public sealed record ContractProblem(string Code, string Message);

/// <summary>Pure validation of release declarations. Returns problems; never throws for bad input.</summary>
public static partial class WidgetContractValidation
{
    public const int CurrentVersion = 1;
    private static readonly HashSet<string> Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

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
        return problems;
    }

    public static IReadOnlyList<ContractProblem> ValidateManifest(WidgetManifest manifest, int releaseContractVersion = CurrentVersion)
    {
        var problems = new List<ContractProblem>();
        if (releaseContractVersion != CurrentVersion || manifest.ContractVersion != CurrentVersion)
            problems.Add(new("unsupported_contract_version", $"Only widget contract version {CurrentVersion} is supported."));
        if (!SafeId(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Title) || string.IsNullOrWhiteSpace(manifest.Version))
            problems.Add(new("invalid_identity", "Widget id, title or version is invalid."));
        problems.AddRange(ValidateHosting(manifest.Hosting));
        problems.AddRange(ValidateViews(manifest.Views));
        problems.AddRange(ValidateCapabilities(manifest.Capabilities));
        return problems;
    }

    private static IEnumerable<ContractProblem> ValidateHosting(WidgetHosting? hosting)
    {
        if (hosting is null) { yield return new("invalid_port", "Widget hosting is not declared."); yield break; }
        if (hosting.ContainerPort is < 1 or > 65535) yield return new("invalid_port", "Container port must be between 1 and 65535.");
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
                string.IsNullOrWhiteSpace(capability.Title) || !Methods.Contains(capability.Method ?? "") || !OriginRelative(capability.Path)))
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
        path is not null && path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal) && !path.Contains('\\');

    [GeneratedRegex("^[a-z][a-z0-9-]{0,62}$")] private static partial Regex IdPattern();
    [GeneratedRegex("^[a-fA-F0-9]{64}$")] private static partial Regex Sha256Pattern();
}
