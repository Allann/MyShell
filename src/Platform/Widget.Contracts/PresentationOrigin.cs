namespace MyShell.WidgetContracts;

/// <summary>Validates and normalizes the shell origin exposed by widget bootstrap endpoints.</summary>
public static class PresentationOrigin
{
    public static string? Normalize(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.AbsolutePath == "/" &&
        uri.Query == "" && uri.Fragment == "" && uri.UserInfo == ""
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;
}
