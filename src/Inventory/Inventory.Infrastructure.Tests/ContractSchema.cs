using System.Collections.Concurrent;
using System.Text.Json;
using Json.Schema;

namespace Inventory.Infrastructure.Tests;

// Validates a message against a schema copied from docs/api/events/schemas
// (see the csproj). Format validation on: a malformed uuid/date-time must fail.
// Each schema is parsed once per test run: JsonSchema.Net registers a schema
// under its $id globally and refuses a second registration, so two tests
// checking against the same schema would otherwise fail. Lazy, because
// GetOrAdd alone may run the factory twice under parallel tests.
internal static class ContractSchema
{
    private static readonly ConcurrentDictionary<string, Lazy<JsonSchema>> Schemas = new();

    public static void ShouldMatch(string schemaFile, string payload)
    {
        var schema = Schemas.GetOrAdd(schemaFile, file => new Lazy<JsonSchema>(() =>
            JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", file))))).Value;
        using var document = JsonDocument.Parse(payload);
        var result = schema.Evaluate(document.RootElement, new EvaluationOptions
        {
            RequireFormatValidation = true,
            OutputFormat = OutputFormat.List,
        });

        result.IsValid.ShouldBeTrue(string.Join("; ", (result.Details ?? []).SelectMany(d => d.Errors?.Values ?? Enumerable.Empty<string>())));
    }
}
