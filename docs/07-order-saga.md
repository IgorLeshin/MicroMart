# 07. Сага заказа

Статус: Draft · Обновлено: 2026-10-01

Как заказ становится согласованным между Order, Inventory и Payment (фаза 6, [ADR-0010](adr/0010-saga-later-choreography-first.md)). Сначала **хореография** — этот документ описывает её; затем **оркестрация** (подход — ADR-0022, принимается перед шагом оркестрации) и письменное сравнение в конце документа.

Требования: FR-ORD-02/05/06/07, FR-INV-02/03, FR-PAY-01/02. Правила событий — [06-api-and-event-conventions.md](06-api-and-event-conventions.md).

## Сценарии и итоговое состояние

Фаза закрывается, когда каждый сценарий заканчивается **согласованным** состоянием: статус заказа, резерв и платёж не противоречат друг другу.

| Сценарий | Заказ | Резерв (Inventory) | Платёж (Payment) |
|----------|-------|--------------------|------------------|
| Успех | `Paid` (→ `Completed` админом) | `Reserved` | `Succeeded` |
| Нехватка остатков | `Cancelled` (`OutOfStock`) | нет (ничего не списано) | нет |
| Отказ оплаты | `Cancelled` (`PaymentFailed`) | `Released` | `Failed` |
| Таймаут провайдера оплаты | `Cancelled` (`PaymentFailed`) | `Released` | `Failed` (`ProviderTimeout`) |
| Таймаут саги (сервис не ответил) | `Cancelled` (`Timeout`) | `Released` или нет | нет / `Refunded` |
| Отмена покупателем до оплаты | `Cancelled` (`CustomerRequest`) | `Released` | нет |
| Отмена покупателем после оплаты | `Cancelled` (`CustomerRequest`) | `Released` | `Refunded` |

## Хореография: поток событий

Координатора нет: каждый сервис реагирует на чужие события и публикует свои через transactional outbox (NFR-ARC-03). Команды по HTTP есть только на входе (оформление, отмена, завершение) — между сервисами в саге только события.

```mermaid
sequenceDiagram
    participant O as Order
    participant I as Inventory
    participant P as Payment
    O->>O: POST /orders → Created
    O-->>I: order.created
    alt остатков хватает
        I-->>O: reservation.created
        O->>O: Confirmed
        O-->>P: order.confirmed (сумма)
        alt провайдер принял
            P-->>O: payment.succeeded
            O->>O: Paid
        else отказ / таймаут провайдера
            P-->>O: payment.failed
            O->>O: Cancelled (PaymentFailed)
            O-->>I: order.cancelled → резерв снят
        end
    else не хватает хотя бы одной позиции
        I-->>O: reservation.rejected
        O->>O: Cancelled (OutOfStock)
        O-->>I: order.cancelled (резерва нет — no-op)
    end
```

## Топики и события

Все ключи сообщений — `orderId` (порядок событий одного заказа внутри топика). `correlationId` = `orderId` во всех событиях саги; `causationId` = `eventId` события, которое вызвало это.

| Топик | Издатель | Событие | `data` | Потребители |
|-------|----------|---------|--------|-------------|
| `orders.order.v1` | Order | `order.created` (есть) | `orderId`, `userId`, `items[productId, quantity]` | Inventory: резерв |
| `orders.order.v1` | Order | `order.confirmed` | `orderId`, `userId`, `totalAmount` | Payment: списание |
| `orders.order.v1` | Order | `order.cancelled` | `orderId`, `reason` | Inventory: снять резерв; Payment: возврат, если оплачено |
| `inventory.reservation.v1` | Inventory | `reservation.created` | `orderId`, `items[productId, quantity]` | Order: → `Confirmed` |
| `inventory.reservation.v1` | Inventory | `reservation.rejected` | `orderId`, `shortages[productId, requested, available]` | Order: → `Cancelled` |
| `payments.payment.v1` | Payment | `payment.succeeded` | `orderId`, `paymentId`, `amount` | Order: → `Paid` |
| `payments.payment.v1` | Payment | `payment.failed` | `orderId`, `paymentId`, `reason` | Order: → `Cancelled` |

Не публикуются (нет потребителя, YAGNI): `order.paid`, `order.completed`, `reservation.released`, `payment.refunded`. Возврат и снятие резерва видны через admin-API своих сервисов. Если потребитель появится — событие добавляется без ломки (новый `eventType` в том же топике).

**Неизвестный `eventType` пропускается.** В `orders.order.v1` теперь три типа, и каждый потребитель видит все. Потребитель диспетчеризует по `eventType`, а тип, который он не обрабатывает, подтверждает (commit offset) без действия. До фазы 6 это было не так: `OrderCreatedEventParser` не читает `eventType`, и `order.confirmed` с полем `items` списал бы остаток второй раз. Поэтому диспетчеризация вводится **до** публикации первого нового типа.

## Order: машина состояний

| Из | Триггер | В | Публикует |
|----|---------|---|-----------|
| `Created` | `reservation.created` | `Confirmed` | `order.confirmed` |
| `Created` | `reservation.rejected` | `Cancelled` (`OutOfStock`) | `order.cancelled` |
| `Confirmed` | `payment.succeeded` | `Paid` | — |
| `Confirmed` | `payment.failed` | `Cancelled` (`PaymentFailed`) | `order.cancelled` |
| `Created`, `Confirmed` | дедлайн саги (FR-ORD-07) | `Cancelled` (`Timeout`) | `order.cancelled` |
| `Created`, `Confirmed`, `Paid` | `POST /orders/{id}/cancel` (FR-ORD-06) | `Cancelled` (`CustomerRequest`) | `order.cancelled` |
| `Paid` | `POST /orders/{id}/complete`, админ (FR-ORD-05) | `Completed` | — |

- Любой переход в `Cancelled` публикует `order.cancelled` — единообразно, даже когда компенсировать нечего: потребитель сам знает, есть ли у него что откатывать.
- Событие, которое пришло в заказ в неподходящем статусе (например, `payment.succeeded` после отмены по таймауту), **игнорируется** с записью в лог, а не считается ошибкой: компенсацию сделает другая сторона (см. гонки ниже).
- HTTP-переход из недопустимого статуса — `409 Conflict` (ProblemDetails, `code: order.status.invalid_transition`). Повтор уже выполненного перехода (отмена `Cancelled`, завершение `Completed`) — `200` с текущим состоянием и без нового события: клиент, повторивший запрос после сетевого сбоя, не должен получать ошибку.
- `cancellationReason` хранится в заказе и отдаётся в API (`OutOfStock`, `PaymentFailed`, `Timeout`, `CustomerRequest`).
- Переход и запись в outbox — одна транзакция. Строка заказа защищена токеном конкурентности (`xmin`): потребитель событий, фоновый дедлайн и HTTP-отмена работают в одном процессе параллельно, и проигравший перечитывает заказ и проверяет статус заново.

## Inventory: резервы

- `Stock.Quantity` — **доступный** остаток (то, что можно зарезервировать). `PUT /stock/{productId}` по-прежнему задаёт его абсолютно и не трогает резервы.
- `Reservation` (ключ `orderId`): позиции и статус `Reserved` → `Released`.
- `order.created`: резерв **всё или ничего** в одной транзакции. Если хоть одной позиции не хватает (товара без записи остатка — тоже, его остаток считается 0), ничего не меняется и публикуется `reservation.rejected` (FR-INV-03). Иначе остатки уменьшаются, создаётся `Reservation`, публикуется `reservation.created` (FR-INV-02).
- `order.cancelled`: если есть `Reserved`-резерв — остатки возвращаются, статус `Released`. Нет резерва или уже `Released` — no-op.
- Резерв оплаченного/завершённого заказа так и остаётся `Reserved`: доставка не моделируется (FR-ORD-05), товар считается ушедшим.
- Конкурентность: не «прочитать → вычесть → записать» без защиты. Выбрана **пессимистичная блокировка строк** — `SELECT … FROM stocks WHERE product_id = ANY(…) ORDER BY product_id FOR UPDATE` в той же транзакции, что и запись (шаг 4, PR-0081). Первоначальный набросок — условный `UPDATE … WHERE quantity >= n` — отвергнут: `reservation.rejected` должен содержать **точный** `available` по каждой нехватающей позиции, а условный `UPDATE` говорит только «не получилось»; повторное чтение после отката уже может показать другие числа. Блокировка держит прочитанные значения верными до commit; `ORDER BY product_id` — единый порядок захвата, поэтому два заказа с общими товарами не взаимоблокируются. Конкурирующий `PUT /stock` ждёт commit и затем перезаписывает абсолютное значение. Сейчас у `orders.order.v1` одна партиция (`num.partitions=1` — умолчание брокера, проверено вживую), и два резерва параллельно не идут, но блокировка нужна из-за `PUT /stock` и на случай роста числа партиций. Интеграционный тест «10 параллельных заказов на 5 единиц» без `FOR UPDATE` падает (продаётся больше, чем есть), с ним — ровно 5 резервов.
- Сначала берётся **advisory-блокировка заказа** (`pg_advisory_xact_lock` по хэшу `orderId`, до commit), потом строки остатков. Без неё два события одного заказа с разными `eventId` (например, при перекрытии потребителей во время ребаланса) читали один и тот же статус резерва — тест «8 параллельных отмен» возвращал единицы 8 раз. Блокировка строки `reservations` не подходит: до первого резерва строки нет. Порядок захвата везде один (заказ → остатки по `product_id`), взаимоблокировок нет.
- **Битое событие** (нет `eventId`/`orderId`/`items`, `Guid.Empty`, `quantity <= 0`, переполнение суммы) — не бизнес-отказ, а ошибка издателя: обработчик бросает исключение, сообщение после повторов уходит в DLQ, `reservation.*` не публикуется. Заказ не зависает навсегда: его отменит дедлайн саги (FR-ORD-07), и пришедший `order.cancelled` для Inventory — no-op. Пустой `eventId` отвергается явно: иначе он попал бы в `processed_messages` и все следующие сообщения без id молча считались бы дублями.
- Повторный `order.created` для заказа, у которого уже есть резерв, ничего не публикует: первое `reservation.created` уже в outbox и будет доставлено (at-least-once).
- Остаток защищён и в БД: `CHECK (quantity >= 0)` на `stocks`, `CHECK (quantity > 0)` на `reservation_items`; возврат резерва — `checked`-сложение (админ мог выставить остаток около `int.MaxValue`).
- `inventory-api` — **ровно 1 реплика, без HPA** (решение владельца, шаг 4): у него теперь такой же outbox relay, как у `order-api`, и то же правило (docs/04 «HPA»).
- FR-INV-04 (безусловное уменьшение) заменяется этой логикой.

## Payment: fake-провайдер и возвраты

- Новый сервис по [ADR-0017](adr/0017-service-structure-and-dotnet-stack.md), своя БД `postgres-payment`. `Payment` (уникален по `orderId`): сумма, статус `Succeeded` / `Failed` / `Refunded`, причина отказа.
- `order.confirmed` → вызов провайдера → `payment.succeeded` или `payment.failed`. Повторное событие по тому же `orderId` не списывает второй раз (уникальность + `processed_messages`).
- `order.cancelled` → если платёж `Succeeded`, вызов возврата у провайдера, статус `Refunded` (FR-PAY-02); иначе no-op.
- **Fake-провайдер (FR-PAY-01)** — внутрипроцессная реализация `IPaymentProvider`, режимы: `Succeed`, `Decline`, `Timeout` (ответ дольше таймаута Polly), `Random` (временная ошибка с вероятностью `FailureRate`; Polly повторяет, поэтому часть случаев всё же заканчивается успехом).
  - Режим по умолчанию — переменная окружения `Payment__FakeProvider__Mode`.
  - Переключение на лету — `PUT /fake-provider` (только `admin`), включается флагом `Payment__FakeProvider__AllowRuntimeOverride=true` (только `overlays/local` и compose); по умолчанию эндпоинт отвечает `404`. Нужен E2E, чтобы прогнать все сценарии на одном стенде без перезапусков.
  - Вызов обёрнут в Polly (таймаут + ретраи, параметры как у HTTP-вызовов фазы 4). Исчерпание ретраев → `payment.failed` с `reason: ProviderTimeout` / `ProviderError`.
  - **Упрощение:** у настоящего провайдера таймаут — это *неизвестный* исход (деньги могли списаться), и его выясняют запросом статуса по ключу идемпотентности. Fake гарантирует, что при таймауте списания не было, поэтому мы сразу считаем платёж неуспешным.
- `GET /payments/{orderId}` (только `admin`) — посмотреть платёж; через него E2E проверяет возврат.

## Таймауты

Два разных таймаута — не путать:

1. **Таймаут провайдера** — внутри Payment, Polly. Превращается в обычный `payment.failed`.
2. **Дедлайн саги (FR-ORD-07)** — у хореографии нет координатора, который заметит, что ответ так и не пришёл (Inventory или Payment лежат, сообщение застряло в DLQ). Владелец этого таймера — Order как владелец заказа: фоновая служба раз в `Order__Saga__SweepInterval` (по умолчанию 15 с) переводит заказы в `Created`/`Confirmed` старше `Order__Saga__Timeout` (по умолчанию 5 мин) в `Cancelled` (`Timeout`) и публикует `order.cancelled`.

## Гонки и почему состояние всё равно сходится

| Гонка | Что происходит | Итог |
|-------|----------------|------|
| Дедлайн отменил заказ, а Inventory позже обработал `order.created` | Оба события в одной партиции `orders.order.v1`: Inventory сначала резервирует, затем видит `order.cancelled` и снимает резерв. `reservation.created` приходит в Order в статусе `Cancelled` и игнорируется | Резерв `Released` |
| Дедлайн отменил `Confirmed`-заказ, а платёж уже прошёл | Payment видит в партиции `order.confirmed` раньше `order.cancelled`: сначала списывает, потом возвращает. `payment.succeeded` в Order игнорируется | Платёж `Refunded` |
| Покупатель отменил `Created`-заказ до резерва | То же, что первая строка | Резерв `Released` |
| Повторная доставка любого события | Потребитель идемпотентен по `eventId`; Inventory ещё и по `orderId` (один резерв на заказ), Payment — по `orderId` (один платёж на заказ) | Без повторного эффекта |

Ключевое условие: Inventory и Payment получают `order.cancelled` **после** события, на которое реагировали, потому что оба события — в одной партиции (ключ `orderId`). Поэтому компенсацию проверяют сами владельцы ресурса, а не Order.

## Что вне фазы

- UI статусов и кнопки отмены в SPA: страниц корзины и заказов в SPA пока нет (FR-WEB-01 частично), E2E — на уровне API, как в фазе 3.
- Частичное резервирование, ожидание поступления товара, повторная попытка оплаты.
- Хранение данных карты: fake-провайдер их не принимает.

## Оркестрация

Заполняется после принятия ADR-0022.

## Сравнение хореографии и оркестрации

Пишется в конце фазы по опыту обеих реализаций.
