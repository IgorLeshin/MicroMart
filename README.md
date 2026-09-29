# MicroMart

Учебный e-commerce на микросервисах. Проект создаётся, чтобы на практике освоить production-подобную архитектуру: БД на сервис, кэш, брокер сообщений, аутентификация, телеметрия, Kubernetes, балансировка, сага. Всё добавляется постепенно, по [дорожной карте](docs/02-roadmap.md).

Разработка ведётся по принципу **document-driven**: сначала документ, потом код. Вход в документацию: [docs/README.md](docs/README.md).

## Статус

Фаза 4 (наблюдаемость и устойчивость) завершена: OpenTelemetry (трейсы/метрики/логи) во всех сервисах и Gateway с экспортом в Aspire Dashboard, Polly (`Microsoft.Extensions.Http.Resilience`) с деградацией по каждому межсервисному вызову и health checks `Degraded` при разомкнутом circuit breaker, лимит попыток (5, экспоненциальный backoff) и DLQ `orders.order.v1.dlq` для `order.created`-потребителя с мониторингом метрикой, трейсинг сквозь Kafka (`traceparent` в заголовках, спаны `publish`/`process`), chaos-упражнение (остановка Catalog не роняет Basket/Order). CI зелёный, покрытие 87.7% (.NET, порог 80% проверяется автоматически; web без изменений в этой фазе). Следующий шаг — фаза 5 (Kubernetes локально), см. [roadmap](docs/02-roadmap.md); блокер — решить Helm или Kustomize (новая ADR) до старта. Настройка рабочей машины: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
