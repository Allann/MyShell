using System.Text.Json;
using MyShell.WidgetContracts;
namespace MyShell.Calculator;
public class Program
{
 public static async Task Main(string[] args)
 {
  if(args is ["--export-manifest",var path])
  {
   await File.WriteAllTextAsync(path,JsonSerializer.Serialize(CalculatorDefinition.Manifest,WidgetContractJson.Options));
   return;
  }
  var builder=WebApplication.CreateBuilder(args);
  builder.Services.AddCalculator();
  var app=builder.Build();
  app.MapCalculator();
  await app.RunAsync();
 }
}
