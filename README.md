# MicroMart

Учебный e-commerce на микросервисах. Проект создаётся, чтобы на практике освоить production-подобную архитектуру: БД на сервис, кэш, брокер сообщений, аутентификация, телеметрия, Kubernetes, балансировка, сага. Всё добавляется постепенно, по [дорожной карте](docs/02-roadmap.md).

Разработка ведётся по принципу **document-driven**: сначала документ, потом код. Вход в документацию: [docs/README.md](docs/README.md).

## Статус

Фаза 3 (заказы и события) завершена: Order и Inventory service, Kafka (KRaft) в compose, transactional outbox + relay в Order, идемпотентные потребители событий (`processed_messages`), batch-получение товаров в Catalog, `order.created` по AsyncAPI/JSON Schema с contract-тестами у издателя и потребителя, E2E оформления заказа (Playwright). CI зелёный, порог покрытия 80% проверяется автоматически (.NET и web). Следующий шаг — фаза 4 (наблюдаемость и устойчивость), см. [roadmap](docs/02-roadmap.md); блокеров нет — [ADR-0019](docs/adr/0019-local-telemetry-backend.md) (локальный бэкенд телеметрии, Aspire Dashboard как контейнер) принят. Настройка рабочей машины: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
