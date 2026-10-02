using System.Text.Json;
using Json.Schema;

namespace Inventory.Infrastructure.Tests;

// Validates a message against a schema copied from docs/api/events/schemas
// (see the csproj). Format validation on: a malformed uuid/date-time must fail.
internal static class ContractSchema
{
    public static void ShouldMatch(string schemaFile, string payload)
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", schemaFile)));
        using var document = JsonDocument.Parse(payload);
        var result = schema.Evaluate(document.RootElement, new EvaluationOptions
        {
            RequireFormatValidation = true,
            OutputFormat = OutputFormat.List,
        });

        result.IsValid.ShouldBeTrue(string.Join("; ", (result.Details ?? []).SelectMany(d => d.Errors?.Values ?? Enumerable.Empty<string>())));
    }
}
