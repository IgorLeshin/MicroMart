# ADR-0005: Keycloak as the Identity Provider

- Status: Accepted
- Date: 2026-09-21
- Related: FR-IDN-01…03, NFR-SEC-01
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need OIDC/OAuth2 authentication. The learning goal is to understand the protocols, not only to "plug in something ready-made".

## Options

1. Keycloak: open source, runs both in Docker and in Kubernetes, free, shows OIDC from the inside.
2. Duende IdentityServer / ASP.NET Identity: on .NET, but Duende has a commercial licence.
3. Azure Entra External ID: managed, but tied to Azure, with a risk of costs and free-tier limits.

## Decision

Keycloak. The realm, clients and roles are described as code (a realm file import) and are not configured by hand.

## Consequences

An extra container with its own PostgreSQL database and noticeable memory use. It works the same way locally and in the cluster, with no Azure costs.
