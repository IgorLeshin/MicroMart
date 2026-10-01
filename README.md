# MicroMart

Учебный e-commerce на микросервисах. Проект создаётся, чтобы на практике освоить production-подобную архитектуру: БД на сервис, кэш, брокер сообщений, аутентификация, телеметрия, Kubernetes, балансировка, сага. Всё добавляется постепенно, по [дорожной карте](docs/02-roadmap.md).

Разработка ведётся по принципу **document-driven**: сначала документ, потом код. Вход в документацию: [docs/README.md](docs/README.md).

## Статус

Фаза 5 (Kubernetes локально) завершена: вся система в Docker Desktop Kubernetes из Kustomize-манифестов (`deploy/k8s`, base + `overlays/local`, ADR-0020), входная точка — Gateway API + Envoy Gateway (ADR-0021, хосты `micromart.local`/`keycloak.micromart.local`), миграции/seed как Job, requests/limits по замерам, HPA на `catalog-api`/`basket-api`/`inventory-api`, rolling update без простоя, распределённый k6 в кластере (NFR-PERF-01: p95 4.6 мс при 100 RPS — PASS), таблица ресурсов для фазы 7 — [docs/runbooks/resource-footprint.md](docs/runbooks/resource-footprint.md). Полный E2E-набор зелёный и против кластера, покрытие 87.7% (.NET, 395 тестов). Запуск: `deploy/k8s/install-cluster-infra.sh` (один раз), затем `deploy/k8s/deploy-local.sh`. Следующий шаг — фаза 6 (сага), см. [roadmap](docs/02-roadmap.md); до части с оркестрацией — выбрать библиотеку (возврат к ADR-0016). Настройка рабочей машины: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
