namespace MyShell.Runtime;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args).AddRuntime();
        var app = builder.Build();
        app.UseShellIngress();
        app.MapRuntimeApi();
        app.Run();
    }
}
