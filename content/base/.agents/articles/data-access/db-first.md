---
when: вызываешь хранимую функцию или процедуру, пишешь SQL через IPostgresCommandRunner, разбираешь ошибку функции, работаешь с источником DB-first
source: articles/data-access/human.md
source_sha256: e4acbed2e10c4f33bbe1dec44b7fce3b2d63f284f4777c28380742d47247e9a7
creditinfo: "0.7"
---

# DB-first: функции, процедуры и SQL

Образец: `ServiceTemplate.Infrastructure/Database/Queries/GenerateCreditReportQuery.cs`. Расхождение с правилом 9 (там XML-документация) - известное, пиши по правилу.

## Класс запроса

1. Вызов хранимой функции или процедуры - класс запроса `IDbQuery` сразу, с первого использования. Приватным методом репозитория или копией в другом классе не делай.
2. Запись через `IDbQuery` разрешена: чтение и запись по форме вызова не различаются.
3. Один класс запроса - одно обращение. Ветвление по флагу (`if (parameters.IsArchive)` с разными функциями) не пиши: два класса, выбор в хендлере.
4. Не предлагай функцию с параметром режима (`p_mode`). Нужно два поведения - две функции.

## Команда

5. Функция - `PostgresCommand.Function(schema, name)`, процедура - `PostgresCommand.Procedure(schema, name)`. Параметры - `.With(name, NpgsqlDbType.X, value)`, тип всегда явно, имя как в сигнатуре функции.
6. SQL:
   - короткий - `PostgresCommand.Sql($"...")`, значения подставляй интерполяцией, они станут параметрами;
   - длинный - `[StringSyntax("SQL")] private const string` и `PostgresCommand.SqlRaw(текст).With(...)`;
   - очень длинный - embedded resource `.sql` рядом с классом, читается один раз в `static readonly` поле.
7. Не собирай SQL конкатенацией, `string.Format`, интерполяцией в `string`. В `SqlRaw` интерполированную строку не передавай. Не клади SQL в конфигурацию и в файлы `Content`.
8. Схему или таблицу из конфигурации подставляй через `PostgresIdentifier.Parse(...)`. Значения через `PostgresIdentifier` не передавай.

## Правило владения

9. Читать справочные таблицы можно сырым SQL. Запись и логика - только через функции и процедуры. Пишешь в чужую таблицу через `Sql`/`SqlRaw` - остановись и спроси человека: отступление обосновывается в ревью.

## Контракт и ошибки

10. Над классом запроса - комментарий `//` (не `///`) с контрактом: полная сигнатура функции (схема, имя, параметры с типами, результат), когда возвращает `NULL`, бизнес-SQLSTATE и их смысл.
11. Бизнес-ошибку функции лови `catch (PostgresRaisedException ex) when (ex.SqlState == "CI001")` и бросай исключение `CreditInfo.Abstractions` (`DomainException`, `NotFoundException`, `BusinessValidationException`) с `ex` вторым аргументом. Код - константа в классе запроса.
12. Лови только коды из контракта. `PostgresRaisedException` без фильтра, `PostgresOperationException`, `Exception` не лови.
13. Не сопоставляй по `MessageText`, `Detail` и тексту сообщения. `P0001` (`RAISE` без `ERRCODE`) по коду не сопоставляется: оставь как есть и напиши в отчёте, что функции нужен код `CI***`.
14. Реестр кодов не заводи: коды функции описывает её класс запроса.

## Результат и повтор

15. Значение типа-значения - `ExecuteScalarValueAsync<T>`; строка - `ExecuteScalarAsync`; набор строк - `ExecuteListAsync`; особое чтение - `ExecuteReaderAsync`, reader не выноси из делегата; XML - `ExecuteXElementAsync` (`ExecuteXDocumentAsync` - только если нужен пролог); без результата - `ExecuteNonQueryAsync`.
16. Настройки XML-парсера не меняй.
17. `.AllowDuplicateExecution()` - для чтения. Для записи - только если она идемпотентна или повтор допустим по бизнес-логике, причину напиши комментарием. Нет - напиши комментарием, почему повтор запрещён.

## Так и не так

```csharp
// Так
// Контракт с базой бюро (источник bureau, схемой владеет команда БД):
// public.register_report_request(p_subject_id uuid, p_consent_id uuid) returns uuid.
// Возвращает идентификатор созданной заявки, NULL не возвращает.
// Бизнес-ошибки: CI001 - согласие субъекта отозвано.
internal sealed class RegisterReportRequestQuery(
    [FromKeyedServices(DependencyInjection.BureauSource)] IPostgresCommandRunner runner)
    : IDbQuery<RegisterReportRequestParams, Guid>
{
    private const string ConsentRevokedSqlState = "CI001";

    public async Task<Guid> ExecuteAsync(RegisterReportRequestParams parameters, CancellationToken ct)
    {
        // Без AllowDuplicateExecution: функция создаёт заявку, повтор создал бы вторую.
        var command = PostgresCommand.Function("public", "register_report_request")
            .With("p_subject_id", NpgsqlDbType.Uuid, parameters.SubjectId)
            .With("p_consent_id", NpgsqlDbType.Uuid, parameters.ConsentId);

        try
        {
            var requestId = await runner.ExecuteScalarValueAsync<Guid>(command, ct);

            return requestId
                ?? throw new ExternalServiceException(
                    DependencyInjection.BureauSource,
                    "Функция register_report_request не вернула идентификатор заявки.");
        }
        catch (PostgresRaisedException ex) when (ex.SqlState == ConsentRevokedSqlState)
        {
            throw new DomainException("Согласие субъекта отозвано.", ex);
        }
    }
}

// Не так
PostgresCommand.SqlRaw($"select * from tr_abonents where ogrn = '{ogrn}'");           // инъекция
PostgresCommand.Sql($"insert into requests.report_requests ...");                      // запись в чужую таблицу мимо функции
catch (PostgresRaisedException ex) when (ex.MessageText.Contains("отозвано"))          // сопоставление по тексту
catch (PostgresRaisedException ex) { logger.LogError(ex, "..."); throw; }              // ловля и лог всех ошибок
PostgresCommand.Function("public", "register_report_request").AllowDuplicateExecution() // повтор записи
```
