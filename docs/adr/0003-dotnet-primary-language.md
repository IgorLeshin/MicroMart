# ADR-0003: .NET (C#) is the main backend language

- Status: Accepted
- Date: 2026-09-21
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The project owner knows C#. The learning goal is microservice architecture, not a new language, so the language must not be a distraction.

## Decision

All services use the current LTS version of .NET by default. Another language is allowed for a specific service if there is a learning or technical reason; this is recorded in a separate ADR.

## Consequences

A rich ecosystem (EF Core, YARP, OpenTelemetry .NET, Testcontainers). Polyglot services are postponed until they add value.
