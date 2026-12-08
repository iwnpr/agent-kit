---
when: задача касается базы данных: читаешь или пишешь данные, добавляешь источник, таблицу, миграцию, подключаешь пакет доступа к БД
source: articles/data-access/human.md
source_sha256: e4acbed2e10c4f33bbe1dec44b7fce3b2d63f284f4777c28380742d47247e9a7
creditinfo: "0.7"
---

# Профиль доступа к БД

Структура (репозиторий или класс запроса, `IDbQuery`, record параметров, регистрация) - файл `data-structure.md` статьи `clean-architecture`. В легаси-сервисе следуй коду проекта, в том числе если там EF Core.

Образец регистрации: `ServiceTemplate.Infrastructure/DependencyInjection.cs`.

## Правила

1. Профиль задаётся на источник данных (одну зарегистрированную базу), а не на сервис. В одном сервисе бывают оба.
2. Профиль бери из таблицы «источник данных - профиль» в проектной части `AGENTS.md`.
3. Источника в таблице нет - считай его DB-first и напиши об этом в отчёте по задаче. Таблицу сам не меняй, code-first источник объявляет человек.
4. DB-first: схемой владеет база или другая команда. Работай по `db-first.md`.
5. Code-first: схемой владеет сервис. Работай по `code-first.md`, схему меняй по `migrations.md`.
6. К базе обращайся только через `IPostgresCommandRunner` и `IPostgresLinqRunner`. Не используй `NpgsqlDataSource`, `NpgsqlConnection`, `IPostgresExecutor`, `IPostgresConnectionExecutor`, приведение `IDataContext` к `DataConnection`.
7. Dapper, EF Core и другие ORM в новый сервис не подключай.
8. Регистрация источников - в `Infrastructure/DependencyInjection.cs`:
   - источник по умолчанию - `AddCreditInfoPostgres(options)` без ключа, секция `Postgres:Main`;
   - именованный - `AddCreditInfoPostgres(options, {Name}Source)`, ключ - `internal const string {Name}Source` в том же файле, секция `Postgres:{Name}`;
   - `AddCreditInfoLinq2Db` - только для code-first источника.
9. `[FromKeyedServices(...)]` пиши только в конструкторах Infrastructure.
10. Исключения пакетов (`PostgresRaisedException`, `PostgresOperationException`) не лови и не логируй, кроме бизнес-ошибки функции по `SqlState` (`db-first.md`).
11. `NULL` из `ExecuteScalar*` - не ошибка. Обязательный по контракту результат проверь сам: `NULL` - `ExternalServiceException`.
12. `LogParameterValues` в конфигурации стендов не включай.

## Стоп-условия

Остановись и спроси человека, если:

- задаче нужно создать или изменить таблицу, столбец, индекс в источнике, который не отмечен code-first;
- в code-first базе понадобилась хранимая функция, процедура или триггер;
- нужен другой ORM или прямой доступ к `NpgsqlDataSource`;
- нужна новая база (новый источник), и неясно, чья это схема.

## Так и не так

```csharp
// Так
builder.AddCreditInfoPostgres(mainOptions);
builder.AddCreditInfoLinq2Db(CreditReportMapping.Configure);
builder.AddCreditInfoPostgres(bureauOptions, BureauSource);

internal sealed class RegisterReportRequestQuery(
    [FromKeyedServices(DependencyInjection.BureauSource)] IPostgresCommandRunner runner)

// Не так
builder.AddCreditInfoLinq2Db(BureauSource, BureauMapping.Configure);   // Linq2Db на DB-first источник
public sealed class ReportsHandler(NpgsqlDataSource dataSource)        // обход раннера
builder.AddCreditInfoPostgres(options, "bureau");                      // ключ литералом, не константой
```
