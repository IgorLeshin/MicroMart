# MicroMart

Учебный e-commerce на микросервисах. Проект создаётся, чтобы на практике освоить production-подобную архитектуру: БД на сервис, кэш, брокер сообщений, аутентификация, телеметрия, Kubernetes, балансировка, сага. Всё добавляется постепенно, по [дорожной карте](docs/02-roadmap.md).

Разработка ведётся по принципу **document-driven**: сначала документ, потом код. Вход в документацию: [docs/README.md](docs/README.md).

## Статус

Фаза 1 (walking skeleton) завершена: `docker compose up` поднимает каталог целиком (React → Gateway → Catalog → PostgreSQL), CI зелёный. Следующий шаг — фаза 2 (безопасность и корзина), см. [roadmap](docs/02-roadmap.md). Настройка рабочей машины: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
