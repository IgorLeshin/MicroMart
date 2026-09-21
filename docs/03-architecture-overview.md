# 03. Architecture Overview

Статус: Draft · Обновлено: 2026-09-21

Целевая архитектура. Реализуется постепенно по [дорожной карте](02-roadmap.md); в каждой фазе существует только её часть. Наглядная версия с переключателем фаз: артефакт «Архитектура MicroMart» (https://claude.ai/artifact/1CQBbiQ9hLz1UrzXaLgK7Z). Источник истины — этот документ.

## C4 Level 1 — контекст

```mermaid
flowchart LR
    Guest[Гость / Покупатель] -->|HTTPS| MM[MicroMart]
    Admin[Администратор] -->|HTTPS| MM
    MM -->|SMTP sandbox| Mail[MailHog]
    MM -.->|заглушка| PSP[Fake Payment Provider]
```

## C4 Level 2 — контейнеры

```mermaid
flowchart TB
    SPA[React SPA] -->|cookie-сессия| GW[API Gateway YARP + BFF]
    GW -->|OIDC Authorization Code| KC[Keycloak]
    GW -.->|JWKS| KC
    GW --> CAT[Catalog Service]
    GW --> BSK[Basket Service]
    GW --> ORD[Order Service]
    BSK -->|цены| CAT
    ORD -->|цены при оформлении| CAT
    CAT --> PGC[(PostgreSQL catalog)]
    BSK --> PGB[(PostgreSQL basket)]
    BSK -.->|кэш чтения| RDS[(Redis)]
    ORD --> PGO[(PostgreSQL orders)]
    INV[Inventory Service] --> PGI[(PostgreSQL inventory)]
    PAY[Payment Service] --> PGP[(PostgreSQL payment)]
    NTF[Notification Service] --> PGN[(PostgreSQL notification)]
    ORD <-->|события| K{{Kafka}}
    INV <-->|события| K
    PAY <-->|события| K
    NTF -->|события| K
    KC --> PGK[(PostgreSQL keycloak)]
```

## Сервисы и границы

| Сервис | Ответственность | Хранилище | Владеет данными | Фаза |
|--------|-----------------|-----------|-----------------|------|
| Gateway | Маршрутизация, BFF (вход, сессии), проверка JWT, rate limiting | — (сессии в памяти или Redis) | — | 1 |
| Catalog | Товары, категории, массовая выдача цен | PostgreSQL | Product, Category | 1 |
| Basket | Корзина покупателя (долгоживущая, между устройствами) | PostgreSQL + Redis (кэш чтения) | Basket, BasketItem | 2 |
| Order | Заказы и их статусы, снимок цен | PostgreSQL | Order, OrderItem | 3 |
| Inventory | Остатки и резервы | PostgreSQL | StockItem, Reservation | 3 |
| Payment | Оплата (заглушка), возвраты | PostgreSQL | Payment | 6 |
| Notification | Уведомления | PostgreSQL, позже возможно MongoDB | Notification | 8 |
| Keycloak | Пользователи, роли, токены | PostgreSQL | User | 2 |

Стартовый набор (фазы 1–3): Gateway, Catalog, Basket, Order, Inventory — то есть 4–5 собственных сервисов. Payment и Notification добавляются позже.

## Взаимодействие

- **Синхронное (REST/JSON):** клиент ↔ gateway ↔ сервисы; Basket и Order запрашивают у Catalog цены (ADR-0013). Контракты — OpenAPI.
- **Асинхронное (Kafka):** доменные события между сервисами. Контракты — схемы событий (AsyncAPI, JSON Schema). Гарантия at-least-once, потребители идемпотентны, публикация через outbox.
- **Правило:** сервис не читает чужую БД, только API или события. Между сервисами хранятся ссылки по ID и снимки, но не копии сущностей.
- Соглашения по контрактам: [06-api-and-event-conventions.md](06-api-and-event-conventions.md).

## Сквозные аспекты

| Аспект | Подход | Фаза |
|--------|--------|------|
| Аутентификация | Keycloak, OIDC; Gateway как BFF для SPA, JWT в сервисах (ADR-0014) | 2 |
| Наблюдаемость | OpenTelemetry (OTLP) во все стороны | 4 |
| Конфигурация | Переменные окружения, секреты вне git | 1 |
| Миграции БД | EF Core migrations, применяются при старте или отдельным job | 1 |
| Устойчивость | Polly | 4 |
| Развёртывание | Compose → Kubernetes → AKS (Bicep) | 1 / 5 / 7 |

## Структура каждого сервиса (предварительно)

Слои: `Api` (endpoints, DTO) → `Application` (use cases) → `Domain` → `Infrastructure` (EF Core, Kafka, Redis). Для простых сервисов допустим один проект с папками. Решение уточняется ADR при старте фазы 1.

## Открытые решения

Вопросы оформлены как ADR со статусом Proposed; список и сроки — в [02-roadmap.md](02-roadmap.md#решения-которые-нужно-принять-до-старта-фазы).

| Вопрос | Где |
|--------|-----|
| Kafka или RabbitMQ | [ADR-0007](adr/0007-message-broker-kafka.md) |
| Azure DevOps или GitHub Actions | [ADR-0009](adr/0009-ci-cd-platform.md) |
| Compose или Aspire | [ADR-0015](adr/0015-local-orchestration-compose.md) |
| Kafka-клиент и библиотека саги | [ADR-0016](adr/0016-kafka-client-library.md) |
| Вход SPA и вызовы между сервисами | [ADR-0014](adr/0014-spa-auth-bff-and-service-auth.md) |
| Бюджет Azure и Visual Studio subscription | [05-cost-policy.md](05-cost-policy.md#открытые-вопросы-закрываем-до-фазы-7) |
| Helm или Kustomize; бэкенд телеметрии | ADR будут созданы перед фазами 5 и 4 |
