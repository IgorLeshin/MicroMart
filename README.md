# MicroMart

Учебный e-commerce на микросервисах. Проект создаётся, чтобы на практике освоить production-подобную архитектуру: БД на сервис, кэш, брокер сообщений, аутентификация, телеметрия, Kubernetes, балансировка, сага. Всё добавляется постепенно, по [дорожной карте](docs/02-roadmap.md).

Разработка ведётся по принципу **document-driven**: сначала документ, потом код. Вход в документацию: [docs/README.md](docs/README.md).

## Статус

Фаза 6 (сага) завершена: Payment с fake-провайдером, резервы Inventory, статусы `Confirmed`/`Paid`/`Completed`, отмена покупателем и дедлайн саги. Сага заказа сначала построена хореографией (тег `saga-choreography`), затем переписана на оркестрацию внутри Order ([ADR-0022](docs/adr/0022-saga-orchestration-approach.md)): команды через Kafka и outbox, подтверждённые компенсации, состояние саги — `GET /api/v1/orders/{id}/saga` (admin). Письменное сравнение подходов — [docs/07-order-saga.md](docs/07-order-saga.md#сравнение-хореографии-и-оркестрации). Полный E2E-набор зелёный против кластера (14/14), .NET — 760 тестов в 29 проектах. Запуск: `deploy/k8s/install-cluster-infra.sh` (один раз), затем `deploy/k8s/deploy-local.sh`. Следующий шаг — фаза 7 (Azure): сначала бюджет и cost pre-flight, см. [roadmap](docs/02-roadmap.md). Настройка рабочей машины: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
