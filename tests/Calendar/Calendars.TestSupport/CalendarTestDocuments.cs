using System.Text.Json.Nodes;

namespace Calendars.TestSupport;

internal static class CalendarTestDocuments
{
    internal static void FixedObservedRule(JsonObject definition, int month, int day, string substitution)
    {
        definition["rule"] = new JsonObject { ["kind"] = "fixed", ["month"] = month, ["day"] = day };
        definition["jurisdictionRules"]![0]!["substituteRule"] = substitution;
    }
}
