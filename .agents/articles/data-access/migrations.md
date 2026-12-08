---
when: создаёшь или меняешь схему своей базы сервиса: таблицу, столбец, индекс, ограничение, права; трогаешь файлы Infrastructure/Migrations
source: articles/data-access/human.md
source_sha256: e4acbed2e10c4f33bbe1dec44b7fce3b2d63f284f4777c28380742d47247e9a7
creditinfo: "0.7"
---

# Миграции

Правила схемы (имена, ключ, время, статусы, `COMMENT ON`) - `code-first.md`.

Образцы: `ServiceTemplate.Infrastructure/Migrations/V0001__create_samples.sql`, регистрация - `ServiceTemplate.Infrastructure/DependencyInjection.cs`, мигрирующий хост - `ServiceTemplate.Api/Program.cs`, тест - `ServiceTemplate.Tests.Infrastructure/Migrations/MigrationsTests.cs`.

## Правила

1. Миграции - только для code-first источника. Для DB-first источника миграций не пиши: остановись и спроси человека.
2. Файл - `Infrastructure/Migrations/V{NNNN}__{name}.sql`: четыре цифры, два подчёркивания, `name` из `a-z`, `0-9`, `_`. Номер - следующий после последнего, без пропусков. Подпапок нет.
3. В csproj Infrastructure - `<EmbeddedResource Include="Migrations\*.sql" />`. Не `Content`.
4. В файле нет `BEGIN`, `COMMIT`, `ROLLBACK`.
5. Применённый файл не меняй: ни содержимое, ни имя. Исправление - новой миграцией. Применённым считай любой файл, который уже есть в основной ветке.
6. Down-миграций нет: откат - новой миграцией.
7. `CREATE INDEX CONCURRENTLY` и другие нетранзакционные команды не пиши. Нужен индекс на большой таблице без блокировки - остановись и спроси человека.
8. Хранимые функции, процедуры, триггеры с логикой в миграциях не создавай (`code-first.md`, правило 4).
9. Каждая новая таблица и столбец - `COMMENT ON` в той же миграции. Причина устройства - `--` над командой.
10. Обратная совместимость:
    - сразу, одной миграцией: новая таблица, индекс, столбец `NULL` или с `DEFAULT`;
    - в два релиза: удаление и переименование столбца, `NOT NULL` на существующем столбце. В этой задаче - только первая часть (код перестаёт зависеть от старого вида); вторую миграцию запиши в отчёт как следующий шаг.
11. Новое значение статуса - миграция пересоздаёт `CHECK` целиком и меняет `COMMENT ON` столбца; в той же задаче - константа в `{Name}Values`.
12. Мигрирующий хост - `Api`: `await app.MigrateDatabaseAsync()` после `Build()`. `Scheduler` и `Consumer` - `await host.WaitForDatabaseMigrationsAsync()`. Регистрация `AddCreditInfoMigrations(...)` у всех хостов одинаковая. Мигрирующий хост не выбирай настройкой.
13. Строка подключения миграций - секция `Migrations:ConnectionString` у каждого хоста, без подстановки из `Postgres:Main`.
14. Права: пользователю мигрирующего хоста - `CREATE` на базу и DDL в схемах сервиса; ожидающим хостам с другим пользователем - `USAGE` на схему `migrations` и `SELECT` на `migrations.schema_history`; рантайм-пользователю на таблицы - `ALTER DEFAULT PRIVILEGES`. Имя роли в миграции - только если оно одинаково на всех стендах, иначе не пиши `GRANT` и отметь в отчёте, что права нужны от DBA.
15. Тест миграций в `Tests.Infrastructure` обязателен: все файлы применяются к пустой базе `postgres:14`. Новая миграция - прогони его.

## Так и не так

```sql
-- Так: V0003__add_completed_at.sql
-- Время готовности отчёта. NULL у старых строк и у отчётов, которые ещё формируются.
alter table creditreporting.credit_reports add column completed_at timestamptz null;

comment on column creditreporting.credit_reports.completed_at is 'Время готовности отчёта, ставит база; NULL, пока отчёт не готов';

-- Не так
begin;                                                                    -- транзакцию открывает раннер
alter table creditreporting.credit_reports add column completed_at timestamp not null;  -- без зоны, NOT NULL сразу
alter table creditreporting.credit_reports drop column subject_id;        -- удаление в один релиз
create index concurrently credit_reports_subject_id_idx on ...;           -- нетранзакционная команда
create function creditreporting.complete_report(...) ...;                 -- логика в своей базе
commit;
```
