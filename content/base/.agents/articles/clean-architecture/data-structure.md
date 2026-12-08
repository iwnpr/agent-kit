---
when: хендлеру нужны данные из БД или нужно их изменить; добавляешь репозиторий, класс запроса, модель хранения
source: articles/clean-architecture/human.md
source_sha256: f612b8fa5ee9636f55dd8d7005ab02ce331add141bd4144d5da66883d93f9e3f
creditinfo: "0.7"
---

# Доступ к данным: структура

Здесь только где что лежит и кто от чего зависит. Как писать сам запрос (API `CreditInfo.Postgres`, SQL, профили DB-first и code-first, транзакции, миграции), - в агентной версии статьи `data-access`: начни с `profiles.md`.

Образцы: репозиторий - `ServiceTemplate.Infrastructure/Database/Repositories/SampleRepository.cs`, класс запроса - `Database/Queries/GenerateCreditReportQuery.cs`, интерфейс - `ServiceTemplate.Application/Interfaces/IDbQuery.cs`, регистрация - `ServiceTemplate.Infrastructure/DependencyInjection.cs`.

## Правила

1. Хендлер обращается к БД только через интерфейс: репозиторий (`Domain/Repositories`) или `IDbQuery<TParams, TResult>` (`Application/Interfaces`). Раннеры, `DataConnection`, модели хранения в хендлер не передавай.
2. Репозиторий - только для агрегата: сущность загружается целиком, меняется своими методами, сохраняется. Операция, которая меняет состояние агрегата, идёт через репозиторий.
3. Нужна проекция в DTO, выборка с соединением таблиц, отчётная выборка, вызов хранимой функции или процедуры - класс запроса. В репозиторий методы «под экран» не добавляй.
4. Один класс запроса - одно обращение. Класс `{Name}Query`, `internal sealed`, в `Infrastructure/Database/Queries/` плоско.
5. У каждого класса запроса свой record параметров `{Name}Params`. Примитив (`Guid`, `string`) вместо record'а не используй. Record лежит в `Application/{Ресурс}/{Операция}/`; нужен нескольким операциям ресурса - в `Application/{Ресурс}/`; разным ресурсам - в `Application/Common/`.
6. Хендлер зависит от интерфейса `IDbQuery<{Name}Params, TResult>`, а не от класса запроса.
7. Результат класса запроса - DTO из `Contracts` или record. Сущность из класса запроса не возвращай.
8. Класс запроса регистрируй явно в `Infrastructure/DependencyInjection.cs`: `AddScoped<IDbQuery<{Name}Params, TResult>, {Name}Query>()`.
9. Code-first: модель хранения `{Entity}Record` (`internal sealed`) в `Database/Records`, явный fluent-маппинг `{Entity}Mapping` в `Database/Mapping`, `HasColumnName` на каждый столбец. Атрибуты маппинга на классах не используй. Сущность Domain на таблицу не маппь: репозиторий переводит запись в сущность через `Restore` и обратно.
10. Общий предикат для нескольких классов запросов - extension над `IQueryable<{Entity}Record>` в `Database/Extensions`. Из Application его не вызывай.
11. Атомарность:
    - между разными источниками данных её нет. Не пиши код, который на неё рассчитывает;
    - внутри одного источника - только `IPostgresTransactionFactory.Begin`, и только в Infrastructure. Нужно атомарно изменить несколько вещей - это один метод репозитория или один класс запроса;
    - в одной транзакции одного источника можно смешивать `IPostgresCommandRunner` и `IPostgresLinqRunner`;
    - команды внутри транзакции - последовательно, без `Task.WhenAll`.
12. Хендлер с логикой тестируется unit-тестом с подменой репозитория и `IDbQuery`. Хендлер-проброс отдельного теста не получает. Репозиторий и класс запроса - интеграционный тест в `Tests.Infrastructure`.

## Так и не так

```csharp
// Так
public sealed record GetReportSummariesParams(DateTimeOffset From, DateTimeOffset To);

public sealed class GetReportSummariesHandler(
    IDbQuery<GetReportSummariesParams, IReadOnlyList<CreditReportSummaryDto>> getSummaries)
    : IHandler<GetReportSummariesRequest, IReadOnlyList<CreditReportSummaryDto>>

internal sealed class GetReportSummariesQuery(IPostgresLinqRunner runner)
    : IDbQuery<GetReportSummariesParams, IReadOnlyList<CreditReportSummaryDto>>

// Не так
public sealed class GetReportSummariesHandler(IPostgresLinqRunner runner)       // раннер в хендлере
public sealed class GetReportHandler(GetReportSummariesQuery query)            // зависимость от класса, не от интерфейса
internal sealed class GetReportQuery(...) : IDbQuery<Guid, CreditReportDto>    // нет своего record'а параметров
Task<IReadOnlyList<CreditReport>> GetForDashboardAsync(...);                     // метод «под экран» в репозитории

await first.ExecuteAsync(parameters, ct);                                        // две записи без транзакции
await second.ExecuteAsync(parameters, ct);                                       // считаются атомарными
```
