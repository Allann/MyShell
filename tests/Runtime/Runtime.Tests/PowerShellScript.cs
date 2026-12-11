using System.Diagnostics;
using Xunit;

namespace Runtime.Tests;

internal sealed record ScriptResult(int Code, string Output)
{
    public void AssertSucceeded() => Assert.True(Code == 0, Output);
}

/// <summary>Runs a workspace script with Windows PowerShell, as the VS Code preparation tasks do.</summary>
internal static class PowerShellScript
{
    public static ScriptResult Run(string script, params string[] arguments)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Workspace.File(script) }.Concat(arguments))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return new(process.ExitCode, output.Result + error.Result);
    }
}

internal static class Workspace
{
    public static string File(string relativePath)
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (System.IO.File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not find workspace file.", relativePath);
    }
}
