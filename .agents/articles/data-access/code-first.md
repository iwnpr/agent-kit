---
when: работаешь со своей базой сервиса (источник code-first): IPostgresLinqRunner, модель хранения, маппинг, новая таблица или столбец, пакетная запись
source: articles/data-access/human.md
source_sha256: e4acbed2e10c4f33bbe1dec44b7fce3b2d63f284f4777c28380742d47247e9a7
creditinfo: "0.7"
---

# Code-first: своя база сервиса

Где лежат модель хранения, маппинг и репозиторий - `data-structure.md` статьи `clean-architecture`. Миграции - `migrations.md`.

Образцы: `ServiceTemplate.Infrastructure/Database/{Records,Mapping,Repositories}`; статусы и тест схемы - `file-gate` (`FileStatusValues.cs`, `Tests.Infrastructure/Database/SchemaTests.cs`). Расхождение: в шаблоне `created_at_utc`, `CreatedAtUtc`, `DateTime`, `DateTime.UtcNow` - пиши по правилам 13 - 15.

## Раннер

1. Своя база - через `IPostgresLinqRunner`. Результат материализуй внутри делегата (`ToListAsync`, `FirstOrDefaultAsync`, `InsertAsync`, `UpdateAsync`). `IQueryable` из делегата не возвращай и между вызовами не собирай.
2. Несколько команд в одном делегате - несколько автокоммитов. Нужна атомарность - транзакция (`transactions.md`).
3. Сырой SQL в своей базе - только если LINQ не справляется или читается хуже (рекурсивный CTE, оконные функции, `FOR UPDATE SKIP LOCKED`). Тогда `IPostgresCommandRunner` того же источника в классе запроса или репозитории, правила SQL - `db-first.md`, правила 5 - 8. `IDataContext` к `DataConnection` не приводи.
4. Хранимых функций, процедур и триггеров с логикой в своей базе нет. Нужна функция - остановись и спроси человека.
5. Имя операции не задавай, если в методе один вызов раннера. Задавай явно (`runner.ExecuteAsync("CreditReports.UpdateStatus", ...)` или `new PostgresLinqExecution("...")`), если вызовов в методе несколько, класс `partial`, в файле несколько классов или на имя завязаны алерты и поиск в логах. Значений параметров в имени нет.
6. `AllowDuplicateExecution = true` - для чтения. Для записи - только идемпотентной, с комментарием-причиной.

## Модель хранения и маппинг

7. Модель хранения `{Entity}Record`: `internal sealed`, публичные `get; set;`, одна модель - одна таблица.
8. Маппинг - `{Entity}Mapping.Configure(FluentMappingBuilder builder)`: `HasSchemaName`, `HasTableName`, `HasColumnName` на каждое свойство, `IsPrimaryKey`, `IsIdentity` для `bigint identity`. Атрибуты (`[Table]`, `[Column]`) и конвенции именования не используй.
9. Каждое свойство модели хранения сопоставлено столбцом или исключено `IsNotColumn()`.
10. Несколько маппингов регистрируй одним делегатом: `AddCreditInfoLinq2Db(mapping => { A.Configure(mapping); B.Configure(mapping); })`. `Build()` не вызывай.

## Схема

11. Имена: схема - имя сервиса в нижнем регистре без разделителей (`creditreporting`); таблица - `snake_case`, множественное число; столбец - `snake_case`; ограничение и индекс - `{таблица}_{столбцы}_{вид}` (`_check`, `_idx`, `_pkey`).
12. Первичный ключ - `uuid` или `bigint`. Новая таблица - спроси человека, какой. `uuid`: значение задаёт приложение, `Guid.NewGuid()` в сущности. `bigint`: `generated always as identity`, `IsIdentity()` в маппинге.
13. Время - только `timestamptz`, в модели хранения `DateTimeOffset`. Суффикса `_utc` и `Utc` нет: `created_at`, `CreatedAt`.
14. Момент смены состояния (`updated_at` при переходе, `completed_at`, `deleted_at`) ставит база: `.Set(x => x.UpdatedAt, _ => Sql.CurrentTzTimestamp)`, `.Value(x => x.ChangedAt, () => Sql.CurrentTzTimestamp)`, в SQL - `now()`.
15. `created_at` и начальный `updated_at` ставит приложение из `TimeProvider.GetUtcNow()`. `DateTime.UtcNow` и `DateTimeOffset.UtcNow` не используй.
16. Статус и перечисление - `text` в нижнем регистре с `CHECK (status in (...))`. В Infrastructure - `{Name}Values`: константы и `ToDatabase`/`FromDatabase` через `switch`, неизвестное значение - исключение. `HasConversion` и хранение числом не используй. В условиях LINQ сравнивай с константой: `x.Status == CreditReportStatusValues.Requested`.
17. У каждой таблицы и каждого столбца - `COMMENT ON` в той же миграции: что лежит, какие значения, когда `NULL`. Причины устройства - `--` в миграции.
18. Тест схемы в `Tests.Infrastructure` проверяет, что у всех таблиц и столбцов схемы сервиса есть описание. Нет теста - добавь по образцу `SchemaTests` из `file-gate`.

## Пакетная запись

19. Много строк - методы раннера, не цикл `InsertAsync` и не `db.BulkCopyAsync` в делегате:
    - строки новые, дублей нет - `BulkCopyAsync`;
    - дубли возможны, существующие не трогать - `BulkInsertAsync`;
    - строки есть, обновить - `BulkUpdateAsync`;
    - неизвестно, есть ли строка, - `BulkUpsertAsync`.
    Ключ, `Columns`, `ServerNowColumns`, `ChunkSize`, `PostgresBulkPartialFailureException` - README `CreditInfo.Postgres.Linq2Db`, раздел «Пакетная запись».

## Так и не так

```csharp
// Так
builder.Entity<CreditReportRecord>()
    .HasSchemaName("creditreporting")
    .HasTableName("credit_reports")
    .Property(x => x.Id).HasColumnName("id").IsPrimaryKey()
    .Property(x => x.Status).HasColumnName("status")
    .Property(x => x.CreatedAt).HasColumnName("created_at");

var record = await runner.ExecuteAsync(
    (db, token) => db.GetTable<CreditReportRecord>().FirstOrDefaultAsync(x => x.Id == id, token),
    new PostgresLinqExecution { AllowDuplicateExecution = true },
    ct);

.Set(x => x.Status, CreditReportStatusValues.Ready)
.Set(x => x.UpdatedAt, _ => Sql.CurrentTzTimestamp)

// Не так
[Table("credit_reports")] internal sealed class CreditReportRecord           // атрибутный маппинг
(db, token) => Task.FromResult(db.GetTable<CreditReportRecord>().Where(...))  // IQueryable наружу
((DataConnection)db).ExecuteAsync("update ...")                               // приведение к DataConnection
.Property(x => x.Status).HasConversion(...)                                  // перечисление через конвертер
public DateTime CreatedAtUtc { get; set; }                                    // DateTime и суффикс Utc
.Set(x => x.UpdatedAt, DateTimeOffset.UtcNow)                                 // время смены состояния из приложения
foreach (var row in rows) { await runner.ExecuteAsync(...InsertAsync...); }   // пакетная запись циклом
```
