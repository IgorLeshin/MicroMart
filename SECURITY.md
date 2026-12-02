# Security

MicroMart is a learning project. It is not deployed anywhere public and it does not handle real users, payments or personal data.

## Credentials in this repository

The repository contains passwords and OAuth client secrets for the local environments: Docker Compose (`deploy/compose/`), the local Kubernetes overlay (`deploy/k8s/overlays/local/`) and the Keycloak realm with demo users. They are **development values only**. Every one of them is named `*-dev-only` so that it is easy to recognise, and none of them is used in any shared or cloud environment. Real secrets are never committed; services read configuration from environment variables.

The payment provider is a fake inside the Payment service. No real payment system is connected.

## Reporting a problem

If you find a security problem in the code, please use GitHub's [private vulnerability reporting](../../security/advisories/new) for this repository instead of a public issue.
