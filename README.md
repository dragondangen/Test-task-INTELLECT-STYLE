# AuthModule

`AuthModule` — учебный авторизационный модуль на ASP.NET Core. Проект реализует вход по email, вход через Telegram, двухфакторную проверку через Telegram и выдачу JWT-токенов для дальнейшей авторизации в приложении.

Документация рассчитана на разработчика, который поднимает проект локально, проверяет API через Swagger и при необходимости расширяет модуль под свое приложение.

## Возможности

- Вход по email с отправкой одноразового кода доступа.
- Вход через аккаунт Telegram с отправкой одноразового кода ботом.
- Двухфакторная аутентификация: основной вход по email, второй фактор через Telegram.
- Авторизация на основе JWT Bearer-токенов.
- Уровни доступа пользователя: `Guest`, `User`, `Admin`.
- Хранение пользователей и кодов подтверждения в PostgreSQL.
- Поддержка миграций EF Core.
- Swagger-спецификация и Swagger UI для ручного тестирования API.
- Docker Compose для локальной базы данных.

## Технологический стек

- ASP.NET Core 8 (`net8.0`). Требование `ASP.NET 6+` выполнено.
- PostgreSQL 16 в Docker.
- Entity Framework Core 8.
- Npgsql EF Core provider.
- JWT Bearer Authentication.
- Swashbuckle Swagger.
- SMTP для email-кодов.
- Telegram Bot API для кодов в Telegram.

## Структура проекта

```text
.
├── Controllers/
│   ├── AuthController.cs       # Основные endpoints авторизации
│   └── SecureController.cs     # Примеры защищенных endpoints
├── Contracts/                  # DTO запросов и ответов API
├── Data/
│   └── AuthDbContext.cs        # EF Core DbContext
├── Migrations/                 # Миграции базы данных
├── Models/                     # Пользователь, коды, enum-уровни доступа
├── Options/                    # Классы конфигурации
├── Services/                   # JWT, коды, SMTP, Telegram
├── docker-compose.yml          # PostgreSQL для локальной разработки
├── appsettings.json            # Базовая конфигурация
├── AuthModule.http             # Примеры HTTP-запросов
└── README.md
```

## Быстрый старт

1. Поднять PostgreSQL в Docker:

```powershell
docker compose up -d postgres
```

2. Восстановить локальные инструменты и применить миграции:

```powershell
dotnet tool restore
dotnet ef database update
```

3. Запустить приложение:

```powershell
dotnet run
```

4. Открыть Swagger:

```text
http://localhost:5062/swagger
```

Если приложение запущено с HTTPS-профилем, актуальные адреса можно посмотреть в `Properties/launchSettings.json`.

## PostgreSQL в Docker

База данных описана в `docker-compose.yml`.

По умолчанию контейнер использует:

```text
container: auth-module-postgres
database:  auth_module
user:      postgres
password:  postgres
host port: 5432
db port:   5432
```

Внешний порт выбран `5432`, поэтому приложение подключается к PostgreSQL по стандартному локальному порту.

Connection string в `appsettings.json`:

```json
{
  "ConnectionStrings": {
    "Postgres": "Host=localhost;Port=5432;Database=auth_module;Username=postgres;Password=postgres"
  }
}
```

Полезные команды:

```powershell
docker compose up -d postgres
docker compose ps
docker logs auth-module-postgres --tail 100
docker compose down
```

Удалить контейнер и volume с данными:

```powershell
docker compose down -v
```

Проверить таблицы внутри контейнера:

```powershell
docker exec auth-module-postgres psql -U postgres -d auth_module -c "\dt"
```

## Миграции EF Core

В проект добавлен локальный инструмент `dotnet-ef`, поэтому достаточно выполнить:

```powershell
dotnet tool restore
dotnet ef database update
```

Создать новую миграцию после изменения моделей:

```powershell
dotnet ef migrations add НазваниеМиграции --output-dir Migrations
dotnet ef database update
```

Миграции создают таблицы:

- `users` — пользователи и связанные способы входа;
- `auth_codes` — одноразовые коды подтверждения;
- `refresh_tokens` — refresh tokens в виде hash;
- `audit_events` — журнал событий авторизации и доставки;
- `telegram_chats` — сохраненные Telegram chat id из webhook/polling;
- `__EFMigrationsHistory` — история миграций EF Core.

## Конфигурация секретов

Не храните реальные токены и пароли в `appsettings.json`, README или репозитории. Для локального запуска используйте `dotnet user-secrets` или переменные окружения.

Рекомендуемый способ для локальной разработки:

```powershell
dotnet user-secrets set "TELEGRAM_BOT_TOKEN" "your-telegram-bot-token"
dotnet user-secrets set "SMTP_USER" "your-smtp-user"
dotnet user-secrets set "SMTP_PASS" "your-smtp-app-password"
```

Проверить, что секреты заданы:

```powershell
dotnet user-secrets list
```

После изменения секретов перезапустите приложение:

```powershell
dotnet run
```

PowerShell:

```powershell
$env:TELEGRAM_BOT_TOKEN = "your-telegram-bot-token"
$env:SMTP_USER = "your-smtp-user"
$env:SMTP_PASS = "your-smtp-app-password"
```

Файл `.env.example` показывает список ожидаемых переменных:

```text
TELEGRAM_BOT_TOKEN=put_your_telegram_bot_token_here
SMTP_USER=put_your_smtp_username_here
SMTP_PASS=put_your_smtp_app_password_here
POSTGRES_DB=auth_module
POSTGRES_USER=postgres
POSTGRES_PASSWORD=postgres
POSTGRES_PORT=5432
```

Если реальные секреты были отправлены в чат или попали в публичный репозиторий, их нужно перевыпустить: Telegram bot token через BotFather, SMTP app password через настройки почтового аккаунта.

## SMTP

Для отправки email-кодов используется `SmtpClient`. По умолчанию в `appsettings.json` настроен Gmail SMTP:

```json
{
  "Smtp": {
    "Enabled": true,
    "Host": "smtp.gmail.com",
    "Port": 587,
    "EnableSsl": true,
    "FromName": "Auth Module"
  }
}
```

Логин и пароль берутся из:

- `SMTP_USER`
- `SMTP_PASS`

Для Gmail нужен app password, обычный пароль аккаунта обычно не подойдет.

Если SMTP не настроен, код не отправляется на почту, а выводится в лог приложения. Это удобно для локальной проверки.

Пример доставленного кода в Gmail:

![Пример кода доступа в Gmail](docs/screenshots/email-code.svg)

## Telegram

Для отправки кодов используется Telegram Bot API, endpoint `sendMessage`.

Токен бота берется из:

```text
TELEGRAM_BOT_TOKEN
```

Важное ограничение Telegram: бот не может первым написать пользователю. Пользователь должен открыть бота и нажать `Start`, иначе Telegram API вернет ошибку отправки сообщения.

В API используется `telegramChatId`, а не только username. `chatId` можно получить через своего бота или через отладочный endpoint бота, если добавить обработку updates. В текущем модуле предполагается, что клиент уже знает `telegramChatId`.

Пример доставленного кода в Telegram:

![Пример кода доступа в Telegram](docs/screenshots/telegram-code.svg)

### Получение Telegram chatId

Модуль умеет сохранять `chatId` из Telegram updates двумя способами.

Webhook endpoint:

```http
POST /api/telegram/webhook
Content-Type: application/json
```

Telegram может отправлять сюда update от бота. Модуль извлекает `message.chat.id`, username/имя и сохраняет их в таблицу `telegram_chats`.

Polling endpoint:

```http
POST /api/telegram/poll-updates
Authorization: Bearer <admin-jwt>
```

Endpoint вызывает Telegram Bot API `getUpdates`, сохраняет найденные чаты и возвращает список:

```json
{
  "chats": [
    {
      "chatId": 1623003780,
      "username": "edcftiz2",
      "firstName": null,
      "lastName": null,
      "lastUpdateId": 123456,
      "firstSeenAt": "2026-04-21T14:00:00Z",
      "lastSeenAt": "2026-04-21T14:00:00Z"
    }
  ]
}
```

Посмотреть уже сохраненные чаты:

```http
GET /api/telegram/chats
Authorization: Bearer <admin-jwt>
```

## JWT

JWT настраивается в секции `Jwt`:

```json
{
  "Jwt": {
    "Issuer": "AuthModule",
    "Audience": "AuthModule.Clients",
    "SigningKey": "development-only-change-this-jwt-signing-key-32",
    "AccessTokenMinutes": 60
  }
}
```

В production нужно заменить `SigningKey` на длинный случайный секрет и хранить его вне репозитория.

Токен содержит claims:

- `sub` — идентификатор пользователя;
- `role` — роль/уровень доступа;
- `auth_level` — `Guest`, `User` или `Admin`;
- `auth_provider` — `Email` или `Telegram`;
- `two_factor` — `true` или `false`;
- `amr` — способ аутентификации, например `email`, `telegram`, `mfa`;
- `email` — если у пользователя есть email;
- `telegram_chat_id` — если у пользователя привязан Telegram.

## Refresh tokens

После успешного входа API возвращает не только access token, но и refresh token:

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresAt": "2026-04-21T11:00:00Z",
  "userId": "00000000-0000-0000-0000-000000000000",
  "authorizationLevel": "User",
  "authProvider": "Email",
  "twoFactorCompleted": true,
  "refreshToken": "<refresh-token>",
  "refreshTokenExpiresAt": "2026-05-21T11:00:00Z"
}
```

Обновить пару токенов:

```http
POST /api/auth/token/refresh
Content-Type: application/json

{
  "refreshToken": "<refresh-token>"
}
```

Refresh token используется одноразово: при обновлении старый токен помечается отозванным, а клиент получает новый.

Отозвать refresh token:

```http
POST /api/auth/token/revoke
Authorization: Bearer <jwt>
Content-Type: application/json

{
  "refreshToken": "<refresh-token>"
}
```

Конфигурация:

```json
{
  "RefreshTokens": {
    "LifetimeDays": 30,
    "HashPepper": "development-only-change-this-refresh-token-pepper"
  }
}
```

В базе хранится только SHA-256 hash refresh token с pepper, сам токен в открытом виде не сохраняется.

## Уровни доступа

В модуле есть три уровня:

```text
Guest = 0
User  = 1
Admin = 2
```

Текущая логика:

- пользователь, созданный через email, получает уровень `Guest`;
- пользователь, созданный через Telegram-login, получает уровень `User`;
- при привязке Telegram к email-пользователю уровень `Guest` повышается до `User`;
- `Admin` может быть установлен вручную в базе или через будущий административный endpoint.

Демонстрационные защищенные endpoints:

- `GET /api/secure/guest` — нужен любой валидный JWT;
- `GET /api/secure/user` — нужен уровень `User` или `Admin`;
- `GET /api/secure/two-factor` — нужен токен с `two_factor=true`;
- `GET /api/secure/admin` — нужен уровень `Admin`.

## Административный API

Административные endpoints требуют JWT с ролью `Admin`.

Получить пользователей:

```http
GET /api/admin/users
Authorization: Bearer <admin-jwt>
```

Изменить уровень доступа:

```http
PUT /api/admin/users/{userId}/authorization-level
Authorization: Bearer <admin-jwt>
Content-Type: application/json

{
  "authorizationLevel": "Admin"
}
```

Посмотреть audit-журнал:

```http
GET /api/admin/audit-events?take=100
Authorization: Bearer <admin-jwt>
```

Для первого администратора можно вручную обновить запись в PostgreSQL:

```sql
update users
set "AuthorizationLevel" = 'Admin'
where "Email" = 'edcftiz2@gmail.com';
```

После этого нужно заново войти, чтобы новый JWT получил роль `Admin`.

## Rate limiting

Запросы одноразовых кодов ограничены встроенным ASP.NET Core rate limiter:

- policy: `AuthCodeRequests`;
- лимит: 5 запросов в минуту;
- ключ лимита: IP-адрес клиента;
- при превышении возвращается `429 Too Many Requests`.

Лимит применяется к:

- `POST /api/auth/email/request-code`;
- `POST /api/auth/telegram/request-code`;
- `POST /api/auth/telegram/link/request-code`.

## Audit-журнал

Модуль пишет audit-события в таблицу `audit_events`.

Логируются:

- запросы одноразовых кодов;
- успешная и неуспешная доставка кодов;
- успешные и неуспешные входы;
- прохождение второго фактора;
- привязка Telegram;
- выдача, ротация и отзыв refresh tokens;
- изменение `AuthorizationLevel`;
- получение Telegram `chatId` через webhook/polling.

Читать журнал можно через:

```http
GET /api/admin/audit-events
Authorization: Bearer <admin-jwt>
```

## Swagger

Swagger доступен после запуска приложения:

```text
http://localhost:5062/swagger
```

JSON-спецификация:

```text
http://localhost:5062/swagger/v1/swagger.json
```

Для проверки защищенных endpoints:

1. Выполнить сценарий входа и получить `accessToken`.
2. Нажать кнопку `Authorize` в Swagger.
3. Вставить только JWT-токен без префикса `Bearer`.
4. Swagger сам добавит заголовок:

```http
Authorization: Bearer <jwt>
```

## Сценарий 1: вход по email

### Запросить код

```http
POST /api/auth/email/request-code
Content-Type: application/json

{
  "email": "user@example.com"
}
```

Ответ:

```json
{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "expiresAt": "2026-04-21T10:00:00Z",
  "deliveryChannel": "email"
}
```

`challengeId` нужно сохранить на клиенте и передать при подтверждении кода.

### Подтвердить код

```http
POST /api/auth/email/verify
Content-Type: application/json

{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "email": "user@example.com",
  "code": "123456"
}
```

Если двухфакторная проверка не включена, ответом будет JWT:

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresAt": "2026-04-21T11:00:00Z",
  "userId": "00000000-0000-0000-0000-000000000000",
  "authorizationLevel": "Guest",
  "authProvider": "Email",
  "twoFactorCompleted": false
}
```

Если у пользователя включена Telegram 2FA, вместо JWT вернется запрос на второй фактор:

```json
{
  "requiresTwoFactor": true,
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "expiresAt": "2026-04-21T10:05:00Z",
  "deliveryChannel": "telegram"
}
```

После этого нужно вызвать `/api/auth/2fa/telegram/verify`.

## Сценарий 2: вход через Telegram

### Запросить код

```http
POST /api/auth/telegram/request-code
Content-Type: application/json

{
  "telegramChatId": 123456789,
  "telegramUsername": "demo_user"
}
```

Ответ:

```json
{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "expiresAt": "2026-04-21T10:00:00Z",
  "deliveryChannel": "telegram"
}
```

### Подтвердить код

```http
POST /api/auth/telegram/verify
Content-Type: application/json

{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "telegramChatId": 123456789,
  "code": "123456"
}
```

Ответом будет JWT:

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresAt": "2026-04-21T11:00:00Z",
  "userId": "00000000-0000-0000-0000-000000000000",
  "authorizationLevel": "User",
  "authProvider": "Telegram",
  "twoFactorCompleted": false
}
```

Telegram-login считается отдельным способом входа. Флаг `twoFactorCompleted=true` выставляется только после прохождения второго фактора в сценарии email + Telegram 2FA.

## Сценарий 3: привязка Telegram и включение 2FA

Сначала нужно войти по email и получить JWT.

### Запросить код привязки Telegram

```http
POST /api/auth/telegram/link/request-code
Authorization: Bearer <jwt>
Content-Type: application/json

{
  "telegramChatId": 123456789,
  "telegramUsername": "demo_user"
}
```

### Подтвердить привязку

```http
POST /api/auth/telegram/link/verify
Authorization: Bearer <jwt>
Content-Type: application/json

{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "telegramChatId": 123456789,
  "telegramUsername": "demo_user",
  "code": "123456",
  "enableTwoFactor": true
}
```

После успешного подтверждения:

- Telegram сохраняется в профиле пользователя;
- `IsTelegramTwoFactorEnabled` становится `true`;
- если пользователь был `Guest`, он становится `User`;
- следующие email-входы будут требовать второй фактор через Telegram.

## Сценарий 4: подтверждение второго фактора

Этот endpoint вызывается после `/api/auth/email/verify`, если тот вернул `requiresTwoFactor=true`.

```http
POST /api/auth/2fa/telegram/verify
Content-Type: application/json

{
  "challengeId": "00000000-0000-0000-0000-000000000000",
  "telegramChatId": 123456789,
  "code": "123456"
}
```

Ответом будет JWT с `twoFactorCompleted=true`:

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresAt": "2026-04-21T11:00:00Z",
  "userId": "00000000-0000-0000-0000-000000000000",
  "authorizationLevel": "User",
  "authProvider": "Email",
  "twoFactorCompleted": true
}
```

## Получение текущего пользователя

```http
GET /api/auth/me
Authorization: Bearer <jwt>
```

Ответ:

```json
{
  "userId": "00000000-0000-0000-0000-000000000000",
  "email": "user@example.com",
  "telegramChatId": 123456789,
  "telegramUsername": "demo_user",
  "authorizationLevel": "User",
  "telegramTwoFactorEnabled": true
}
```

## Ошибки API

Типовые ошибки:

- `400 Bad Request` — неверный, просроченный или уже использованный код;
- `401 Unauthorized` — отсутствует или невалиден JWT;
- `403 Forbidden` — JWT валиден, но не хватает уровня доступа;
- `409 Conflict` — Telegram уже привязан к другому пользователю.

Пример ошибки кода:

```json
{
  "error": "Invalid code."
}
```

## Логика одноразовых кодов

Коды реализованы в `Services/AuthCodeService.cs`.

Основные правила:

- код генерируется криптографически безопасным `RandomNumberGenerator`;
- в базе хранится не код, а SHA-256 hash;
- hash считается с учетом provider, purpose, recipient и `AuthCodes:HashPepper`;
- при создании нового кода старые активные коды для того же сценария помечаются использованными;
- срок действия задается `AuthCodes:LifetimeMinutes`;
- количество неверных попыток ограничено `AuthCodes:MaxFailedAttempts`;
- после успешного подтверждения код повторно использовать нельзя.

Конфигурация:

```json
{
  "AuthCodes": {
    "Length": 6,
    "LifetimeMinutes": 10,
    "MaxFailedAttempts": 5,
    "HashPepper": "development-only-change-this-auth-code-pepper"
  }
}
```

В production замените `HashPepper` на секретное значение из переменных окружения или secret storage.

## Проверка проекта

Сборка:

```powershell
dotnet build
```

Unit-тесты:

```powershell
dotnet test AuthModule.Tests\AuthModule.Tests.csproj
```

Unit-тесты не отправляют реальные письма и Telegram-сообщения. Они используют fake-отправители и проверяют только бизнес-логику модуля: генерацию кодов, подтверждение, сохранение пользователя и выдачу JWT. Для проверки реальной доставки запускайте API и вызывайте endpoints через Swagger или `AuthModule.http`.

Проверить Swagger JSON:

```powershell
Invoke-WebRequest -Uri http://localhost:5062/swagger/v1/swagger.json -UseBasicParsing
```

Проверить, что защищенный endpoint требует JWT:

```powershell
Invoke-WebRequest -Uri http://localhost:5062/api/secure/guest -UseBasicParsing -SkipHttpErrorCheck
```

Ожидаемый статус без токена:

```text
401 Unauthorized
```
