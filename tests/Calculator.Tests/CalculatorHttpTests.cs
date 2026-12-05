using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
namespace Calculator.Tests;
public class CalculatorHttpTests
{
 [Theory]
 [InlineData("2", "+", "3", "5")]
 [InlineData("9", "-", "4", "5")]
 [InlineData("6", "*", "7", "42")]
 [InlineData("8", "/", "4", "2")]
 [InlineData("0.1", "+", "0.2", "0.3")]
 public async Task EvaluateReturnsInvariantResult(string left,string operation,string right,string expected)
 {
  await using var app = new WebApplicationFactory<MyShell.Calculator.Program>();
  using var http = app.CreateClient();
  var response = await http.PostAsJsonAsync("/api/evaluate",new {left,@operator=operation,right});
  response.EnsureSuccessStatusCode();
  Assert.Equal(expected,(await response.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.GetValue<string>());
 }
 [Theory]
 [InlineData("8","/","0","divide_by_zero")]
 [InlineData("NaN","+","1","invalid_operand")]
 [InlineData("1,2","+","1","invalid_operand")]
 [InlineData("1","pow","1","invalid_operator")]
 [InlineData("79228162514264337593543950335","+","1","overflow")]
 public async Task ExpectedFailuresAreProblemDetails(string left,string operation,string right,string code)
 {
  await using var app = new WebApplicationFactory<MyShell.Calculator.Program>();
  using var http = app.CreateClient();
  var response = await http.PostAsJsonAsync("/api/evaluate",new {left,@operator=operation,right});
  Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
  Assert.Equal("application/problem+json",response.Content.Headers.ContentType!.MediaType);
  Assert.Equal(code,(await response.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
 }
 [Fact]
 public async Task ManifestDeclaresViewActionAndSeparateCapability()
 {
  await using var app = new WebApplicationFactory<MyShell.Calculator.Program>();
  using var http = app.CreateClient();
  var manifest = await http.GetFromJsonAsync<JsonObject>("/widget.json");
  Assert.Equal(1,manifest!["contractVersion"]!.GetValue<int>());
  Assert.Equal("clear",manifest["views"]![0]!["commands"]![0]!["id"]!.GetValue<string>());
  Assert.Equal("/api/evaluate",manifest["capabilities"]![0]!["path"]!.GetValue<string>());
 }
 [Fact]
 public async Task CallersAreIndependentAndStatefulEndpointsAreRemoved()
 {
  await using var app = new WebApplicationFactory<MyShell.Calculator.Program>();
  using var first = app.CreateClient(); using var second=app.CreateClient();
  var responses=await Task.WhenAll(first.PostAsJsonAsync("/api/evaluate",new {left="2",@operator="+",right="3"}),second.PostAsJsonAsync("/api/evaluate",new {left="7",@operator="*",right="6"}));
  Assert.Equal("5",(await responses[0].Content.ReadFromJsonAsync<JsonObject>())!["result"]!.GetValue<string>());
  Assert.Equal("42",(await responses[1].Content.ReadFromJsonAsync<JsonObject>())!["result"]!.GetValue<string>());
  Assert.Equal(HttpStatusCode.NotFound,(await first.GetAsync("/api/state")).StatusCode);
  Assert.Equal(HttpStatusCode.NotFound,(await first.PostAsync("/commands/clear",null)).StatusCode);
  Assert.Null((await first.GetFromJsonAsync<JsonObject>("/presentation/bootstrap"))!["shellOrigin"]);
 }
}
