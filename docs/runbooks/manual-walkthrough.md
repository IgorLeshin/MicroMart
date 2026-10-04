# Ручная проверка MicroMart через браузер (фаза 6.1)

Статус: Draft · Обновлено: 2026-10-04

Пошаговый прогон сценариев саги из [08-ui-for-manual-testing.md](../08-ui-for-manual-testing.md#сценарии-ручной-проверки) на локальном кластере: что нажать, что должно получиться в UI и где это увидеть в телеметрии. Для обучения: каждый сценарий — повод открыть трейс и посмотреть, как заказ проходит через Order, Inventory и Payment по Kafka.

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

- **Traces:** фильтр по ресурсу (`order-api`, `inventory-api`, `payment-api`) или поиск по `orderId` в атрибутах. Оформление — трейс `POST /api/v1/orders` от Gateway до Order. Команды и ответы саги — **отдельные** трейсы: `<topic> publish` в отправителе и `<topic> process` в получателе (`inventory.commands.v1`, `payments.commands.v1`, `inventory.reservation.v1`, `payments.payment.v1`), связанные ссылкой (span link), а не одним деревом ([07, «Команды и ответы»](../07-order-saga.md#команды-и-ответы)).
- **Structured logs:** фильтр по ресурсу и уровню; `traceId` из ProblemDetails ошибки в UI ищется здесь же.
- **Админская страница заказа** (`/admin/orders/:id`) — то же с другой стороны: заказ, состояние саги (`state`, `releasePending`, `refundPending`), резерв и платёж; обновляется сама, пока сага не финальная.

## Сценарии

Перед каждым сценарием (окно admin): **Admin** → строка товара → «New stock» → **Set**; **Dev tools** → режим → **Save**, строка «In effect: …» подтверждает режим. Покупатель: карточка товара → **Add to basket** → **Basket (N)** → **Place order** → страница заказа.

| # | Сценарий | Подготовка (admin) | Действие (покупатель) | Ожидаемо в UI | В телеметрии |
|---|----------|--------------------|-----------------------|----------------|--------------|
| 1 | Успех | остаток ≥ количества, `Succeed` | оформить | `Created` → `Confirmed` → `Paid` сами; admin: **All orders** → фильтр `Paid` → заказ → **Complete order** → заказ и сага `Completed` | `POST /orders`; `reserve-stock` → `reservation.created`, `charge-payment` → `payment.succeeded` |
| 2 | Нехватка остатков | остаток меньше количества (например, 1 при количестве 2) | оформить | `Cancelled (OutOfStock)`; admin: сага `Rejected`, «No reservation», «No payment» | `reservation.rejected` в `inventory.reservation.v1`; `charge-payment` не отправлялся, компенсаций нет |
| 3 | Отказ оплаты | `Decline` | оформить | `Cancelled (PaymentFailed)`; admin: платёж `Failed (Declined)`, резерв `Released`, сага `Compensated` | `payment.failed`, затем `release-reservation` → `reservation.released` |
| 4 | Таймаут провайдера | `Timeout` | оформить | через ~30 с `Cancelled (PaymentFailed)`; платёж `Failed (ProviderTimeout)` | в трейсе `payment-api` — попытки Polly (4 по 5 с с backoff) |
| 5 | Отмена до оплаты | `Timeout` | оформить и в течение ~30 с, пока `Confirmed`, нажать **Cancel order** | `Cancelled (CustomerRequest)`; резерв `Released`; сага `Compensated` | гонка компенсации и прямого шага ([07, «Гонки»](../07-order-saga.md#гонки)): `payment.refunded` с `outcome` `NothingToRefund` |
| 6 | Отмена после оплаты | `Succeed` | дождаться `Paid`, **Cancel order** | `Cancelled (CustomerRequest)`; admin: платёж `Refunded`, резерв `Released`, сага `Compensated` | `refund-payment` и `release-reservation`, ответы `payment.refunded`/`reservation.released` |
| 7 | Дедлайн саги | см. ниже | оформить | через таймаут `Cancelled (Timeout)`; сага `Compensating` с `refundPending`; после запуска payment-api — `Compensated` | лог `SagaDeadlineService`; `releasePending`/`refundPending` на админской странице |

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

Оформить заказ (остаток есть). Через ~1 минуту: `Cancelled (Timeout)`, сага `Compensating` с `refundPending` (ответа на `refund-payment` нет — Payment выключен). Затем:

```bash
kubectl -n micromart scale deployment/payment-api --replicas=1
# вернуть дедлайн по умолчанию
kubectl -n micromart set env deployment/order-api Order__Saga__Timeout-
```

Payment обработает накопленные команды: `charge-payment` к уже отменённому заказу и `refund-payment`; сага — `Compensated`, на админской странице обе отметки «not received yet» исчезают. Перезапуск payment-api сбрасывает режим fake-провайдера на значение из конфигурации — проверить на **Dev tools**. Учесть прогрев потребителей после рестарта (раздел «Подготовка», п. 5).

## Если что-то не так

| Симптом | Где смотреть |
|---------|--------------|
| Заказ долго в `Created`/`Confirmed` сразу после развёртывания | прогрев потребителей Kafka (п. 5 подготовки); логи `order-api`, `inventory-api`, `payment-api` — `Unknown topic or partition` |
| Ошибка в UI с текстом «Something went wrong» | `5xx`: `traceId` из ответа (вкладка Network) → Structured logs |
| `429` | rate limit Gateway (100 запросов за 10 с на IP; оба окна браузера — один IP) — подождать 10 с |
| Нет ссылки **Dev tools** | переключатель fake-провайдера выключен в этой среде (`Payment__FakeProvider__AllowRuntimeOverride`) — так и должно быть вне локальных стендов |
