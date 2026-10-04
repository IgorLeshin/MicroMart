# Ручная проверка MicroMart через браузер (фаза 6.1)

Статус: Draft · Обновлено: 2026-10-04

Пошаговый прогон сценариев саги из [08-ui-for-manual-testing.md](../08-ui-for-manual-testing.md#сценарии-ручной-проверки) на локальном кластере: что нажать, что должно получиться в UI и где это увидеть в телеметрии. Для обучения: каждый сценарий — повод открыть трейс и посмотреть, как заказ проходит через Order, Inventory и Payment по Kafka.

Пройден целиком 2026-10-04 (PR-0098, при закрытии фазы 6.1): все семь сценариев через браузер, трейсы каждого найдены в Aspire Dashboard; ожидаемое ниже записано по этому прогону.

## Подготовка

1. Кластер поднят: `deploy/k8s/deploy-local.sh` (Docker Desktop Kubernetes, контекст `docker-desktop`). Только локально, затрат нет. Если менялся только `web`, достаточно пересобрать его образ:

   ```bash
   docker build -f web/Dockerfile -t localhost:5000/micromart/web:local . && docker push localhost:5000/micromart/web:local
   kubectl -n micromart rollout restart deployment/web
   ```

2. В `hosts`: `127.0.0.1 micromart.local keycloak.micromart.local`.
3. Aspire Dashboard (телеметрия, [ADR-0019](../adr/0019-local-telemetry-backend.md)) — в отдельном терминале:

   ```bash
   kubectl -n micromart port-forward svc/aspire-dashboard 18888:18888
   ```

   и открыть `http://localhost:18888` (локально без входа).
4. Два окна браузера (обычное и инкогнито — разные сессии BFF):

   | Окно | Пользователь | Пароль | Зачем |
   |------|--------------|--------|-------|
   | admin | `admin1` | `admin1-dev-only` | остаток, Dev tools, «All orders», завершение |
   | покупатель | `customer1` | `customer1-dev-only` | корзина, оформление, «My orders», отмена |

   Пароли — только для локальных стендов (realm `deploy/compose/keycloak/micromart-realm.json`).

5. **Прогрев после перезапуска подов.** Потребители Kafka после рестарта подхватывают топики только при обновлении метаданных (до 5 минут, PR-0093, backlog). Если сага «стоит» в `Created`/`Confirmed` сразу после развёртывания — подождать, а не искать ошибку; первый заказ после рестарта лучше делать в сценарии «Успех».

## Как смотреть телеметрию

- **Traces:** оформление — трейс `POST /api/v1/orders/{**catch-all}` (Gateway → Order). Дальше **каждый шаг саги — свой трейс** с корнем `<topic> publish` в отправителе (его шлёт relay outbox по таймеру, вне контекста запроса), а span получателя `<topic> process` с запросами к его БД — **внутри** этого трейса, дочерним (`traceparent` в заголовке Kafka), а не отдельным трейсом. Фильтр списка Traces ищет только по корням: вводить `publish` (или имя топика), а `process` ничего не найдёт. Цепочка заказа по времени: `inventory.commands.v1 publish` (reserve) → `inventory.reservation.v1 publish` (ответ) → `payments.commands.v1 publish` (charge) → `payments.payment.v1 publish` (ответ) и т. д. ([07, «Команды и ответы»](../07-order-saga.md#команды-и-ответы)). Длительность трейса — время до конца обработки получателем: у charge в режиме `Timeout` это ~30 с попыток Polly.
- **Structured logs:** фильтр по ресурсу и уровню; `traceId` из ProblemDetails ошибки в UI ищется здесь же.
- **Админская страница заказа** (`/admin/orders/:id`) — то же с другой стороны: заказ, состояние саги (`state`, `releasePending`, `refundPending`), резерв и платёж; обновляется сама, пока сага не финальная.

## Сценарии

Перед каждым сценарием (окно admin): **Admin** → строка товара → «New stock» → **Set**; **Dev tools** → режим → **Save**, строка «In effect: …» подтверждает режим. Покупатель: карточка товара → **Add to basket** → **Basket (N)** → **Place order** → страница заказа.

| # | Сценарий | Подготовка (admin) | Действие (покупатель) | Ожидаемо в UI | В телеметрии |
|---|----------|--------------------|-----------------------|----------------|--------------|
| 1 | Успех | остаток ≥ количества, `Succeed` | оформить | `Created` → `Confirmed` → `Paid` сами; admin: **All orders** → фильтр `Paid` → заказ → **Complete order** → заказ и сага `Completed` | `POST /orders`; `reserve-stock` → `reservation.created`, `charge-payment` → `payment.succeeded` |
| 2 | Нехватка остатков | остаток меньше количества (например, 1 при количестве 2) | оформить | `Cancelled (OutOfStock)`; admin: сага `Rejected`, «No reservation», «No payment» | `reservation.rejected` в `inventory.reservation.v1`; `charge-payment` не отправлялся, компенсаций нет |
| 3 | Отказ оплаты | `Decline` | оформить | `Cancelled (PaymentFailed)`; admin: платёж `Failed (Declined)`, резерв `Released`, сага `Compensated` | `payment.failed`, затем `release-reservation` → `reservation.released` |
| 4 | Таймаут провайдера | `Timeout` | оформить | через ~30 с `Cancelled (PaymentFailed)`; admin: платёж `Failed (ProviderTimeout)`, резерв `Released`, сага `Compensated` | трейс `payments.commands.v1 publish` длится ~30 с — попытки Polly (4 по 5 с с backoff); затем `payment.failed` и `release-reservation` |
| 5 | Отмена до оплаты | `Timeout` | оформить и в течение ~30 с, пока `Confirmed`, нажать **Cancel order** | `Cancelled (CustomerRequest)`; резерв `Released`. Пока списание идёт: сага `Compensating` («payment.refunded not received yet»), платёж «No payment yet» — Payment сохраняет платёж только после ответа провайдера. Через ~15–30 с: платёж `Failed (ProviderTimeout)`, сага `Compensated` | гонка компенсации и прямого шага ([07, «Гонки»](../07-order-saga.md#гонки)): трейс `refund-payment` длится, пока он ждёт за списанием в той же партиции; ответ `payment.refunded` с `outcome` `NothingToRefund` |
| 6 | Отмена после оплаты | `Succeed` | дождаться `Paid`, **Cancel order** | `Cancelled (CustomerRequest)`; admin: платёж `Refunded`, резерв `Released`, сага `Compensated` | `refund-payment` и `release-reservation`, ответы `payment.refunded`/`reservation.released` |
| 7 | Дедлайн саги | см. ниже | оформить | через таймаут `Cancelled (Timeout)`; сага `Compensating` с «payment.refunded not received yet», резерв `Released`; после запуска payment-api — сага `Compensated`, платёж `Refunded` | Structured logs `order-api`: «Saga deadline cancelled … overdue order(s)», затем гонка и предупреждение о затянувшейся компенсации (см. ниже) |

После сценариев 3–5 вернуть **Dev tools** → `Succeed` — иначе следующий заказ тоже не оплатится.

### Сценарий 7: дедлайн саги

Меняет развёртывание (только локальный кластер); по умолчанию дедлайн — 5 минут, поиск просроченных — каждые 15 с.

```bash
# короче дедлайн, чтобы не ждать 5 минут (перезапустит order-api)
kubectl -n micromart set env deployment/order-api Order__Saga__Timeout=00:01:00
kubectl -n micromart rollout status deployment/order-api
# Payment недоступен: charge-payment копится в Kafka
kubectl -n micromart scale deployment/payment-api --replicas=0
```

Оформить заказ (остаток есть). Через 60–75 с (дедлайн плюс до 15 с до очередного поиска): `Cancelled (Timeout)`, резерв `Released`, сага `Compensating` с «refund-payment sent, payment.refunded not received yet» — ответа на `refund-payment` нет, Payment выключен. Затем:

```bash
kubectl -n micromart scale deployment/payment-api --replicas=1
# вернуть дедлайн по умолчанию
kubectl -n micromart set env deployment/order-api Order__Saga__Timeout-
```

Payment обработает накопленные команды по порядку: `charge-payment` к уже отменённому заказу (списание проходит) и `refund-payment` (возврат); сага — `Compensated`, платёж — `Refunded`, отметка «not received yet» исчезает. В Structured logs `order-api` (фильтр `saga`) видно всю историю: «Saga deadline cancelled {Count} overdue order(s) (FR-ORD-07)»; «{EventType} for order {OrderId} ignored: saga is {SagaState} (docs/07 races)» — опоздавший `payment.succeeded` к компенсируемой саге; Warning «Saga of order … still compensating (release pending…, refund pending…)» — детектор затянувшихся компенсаций, пока Payment был выключен (значения плейсхолдеров — в деталях записи). Перезапуск payment-api сбрасывает режим fake-провайдера на значение из конфигурации — проверить на **Dev tools**. Учесть прогрев потребителей после рестарта (раздел «Подготовка», п. 5).

## Если что-то не так

| Симптом | Где смотреть |
|---------|--------------|
| Заказ долго в `Created`/`Confirmed` сразу после развёртывания | прогрев потребителей Kafka (п. 5 подготовки); логи `order-api`, `inventory-api`, `payment-api` — `Unknown topic or partition` |
| Ошибка в UI с текстом «Something went wrong» | `5xx`: `traceId` из ответа (вкладка Network) → Structured logs |
| `429` | rate limit Gateway (100 запросов за 10 с на IP; оба окна браузера — один IP; каждая полная загрузка страницы — 3–5 запросов шапки, админская страница заказа опрашивает 4 чтения раз в 2 с) — подождать 10 с |
| Окно вдруг разлогинено («Log in to …», «Admin access required.») | тем же пользователем входили/выходили в другом месте — например, E2E (`auth.spec.ts` выходит `customer1`); войти заново |
| Нет ссылки **Dev tools** | переключатель fake-провайдера выключен в этой среде (`Payment__FakeProvider__AllowRuntimeOverride`) — так и должно быть вне локальных стендов |
