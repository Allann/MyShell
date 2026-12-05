using System.Text.Json;
using MyShell.WidgetContracts;
namespace MyShell.Calculator;
public class Program
{
 public static async Task Main(string[] args)
 {
  // Publishers combine this declaration with the image name and archive hash into release.json.
  if(args is ["--export-declaration",var path])
  {
   var declaration=new{CalculatorDefinition.Manifest.ContractVersion,CalculatorDefinition.Manifest,CalculatorDefinition.Hosting};
   await File.WriteAllTextAsync(path,JsonSerializer.Serialize(declaration,WidgetContractJson.Options));
   return;
  }
  var builder=WebApplication.CreateBuilder(args);
  builder.Services.AddCalculator();
  var app=builder.Build();
  app.MapCalculator();
  await app.RunAsync();
 }
}
