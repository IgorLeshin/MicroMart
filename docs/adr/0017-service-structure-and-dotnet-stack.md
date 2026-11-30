# ADR-0017: Service structure and the .NET stack

- Status: Accepted (2026-09-22)
- Date: 2026-09-21
- Related: ADR-0003, ADR-0006, ADR-0012, NFR-TST-01, NFR-OPS-02
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need shared technical decisions for all .NET services, so that each next service does not reinvent them. Several popular libraries have switched to commercial licences in recent years (MediatR, AutoMapper, MassTransit v9, FluentAssertions 8+), so the licence is checked as a selection criterion.

## Decision (proposal)

| Area | Choice | Notes |
|------|--------|-------|
| Platform | The current LTS (**.NET 10**), the version is pinned in `global.json` | .NET 9 is not LTS |
| HTTP API | **Minimal API** with endpoint groups | The contract comes from `docs/api/` (ADR-0012); OpenAPI generated from code is not the source of truth |
| Service layers | `X.Domain` ← `X.Application` ← `X.Infrastructure`, `X.Api` (composition root) | The dependency rule is checked by architecture tests (NetArchTest). Very simple services (the Payment stub, Notification) may collapse the layers into one project with folders |
| Use cases | Plain handler classes (`CreateProductHandler`) | **No MediatR** (commercial licence). The call is explicit, easier to debug and to explain |
| Mapping | By hand (extension methods, constructors) | **No AutoMapper** (commercial licence) |
| Data | **EF Core + Npgsql**, code-first migrations, table and column names in `snake_case` | Migrations are applied as a separate step (a job), not in `Program.cs` in real environments (NFR-OPS-04) |
| Validation | **FluentValidation** (Apache 2.0) at the Application/Api boundary | The schemas match the OpenAPI |
| Errors | `ProblemDetails` (RFC 9457) through a global handler; expected business errors are returned as a `Result` type, not as an exception | Exceptions only for the unexpected |
| Health | `/health/live` and `/health/ready` | NFR-OPS-02 |
| Configuration | The Options pattern, values from environment variables | No secrets in `appsettings.json` |
| Container | Our own multi-stage `Dockerfile` per service | For learning, instead of SDK containers |
| Tests | **xUnit**, **Shouldly** (assertions), **NSubstitute** (mocks), **Testcontainers**, **coverlet** (coverage) | **Not FluentAssertions 8+** (paid for commercial use). We do not take Moq: a controversial history with telemetry |
| Quality | Analyzers, `TreatWarningsAsErrors`, `Directory.Packages.props` (package versions in one place) | |

**Rule for packages:** before adding a new NuGet package we check its licence and support status; the result goes into the PR, or into an ADR if the package is significant.

## Consequences

A little more "manual" code (mapping, handlers), but less hidden magic and no risk of sudden licence payments. Four projects for the first service look excessive, but they make the dependency rule visible, and it can be checked by tests; for simple services we collapse the layers.
