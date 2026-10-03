# 04. Engineering Handbook

Статус: Draft · Обновлено: 2026-09-29

## Репозиторий (монорепо)

```
MicroMart/
├── CLAUDE.md
├── docs/                 документация, adr/, api/ (контракты), runbooks/
├── src/
│   ├── Gateway/
│   ├── Catalog/
│   ├── Basket/ ...       по сервису на папку
│   └── BuildingBlocks/   минимум общего кода (только инфраструктурное, без доменной логики)
├── web/                  React SPA
├── deploy/
│   ├── compose/
│   ├── k8s/
│   └── azure/            Bicep (только после cost pre-flight)
└── tests/                сквозные и contract-тесты
```

Общий код между сервисами держим минимальным: общие только инфраструктурные вещи (телеметрия, health, auth-настройка). Доменные модели и DTO не шарим: контракты описываются схемами.

Файлы уровня solution создаются в фазе 1: `global.json` (версия SDK), `Directory.Build.props` (общие настройки, analyzers), `Directory.Packages.props` (версии пакетов в одном месте), `nuget.config`. Уже есть: `.gitattributes` (LF везде, иначе shell-скрипты ломаются в Linux-контейнерах), `.editorconfig`.

## Секреты и конфигурация

- Секреты только в переменных окружения или secret manager; в git не попадают. В репозитории лежит `.env.example` без значений.
- Локальные dev-пароли (БД, Keycloak) допустимы в compose, realm-файле и `deploy/k8s/overlays/local` **только** с явной пометкой `dev-only` и не используются нигде, кроме локальной среды (NFR-SEC-05).
- Для .NET локально: `dotnet user-secrets` или `.env`, не `appsettings.json` со значениями.

## Git

- Основная ветка `main` защищена от прямых пушей (когда появится remote).
- Ветки: `feat/<id>-<slug>`, `fix/...`, `docs/...`, `chore/...`.
- Коммиты: `<type>: <description>` (feat, fix, refactor, docs, test, chore, perf, ci). В теле — ID требований, например `FR-CAT-01`.
- Один логический шаг на коммит. Изменения документов и кода одного шага коммитятся вместе.

## Стандарты кода

- **.NET:** актуальная LTS-версия SDK, `nullable enable`, `TreatWarningsAsErrors`, analyzers, `.editorconfig`, minimal API или контроллеры (решается при старте фазы 1).
- **React:** TypeScript strict, Vite, ESLint + Prettier, тесты на Vitest + Testing Library.
- **Общее:** immutability по умолчанию; файлы до 800 строк, функции до 50; ранние возвраты вместо глубокой вложенности; явная обработка ошибок; валидация на границе.
- **API:** REST/JSON, версионирование в пути (`/api/v1/...`), ошибки в формате RFC 9457 (`application/problem+json`).

## Тестирование

| Уровень | Инструменты | Что проверяем |
|---------|-------------|---------------|
| Unit | xUnit, Shouldly, NSubstitute (не FluentAssertions 8+: платная лицензия) | Домен и use cases, без I/O |
| Integration | Testcontainers (PostgreSQL, Redis, Kafka) | Репозитории, миграции, endpoints, потребители |
| Contract | OpenAPI-валидация, проверка схем событий | Совместимость контрактов между сервисами |
| E2E | Playwright | Критичные пользовательские сценарии |
| Нагрузочные | k6 | Фаза 5 |

Порядок работы: TDD (тест сначала, затем реализация). Порог покрытия — 80%.

## Наблюдаемость и устойчивость (фаза 4)

Основание: NFR-OBS-01/02, NFR-REL-01/02, NFR-SEC-06, [02-roadmap.md](02-roadmap.md#фаза-4-наблюдаемость-и-устойчивость), [ADR-0019](adr/0019-local-telemetry-backend.md). DLQ/retry-конвенции для Kafka-потребителей и `traceparent` в заголовках сообщений уже зафиксированы в [docs/06](06-api-and-event-conventions.md#доставка-и-потребители); здесь — остальное: OpenTelemetry SDK, Polly, семантика health checks.

### OpenTelemetry

- Общий код (docs/04 разрешает это для инфраструктуры, в отличие от домена/DTO): `src/BuildingBlocks/BuildingBlocks.Observability` — один `AddMicroMartObservability(builder, serviceName, configureTracing?, meterNames?)`, подключаемый во все сервисы и Gateway. Не копируем по сервисам, как `HttpCatalogClient` (то было доменное решение через ADR-0013, это — чистая инфраструктура). `configureTracing` — опциональная точка расширения `TracerProviderBuilder` (Npgsql-трейсинг там, где есть БД; Kafka `ActivitySource` там, где сервис публикует/потребляет события — см. ниже); `meterNames` — та же точка для собственных `System.Diagnostics.Metrics.Meter` сервиса (например, счётчик DLQ у Inventory).
- `resource.service.name`: `catalog-api`, `basket-api`, `order-api`, `inventory-api`, `payment-api`, `gateway` (совпадает с именем контейнера в compose).
- Экспорт: OTLP/gRPC в Aspire Dashboard, адрес через стандартную переменную окружения SDK `OTEL_EXPORTER_OTLP_ENDPOINT` (не своя переменная — меньше кода в BuildingBlocks).
- Трейсы: инструментация ASP.NET Core (входящие HTTP) + `HttpClient` (исходящие между сервисами) + Npgsql — все три идут из готовых `OpenTelemetry.Instrumentation.*` пакетов, без ручного кода. Kafka своей OTel-интеграции у Confluent.Kafka нет — producer (`BuildingBlocks.Messaging.KafkaEventPublisher`, вызывается из outbox relay) вручную создаёт спан `<topic> publish` и инжектит `traceparent` в заголовки сообщения (`BuildingBlocks.Observability.KafkaTraceContext`); consumer (`BuildingBlocks.Messaging.KafkaConsumerService`) восстанавливает контекст из заголовков и создаёт дочерний спан `<topic> process` (реализует NFR-OBS-02 "трейсы... сквозь Kafka" — публикация в outbox идёт на отдельном фоновом таймере, не в контексте исходного HTTP-запроса, поэтому этот трейс не продолжает браузерный запрос оформления заказа, а начинается заново от `<topic> publish`; см. также roadmap [фаза 4](02-roadmap.md#фаза-4-наблюдаемость-и-устойчивость)). DLQ-путь трейсинг не получил — принятый пробел, не молчаливый недосмотр (PR-0062).
- Метрики: встроенные ASP.NET Core/HttpClient/runtime-метрики закрывают RED (rate/errors/duration) без ручной инструментации, кроме одного исключения — `BuildingBlocks.Messaging.MessagingTelemetry` (счётчик `micromart.kafka.dead_lettered`, тег `topic`) для мониторинга DLQ, единственный ручной `Meter` в кодовой базе. Сервис, который публикует или потребляет события, подключает `MessagingTelemetry.ActivitySourceName` в `configureTracing` и `MessagingTelemetry.MeterName` в `meterNames`.

### Обмен событиями (BuildingBlocks.Messaging, с фазы 6)

Outbox, публикация и цикл потребителя — инфраструктура, одинаковая для Order, Inventory и Payment, поэтому с фазы 6 это общий проект `src/BuildingBlocks/BuildingBlocks.Messaging` (до этого жил в Order и Inventory по отдельности). Общий **только код**: таблицы `outbox_messages`/`processed_messages` у каждого сервиса свои, в своей БД (NFR-ARC-01); DTO событий не шарятся — каждый обработчик разбирает `data` по схеме из `docs/api/events/schemas`.

- Публикация: `AddKafkaProducer` + `AddOutboxRelay<TDbContext>(new OutboxRelayOptions(интервал, eventType → топик))`; `modelBuilder.AddOutboxMessages()` в `OnModelCreating`.
- Потребление: `AddKafkaConsumer(bootstrap, groupId = имя сервиса, топики)` + `AddMessageHandler<THandler>("event.type")` на каждый обрабатываемый тип; `modelBuilder.AddProcessedMessages()` для дедупликации. `KafkaConsumerService` читает `eventType` из конверта и вызывает обработчик этого типа в новом DI-scope; тип без обработчика подтверждается без действия ([docs/06](06-api-and-event-conventions.md#доставка-и-потребители)); не-конверт — ошибка обработки (повторы → DLQ).
- Обработчик (`IMessageHandler`) идемпотентен по `EventId`: вставка `ProcessedMessage` в той же транзакции, что и эффект.
- Логи: `ILogger` + `OpenTelemetry.Extensions.Logging` — `traceId`/`spanId` попадают в каждую строку автоматически через OTel logging provider. Отдельный логер (Serilog и т.п.) не вводим — не нужен.
- NFR-SEC-06: email/адрес и другие персональные данные не передаются как значение лог-сообщения или span-атрибута ни в одном новом логе/спане этой фазы — только нейтральные идентификаторы (`userId`, `orderId`, `productId`). Проверяется `security-reviewer` для каждого шага, добавляющего логирование/трейсинг вокруг пользовательских данных.

### Polly (устойчивость исходящих вызовов)

- Библиотека: `Microsoft.Extensions.Http.Resilience` (Polly v8 поверх `HttpClient`, `AddStandardResilienceHandler`) — не голый `Polly`, меньше своего кода поверх стандартной сборки политик.
- Единые параметры для всех исходящих HTTP между сервисами (Basket→Catalog, Order→Basket, Order→Catalog): таймаут попытки 5с, до 3 повторов с экспоненциальным backoff+jitter, circuit breaker размыкается при ≥50% ошибок на скользящем окне из ≥10 вызовов за 10с, полуоткрытое состояние через 30с.
- Деградация при разомкнутой цепи или отказе зависимости — решение принимается по каждому вызову отдельно, не универсально:
  - **Обогащение корзины** (`Basket → Catalog`, чтение): полный отказ Catalog трактуется так же, как уже закодированный кейс "товара нет в ответе" (PR-0046) — все строки `isAvailable=false`, без цены/названия, `200`, а не `500` (NFR-REL-02: падение Catalog не роняет Basket).
  - **Оформление заказа** (`Order → Basket`/`Order → Catalog`, запись): фальшивый заказ собрать нельзя — отказ зависимости возвращает `503` (`application/problem+json`, код `order.dependency.unavailable`), не создавая заказ и не коммитя outbox-запись.
- **Не-HTTP вызов (Payment → fake-провайдер, фаза 6):** провайдер вызывается в процессе, а не через `HttpClient`, поэтому `AddStandardResilienceHandler` неприменим. Тот же Polly v8 через `Microsoft.Extensions.Resilience` (`AddResiliencePipeline`, метрики под Meter `Polly`): таймаут попытки 5 с, до 3 повторов, экспоненциальный backoff с jitter. **Без circuit breaker** — почему, см. [docs/07](07-order-saga.md#payment-fake-провайдер-и-возвраты).
- Health checks: readiness сервиса, у которого разомкнут circuit breaker к зависимости, помечается `Degraded` (не `Unhealthy`) — сервис остаётся в ротации (у него есть деградированный, но рабочий путь), но это видно в `/health/ready` и в Aspire Dashboard.

## Kubernetes (фаза 5)

Основание: NFR-PERF-01, [02-roadmap.md](02-roadmap.md#фаза-5-kubernetes-локально), [ADR-0020](adr/0020-k8s-manifest-tooling.md) (Kustomize). Локальный кластер: **Docker Desktop Kubernetes** (уже установлен вместе с Docker Desktop, отдельный `kind`-бинарник не нужен). Фаза почти не меняет код сервисов — в основном деплой; исключение — Gateway (YARP), у которого три новых параметра конфигурации, вызванных топологией кластера: `Gateway:TrustedProxy` (PR-0070), `Gateway:TrustedProxyHops` (PR-0072), `Gateway:UpstreamConnectionLifetimeSeconds` (PR-0076). Источник истины для переменных окружения и порядка зависимостей — существующий `deploy/compose/docker-compose.yml`.

### Структура манифестов

```
deploy/k8s/
├── cluster/              кластерная инфраструктура вне Kustomize-приложения (GatewayClass, metrics-server)
├── install-cluster-infra.sh  ставит Envoy Gateway, GatewayClass и metrics-server (закреплённые версии) — один раз на кластер
├── deploy-local.sh       сборка образов → registry → apply overlays/local → ожидание Job/Deployment
├── base/                 общие Deployment/Service/ConfigMap/PVC, без секретов и без конкретных resources
│   ├── namespace.yaml    namespace micromart (единственный - фаза не вводит мультиарендность)
│   ├── <component>/      kustomization.yaml + deployment.yaml + service.yaml (+ pvc.yaml, где нужна персистентность)
│   └── kustomization.yaml
└── overlays/
    └── local/            secretGenerator (dev-only значения), resources requests/limits, HPA, Gateway + HTTPRoute
        └── kustomization.yaml
```

`overlays/azure` не создаётся сейчас — по ADR-0020 он появится только перед фазой 7, когда будет что в нём патчить.

### Образы

**Исправлено по факту живого запуска (шаг 5, PR-0071):** предположение «тот же Docker-демон — реестр не нужен» оказалось неверным для этой машины — `docker info` показывает containerd image store (`driver-type: io.containerd.snapshotter.v1`), где образы из `docker build` попадают в namespace `moby`, а kubelet ищет в `k8s.io`; `imagePullPolicy: Never` стабильно давал `ErrImageNeverPull`, хотя `docker images` образ показывал. Решение — локальный одноразовый registry-контейнер (`registry:2.8.3`, опубликован **только на loopback** `127.0.0.1:5000`, поднимается `deploy/k8s/deploy-local.sh` при необходимости; у реестра нет аутентификации и TLS, а все Deployment тянут образы с `imagePullPolicy: Always`, поэтому публикация на `0.0.0.0` позволила бы любому в LAN подменить образ, который запустится при следующем rollout — найдено `security-reviewer` при закрытии фазы, PR-0077; kubelet Docker Desktop достаёт до loopback-реестра как `localhost:5000`, проверено вживую): образ собирается и пушится туда (`docker build ... -t localhost:5000/micromart/catalog-api:local . && docker push localhost:5000/micromart/catalog-api:local`), манифесты ссылаются на `localhost:5000/micromart/<service>:local` с `imagePullPolicy: Always` (не `IfNotPresent` — тег `:local` переиспользуется при каждой пересборке, нужен гарантированный свежий pull). Dockerfile'ы не меняются (те же, что у compose). Это и есть форма, которую фаза 7 всё равно введёт для ACR — локальный registry не случайная затычка, а тот же паттерн раньше срока.

### Секреты и конфигурация

- Несекретные переменные окружения (адреса сервисов, `OTEL_EXPORTER_OTLP_ENDPOINT`, `Authentication__Keycloak__*` без секрета) — прямо в `env` Deployment в `base/<component>` (как в compose), отдельных `ConfigMap` для них нет; единственный `ConfigMap` — realm Keycloak (`configMapGenerator`). *Уточнено при закрытии фазы (PR-0077): исходная конвенция называла ConfigMap.*
- Пароли БД, client secrets Keycloak — `Secret`, собираемый `secretGenerator` в `overlays/local/kustomization.yaml` с теми же dev-only значениями, что уже в `docker-compose.yml` (одна пара глаз, не расходящиеся креды между средами локальной разработки).
- `base/` не содержит `Secret`-объектов, **но не свободен от dev-only значений:** `base/keycloak/micromart-realm.json` (копия compose-realm) содержит client secrets и пароли демо-пользователей (`*-dev-only`), и Keycloak берёт client secrets именно из realm, а не из Secret overlay. Локально это допустимо (NFR-SEC-05: значения помечены dev-only), но `overlays/azure` (фаза 7) не может наследовать этот realm — до фазы 7 realm переносится в `overlays/local`, а для Azure импортируется с подстановкой из переменных окружения. *Найдено `security-reviewer` при закрытии фазы (PR-0077).*

### Персистентность

PostgreSQL (по одному на сервис + Keycloak) и Kafka получают `PersistentVolumeClaim` без явного `storageClassName` (используется StorageClass по умолчанию кластера — на Docker Desktop Kubernetes это `standard`, провижнер `rancher.io/local-path`, тот же выбор работает без изменений и в AKS в фазе 7). Redis и Aspire Dashboard — без PVC, как и в compose (кэш и dev-инструмент, потеря данных не критична).

### Миграции и seed

Compose использует `depends_on: condition: service_completed_successfully` для one-off контейнеров (`*-migrator`, `catalog-seeder`) — у Kubernetes Deployment такой примитив ожидания нет. Миграции и seed становятся `Job`-ресурсами. Kustomize не умеет ordering, поэтому `deploy/k8s/deploy-local.sh` применяет overlay целиком (Job'ы и Deployment одновременно), затем ждёт `kubectl wait --for=condition=complete` по Job'ам и `rollout status` по Deployment: пока миграция не прошла, под API не проходит readiness (`/health/ready` проверяет БД) и не получает трафик, а при падении перезапускается — это и есть замена `service_completed_successfully`. *Уточнено при закрытии фазы (PR-0077): исходная конвенция описывала строгий порядок «Job → wait → apply Deployment», реализован порядок через ожидание готовности.* EF Core-миграции и seed уже идемпотентны (PR-0011, PR-0012) — случайный повторный запуск Job не опасен.

### Probes

Все пять .NET-сервисов уже отдают `/health/live` (процесс жив) и `/health/ready` (готов принимать трафик, включая деградацию БД/зависимостей — `Degraded` не валит readiness, см. фазу 4) на порту 8080 — новых эндпоинтов для probes не требуется. `livenessProbe` → `/health/live`, `readinessProbe` → `/health/ready`.

**Kafka (шаг 10, PR-0076):** проверка `kafka-broker-api-versions.sh` запускает **отдельную JVM** на каждый вызов — как readiness (10 с) и liveness (15 с) она давала ~250m CPU постоянно при простаивающем брокере (замер `kubectl top` + `top -H` в контейнере). Полная проверка протокола остаётся только в `startupProbe` (выполняется до первого успеха и больше не запускается), `readinessProbe`/`livenessProbe` — `tcpSocket` на 9092. Тот же healthcheck в `docker-compose.yml` стоит столько же — вне рамок фазы 5, в backlog.

### Rolling update

Цель — rolling update без простоя для stateless HTTP-компонентов на пути запроса: `web`, `gateway`, `catalog-api`, `basket-api`, `order-api`, `inventory-api` (шаг 8, PR-0074); с фазы 6 — и `payment-api` (та же стратегия, admin-API).

- **Стратегия явно:** `RollingUpdate` с `maxSurge: 1`, `maxUnavailable: 0` — новый под поднимается и проходит readiness **до** удаления старого. Для 1–3 реплик дефолт (25%/25%) округляется к тому же, но явная запись не зависит от числа реплик (HPA или ручного) и документирует намерение.
- **Пауза перед SIGTERM:** `lifecycle.preStop.sleep: 5s` (нативное действие kubelet, не `exec sleep` — shell в образе не нужен). Удаление пода из эндпоинтов (Envoy, kube-proxy) и отправка SIGTERM идут **параллельно**; без паузы процесс закрывает listener, пока прокси ещё шлют на него трафик. Пауза входит в `terminationGracePeriodSeconds` (по умолчанию 30 с): после неё остаётся 25 с на штатный shutdown (у `nginx-unprivileged` `STOPSIGNAL SIGQUIT` — graceful). У .NET `HostOptions.ShutdownTimeout` по умолчанию 30 с, т.е. больше остатка: если фоновый сервис зависнет на остановке, под добьёт SIGKILL kubelet, а не таймаут хоста. Сейчас это неважно (остановка укладывается в секунды), но при увеличении паузы или появлении долгих фоновых задач `terminationGracePeriodSeconds` нужно поднимать вместе с ней.
- **Проверка:** ~8 RPS изнутри кластера через Envoy на `GET /api/v1/products` (ниже лимита rate limit 100/10 с одного клиента) во время `kubectl rollout restart`. До изменения (по одному прогону): `gateway` — 2×`502` + 1 обрыв соединения из 637, `web` — 2×`503` из 680, `catalog-api` — 0 из 669 (гонка недетерминирована). После: 5 прогонов (`gateway`×2, `web`×2, `catalog-api`×1), 3372 запроса — ни одного не-`200`.
- **Остаточный риск:** проверен только идемпотентный `GET`. Keep-alive соединение к старому поду, закрываемое после паузы, теоретически может оборвать запрос в полёте; YARP не повторяет неидемпотентные запросы (`POST` в `basket-api`/`order-api`). На замере не проявилось.
- **«Без простоя» — про HTTP, не про фоновую обработку:** у `order-api` (outbox relay) и `inventory-api` (Kafka consumer) rolling update безопасен (идемпотентность, NFR-ARC-04; consumer закрывается штатно и покидает группу), но ребаланс consumer group даёт короткую паузу обработки событий.
- **Вне цели, осознанно:** `postgres-*` и `kafka` — `Recreate` (ReadWriteOnce PVC), простой при обновлении by design; `keycloak`, `redis`, `aspire-dashboard` — одиночки без HA. Rolling update `gateway` без простоя по HTTP, но **разлогинивает** пользователей (сессии BFF в памяти процесса, см. «HPA» ниже).

### Входная точка кластера (Gateway API)

**Изменено до реализации (шаг 6, [ADR-0021](adr/0021-cluster-entry-gateway-api.md)):** исходная конвенция PR-0067 называла ingress-nginx + `Ingress`; ingress-nginx выведен из эксплуатации (EOL с марта 2026, без security-фиксов), поэтому используется **Gateway API** с контроллером **Envoy Gateway**.

- Кластерная инфраструктура (`deploy/k8s/install-cluster-infra.sh`, один раз на кластер, вне Kustomize-приложения — как Aspire Dashboard в фазе 4 не был частью кода сервисов): Envoy Gateway `v1.8.3` официальным `install.yaml` через `kubectl apply --server-side` + `GatewayClass envoy` (`deploy/k8s/cluster/`).
- `overlays/local`: один `Gateway` `micromart` (HTTP :80) и два `HTTPRoute`:
  - `micromart.local` → `Service web` (nginx внутри `web` продолжает проксировать `/api/v1`, `/bff` на Gateway (YARP), как в compose — код `web/` не меняется);
  - `keycloak.micromart.local` → `Service keycloak:8080` — браузер уходит сюда на login redirect (роль `localhost:8081` из compose; урок PR-0069). Management-порт 9000 наружу не выставляется.
- Gateway (YARP) через входную точку напрямую **не** выставляется — строже, чем compose, но точнее NFR-ARC-02 («браузер общается только с одним origin»).
- Цепочка прокси: браузер → Envoy → nginx `web` → Gateway (YARP). Gateway (YARP) доверяет ровно двум хопам `X-Forwarded-For` (`Gateway__TrustedProxyHops=2`, в compose по умолчанию 1): иначе клиентом для rate limiting (NFR-SEC-03) становится IP пода Envoy — проверено вживую до исправления. Ограничение локальной среды: Docker Desktop SNAT-ит трафик с хоста, поэтому все клиенты с этой машины видны как один адрес (`172.18.0.5`) и делят один бюджет rate limit — важно для k6; в AKS (фаза 7) реальный IP клиента сохраняется через `externalTrafficPolicy: Local` на Service Envoy.
- Envoy Gateway публикует свой `Service` типа `LoadBalancer`; Docker Desktop выставляет его на `localhost:80`. Имена хостов — строка в `hosts` (`127.0.0.1 micromart.local keycloak.micromart.local`), её печатает `deploy-local.sh`.

### Ресурсы (requests/limits)

Задаются в `overlays/local` (патчи `resources.yaml`), не в base — значения зависят от среды; в фазе 7 `overlays/azure` задаёт свои по таблице из `docs/runbooks/resource-footprint.md` (шаг 10).

- **`requests` (CPU и память) — у каждого контейнера**, из измерения (`kubectl top` в покое, затем под нагрузкой k6), а не на глаз. Без `requests` HPA не может считать утилизацию, а планировщик не знает, сколько места занимает под.
- **Лимит памяти — у каждого контейнера Deployment:** защита узла от утечки. Для .NET он же задаёт потолок GC heap (по умолчанию 75% лимита контейнера), для JVM (Kafka, Keycloak) — размер heap по умолчанию, поэтому лимит для них подбирается с запасом над измеренным.
- **Лимита CPU нет** (осознанно): CFS-троттлинг при исчерпании квоты проявляется как всплески латентности — ровно p95 из NFR-PERF-01. Справедливость между подами обеспечивают `requests`.
- Job'ы миграций/seed — без ресурсов (класс QoS BestEffort): одноразовые и короткие, планируются без проблем при отсутствии `LimitRange`, но при нехватке памяти на узле вытесняются первыми — приемлемо, Job перезапустится (миграции и seed идемпотентны).
- Замер — **с уже выставленными лимитами**: лимит меняет поведение рантайма (потолок GC heap у .NET, heap JVM Keycloak как % лимита), замер «до лимитов» завышал потребление до 2 раз.

### HPA

`HorizontalPodAutoscaler` (`autoscaling/v2`, по CPU, цель 70% от `requests`, 1–3 реплики) — на `catalog-api` и `basket-api` (`inventory-api` — до фазы 6, см. ниже); не на PostgreSQL/Kafka/Keycloak/Redis (stateful или singleton — горизонтальное масштабирование для них вне рамок этой фазы). Метрики — `metrics-server` `v0.9.0` (Docker Desktop Kubernetes не ставит его по умолчанию — ставится `install-cluster-infra.sh` декларативно из `deploy/k8s/cluster/metrics-server/`; только локально нужен флаг `--kubelet-insecure-tls`, т.к. самоподписанный сертификат kubelet в kind-кластере не содержит IP узла).

**Балансировка до новых реплик (шаг 10, PR-0076):** Gateway (YARP) держит keep-alive соединения к `Service` API, а kube-proxy балансирует **соединения**, не запросы — под постоянной нагрузкой соединения никогда не простаивают и остаются на подах, существовавших до scale-up. Замер при k6 100 RPS: после 1→3 все 4 соединения Gateway на старом поде (192m CPU), на новых — 0 (14–19m, только probes). HPA добавлял реплики, но трафик на них не шёл. Решение владельца: `Gateway:UpstreamConnectionLifetimeSeconds` (по умолчанию 30) → `PooledConnectionLifetime` у `SocketsHttpHandler` YARP: соединение старше этого срока не переиспользуется, новое kube-proxy распределяет по всем готовым подам — новая реплика получает трафик не позже чем через 30 с. Цена — одно новое TCP-соединение на пул раз в 30 с. **Проверено вживую, и с оговоркой:** соединения теперь переходят между подами (замеры через 40 и 85 с после scale-up: 1/0/2 → 0/4/0 соединений), но при 100 RPS и ~3 мс латентности YARP почти всё время использует одно активное соединение — трафик **целиком** перескакивает с пода на под раз в ~30 с (CPU 135/15/61m → 2/193/36m). В среднем за время нагрузка распределяется (это и видит HPA), в каждый момент — нет. Поштучная балансировка — через headless `Service` + DNS-destinations YARP или service mesh — в backlog; для NFR-PERF-01 не нужна (один под держит 100 RPS при ~190m и p95 5 мс).

**Без HPA, ровно 1 реплика** (PR-0073, оба пункта в backlog roadmap):

- **`order-api`** (решение владельца): `OutboxRelayService` выбирает неотправленные сообщения без блокировки, две реплики отправили бы одни и те же события — корректность сохраняется (at-least-once + идемпотентные потребители, NFR-ARC-04), но дубли стали бы нормой. Снимается конкурентным relay (`FOR UPDATE SKIP LOCKED`).
- **`inventory-api`** (решение владельца, фаза 6, PR-0081): с фазы 6 публикует `reservation.*` через такой же `OutboxRelayService` — правило то же, что у `order-api`. HPA снят; потеря нулевая: при одной партиции входного топика (с оркестрации — `inventory.commands.v1`, ADR-0022) лишние реплики-потребители всё равно простаивали, а HTTP-нагрузка на Inventory — только админская. Снимается тем же конкурентным relay.
- **`payment-api`** (фаза 6, шаг 6): с самого начала тот же `OutboxRelayService` (`payment.*`) — то же правило, HPA не было никогда.
- **`gateway`** (находка `code-reviewer`): BFF-сессии хранятся в памяти процесса (`InMemoryTicketStore`, ADR-0014), ключи DataProtection у каждого пода свои — запрос на другую реплику теряет сессию, OIDC-callback может не пройти. Следствие и для шага 8: даже rolling update единственной реплики разлогинивает всех пользователей. Снимается хранилищем сессий в Redis + общими ключами DataProtection. `basket-api` (ежедневная очистка идемпотентна) масштабируется безопасно.

### Нагрузочный тест (k6)

Цель — NFR-PERF-01 дословно: список каталога (`GET /api/v1/products`), p95 < 300мс при 100 RPS, локально. Попутно — HPA `catalog-api` масштабируется под этой нагрузкой.

**Изменено до реализации (шаг 9, PR-0075, решение владельца):** исходная конвенция «k6 с хоста против `micromart.local`» несовместима с NFR-SEC-03: rate limit Gateway — 100 запросов / 10 с **на клиента** (≤10 RPS с одного IP), а Docker Desktop SNAT-ит весь трафик с хоста в один адрес — ~90% ответов были бы `429`. Лимит не ослабляется и не обходится: 100 RPS моделируются как нагрузка **от многих клиентов**.

- **Распределённый k6 внутри кластера:** Indexed `Job` из 12 подов `grafana/k6:2.3.0`, каждый — `constant-arrival-rate` ~8.3 RPS (не больше 84 запросов на окно лимита из 100), в сумме 100 RPS. У каждого пода свой IP → своя корзина rate limit (проверено вживую в PR-0072). Путь полный: Envoy (Service Envoy Gateway по ClusterIP, `Host: micromart.local`) → `web` → `gateway` → `catalog-api`; не входит только SNAT Docker Desktop на хосте.
- **Отдельный namespace `loadtest`** — k6 не часть приложения (не в Kustomize-overlay) и не должен попадать в замеры ресурсов `micromart` (шаг 10); удаляется целиком после прогона.
- **Синхронный старт:** все поды ждут общий момент `START_AT` (эпоха, задаётся скриптом запуска с запасом 90 с на pull образа), иначе в начале и в конце прогона суммарная нагрузка меньше 100 RPS. `START_AT` берётся по часам хоста, а сравнивается по часам VM Docker Desktop — скрипт замеряет расхождение и предупреждает, если оно больше 2 с.
- **Точный p95 по всем подам:** перцентили не складываются, поэтому каждый под пишет сырые замеры (`--out csv` в stdout), скрипт собирает их из логов подов и считает p50/p95/p99 (nearest-rank), долю не-`200` (включая сетевые ошибки со статусом 0 и `429`) и число запросов по объединённой выборке. Пороги k6 в подах не задаются — вердикт выносится только по агрегату.
- **Вердикт (код выхода 0/1):** PASS, если p95 < 300 мс, ошибок < 1% **и** нагрузка удержана — запросов не меньше 95% от 100 RPS × длительность (иначе k6 пропускал итерации, и прогон шёл ниже целевого RPS).
- **Запуск:** `deploy/k8s/k6/run-load-test.sh [секунды]` (по умолчанию 180); один прогон за раз — namespace от прошлого прогона удаляется в начале. При сбое прогона namespace сохраняется для разбора логов подов.
- **Файлы:** `deploy/k8s/k6/catalog-list.js` (сценарий), `deploy/k8s/k6/job.yaml` (Job), `deploy/k8s/k6/run-load-test.sh` (namespace и ConfigMap → Job → ожидание → агрегат + наблюдение за HPA и снимок `kubectl top` под нагрузкой).
- **Ограничение:** k6, Envoy и система под нагрузкой делят CPU одного узла — это замер конкретной локальной среды, а не предсказание для AKS; перенос на фазу 7 — через повторный прогон там.

## Definition of Done (для задачи)

- [ ] Требование или ADR, на которые опирается задача, существуют и актуальны
- [ ] Контракт (OpenAPI или схема события) обновлён до кода
- [ ] Тесты написаны, все зелёные, покрытие ≥ 80%
- [ ] Нет секретов, отладочного вывода и закомментированного кода
- [ ] Ревью выполнено (агент `code-reviewer` + владелец проекта), CRITICAL/HIGH замечания закрыты
- [ ] Для кода с аутентификацией, вводом пользователя, БД или внешними вызовами выполнен `security-reviewer`
- [ ] Документация синхронизирована с кодом
- [ ] Для Azure-связанных изменений выполнен cost pre-flight

## Definition of Done (для фазы)

Выполнены критерии выхода из [02-roadmap.md](02-roadmap.md), обновлены документы и глоссарий, записаны выводы обучения (что узнали, что удивило) в конце файла фазы или в ADR.

## Рабочий цикл с Claude

1. Обсуждаем и обновляем документ (требование, ADR, контракт).
2. Claude пишет тесты, затем код небольшими шагами.
3. Claude объясняет неочевидные решения; вы задаёте вопросы.
4. Совместное ревью: diff читаем вместе, замечания правим сразу.
5. Коммит и переход к следующему шагу.

## Локальное окружение

Обязательное: Docker Desktop, .NET SDK (LTS), Node.js LTS, Git. С фазы 5: `kubectl` (идёт с Docker Desktop, версия проверена — 1.36.1 с встроенным Kustomize 5.8.1), Kubernetes включён в настройках Docker Desktop, Envoy Gateway (ADR-0021) и `metrics-server` ставятся в кластер скриптом `deploy/k8s/install-cluster-infra.sh` (не через Kustomize-манифесты приложения — кластерная инфраструктура, не MicroMart). k6 на хост ставить не нужно — он запускается образом `grafana/k6` внутри кластера (`deploy/k8s/k6/run-load-test.sh`). Azure CLI и Bicep ставятся только перед фазой 7.
