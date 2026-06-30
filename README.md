# Prinzip Price Watcher

Сервис на **C# / .NET 8 Web API** для отслеживания изменения цены квартир на [prinzip.su](https://prinzip.su/flats/#apartments-all).

## Быстрый старт (Docker)

```bash
docker compose up --build -d
```

Сервис будет доступен на `http://localhost:8080`.

- Swagger UI: `http://localhost:8080/swagger`
- Health check: `http://localhost:8080/health`

Данные SQLite и файлы уведомлений сохраняются в Docker volume `prinzip-data` (`/app/data` внутри контейнера).

## Параметры запуска (переменные окружения)

| Переменная | Описание | Значение по умолчанию |
|---|---|---|
| `ConnectionStrings__Default` | Строка подключения SQLite | `Data Source=/app/data/prinzip.db` |
| `Email__Mode` | `File` — писать письма в файлы; `Smtp` — отправка через SMTP | `File` |
| `Email__FileOutputDirectory` | Каталог для `.eml` при `File` | `/app/data/emails` |
| `Email__SmtpHost` | SMTP-хост (для `Smtp`) | — |
| `Email__SmtpPort` | SMTP-порт | `587` |
| `Email__UseSsl` | STARTTLS | `true` |
| `Email__Username` / `Email__Password` | Учётные данные SMTP | — |
| `Email__From` | Адрес отправителя | `noreply@prinzip-price-watcher.local` |
| `PriceCheck__IntervalSeconds` | Интервал фоновой проверки цен (сек.) | `300` |

Пример с SMTP:

```bash
docker compose run --service-ports api \
  -e Email__Mode=Smtp \
  -e Email__SmtpHost=smtp.example.com \
  -e Email__Username=user \
  -e Email__Password=secret \
  -e Email__From=noreply@example.com \
  api
```

## Публичное API

Базовый URL: `http://localhost:8080/api/subscriptions`

### POST `/` — подписка на изменение цены

**Тело запроса:**

```json
{
  "apartmentUrl": "https://prinzip.su/flats/park_kultury/66676/",
  "email": "user@example.com"
}
```

**Поведение:**
- Проверяет, что URL ведёт на конкретную квартиру (`/flats/{проект}/{id}/`)
- Загружает страницу и извлекает цену из JSON-LD (`schema.org/Offer`)
- Сохраняет подписку в SQLite
- Возвращает `201 Created`

**Ошибки:** `400` (невалидные данные), `409` (подписка уже существует)

---

### GET `/` — актуальные цены по подпискам

**Ответ `200 OK`:**

```json
[
  {
    "subscriptionId": 1,
    "apartmentUrl": "https://prinzip.su/flats/park_kultury/66676/",
    "currentPrice": 3610035.00,
    "lastCheckedAt": "2026-06-30T12:00:00Z"
  }
]
```

---

### GET `/{id}` — детали подписки

Возвращает e-mail, URL, сохранённую цену и метки времени.

---

### PATCH `/{id}/stored-price` — изменить сохранённую цену (для тестов)

Позволяет вручную задать «последнюю известную» цену без обращения к сайту. После этого вызовите `POST /{id}/check` — сервис сравнит сохранённое значение с реальной ценой на prinzip.su и отправит уведомление при расхождении.

```json
{ "price": 3000000.00 }
```

---

### POST `/{id}/check` — немедленная проверка одной подписки

Загружает цену с сайта, при изменении отправляет e-mail.

**Ответ `200 OK` (пример после PATCH stored-price на 1 000 000):**

```json
{
  "id": 2,
  "apartmentUrl": "https://prinzip.su/flats/park_kultury/66676/",
  "email": "user@example.com",
  "lastKnownPrice": 3610035,
  "createdAt": "2026-06-30T14:17:14.6594047Z",
  "lastCheckedAt": "2026-06-30T14:30:18.7516228Z",
  "lastNotifiedAt": "2026-06-30T14:30:18.7568153Z",
  "previousLastKnownPrice": 1000000,
  "fetchedPrice": 3610035,
  "priceChanged": true,
  "notificationSent": true
}
```

`lastKnownPrice` после проверки всегда равна актуальной цене с prinzip.su. Чтобы увидеть срабатывание уведомления, сначала измените сохранённую цену через `PATCH /{id}/stored-price`.

### POST `/check-all` — проверить все подписки

`204 No Content`

## Сценарий проверки уведомлений

```bash
# 1. Подписка
curl -X POST http://localhost:8080/api/subscriptions \
  -H "Content-Type: application/json" \
  -d '{"apartmentUrl":"https://prinzip.su/flats/park_kultury/66676/","email":"test@example.com"}'

# 2. Меняем сохранённую цену на заведомо другую
curl -X PATCH http://localhost:8080/api/subscriptions/1/stored-price \
  -H "Content-Type: application/json" \
  -d '{"price": 1000000}'

# 3. Запускаем проверку — должно прийти уведомление
curl -X POST http://localhost:8080/api/subscriptions/1/check

# 4. Смотрим файл письма (режим File)
docker compose exec api ls /app/data/emails
```

## Локальная разработка

```bash
cd src/PrinzipPriceWatcher.Api
dotnet run
```

Swagger: `http://localhost:5080/swagger`

```bash
dotnet test
```

## Git-репозиторий

После публикации на GitHub укажите ссылку в сопроводительном письме для HR, например:

`https://github.com/<username>/prinzip-price-watcher`

## Структура проекта

```
src/PrinzipPriceWatcher.Api/   — Web API, парсер, фоновая проверка, SQLite
tests/                         — unit-тесты парсера
Dockerfile
docker-compose.yml
COVER_LETTER.md                — сопроводительное письмо
```
