---
when: добавляешь или меняешь операцию сервиса - хендлер, метод контроллера, задачу по расписанию, обработку сообщения Kafka
source: articles/clean-architecture/human.md
source_sha256: f612b8fa5ee9636f55dd8d7005ab02ce331add141bd4144d5da66883d93f9e3f
creditinfo: "0.7"
---

# Хендлеры, контроллеры и адаптеры хостов

Правила для профиля `service`. В легаси-сервисе следуй коду проекта, в том числе если там уже есть медиатор.

Образцы: хендлеры - `ServiceTemplate.Application/Samples/*`, контроллер - `ServiceTemplate.Api/Controllers/V1/SamplesController.cs`, адаптер Kafka - `ServiceTemplate.Consumer/Messaging/SampleCreatedMessageHandler.cs`, задача - `ServiceTemplate.Scheduler/Program.cs` (`AddJob`).

## Хендлер

1. Одна операция - один хендлер `{Operation}Handler` в `Application/{Ресурс}/{Операция}/`. Папка ресурса - по ресурсу во множественном числе, а не по контроллеру.
2. Хендлер реализует `IHandler<TRequest, TResult>` из `CreditInfo.Abstractions.Handlers`. Свой интерфейс хендлера, `ICommandHandler`, `IQueryHandler` не заводи.
3. Хендлер регистрируется сканированием (`AddHandlers` в `AddApplication()`). Вручную не регистрируй.
4. В конструкторе только зависимости этой операции. Время - из `TimeProvider`.
5. Хендлер не вызывает другой хендлер и не используется как библиотечный метод. Общее выноси вниз: в класс запроса, репозиторий, Domain.
6. К БД хендлер обращается только через репозиторий или `IDbQuery` (файл `data-structure.md`).
7. Медиатор не подключай (`MediatR`, `ISender`, `IMediator`). Нужен - остановись и спроси человека: отступление только через ADR.
8. Похожие, но разные сценарии не объединяй флагами, режимами, необязательными параметрами. Общим может быть только то, что одинаково для всех вызывающих.
9. Проверки:
   - формат поля - атрибуты DataAnnotations на DTO в `Contracts`, в хендлере не повторяй;
   - инвариант - value object и сущность, `DomainException`;
   - правило по нескольким полям, существование связанных данных, уникальность - в хендлере, `BusinessValidationException` с ошибками по полям.
   FluentValidation, `{Operation}Validator` и фильтры валидации не используй.
10. Исключения в хендлере не лови и не логируй, их маппит и логирует `CreditInfo.AspNetCore`. Свои классы исключений и middleware не заводи.
11. В лог - идентификаторы, не персональные данные (ИНН, СНИЛС, ФИО, паспорт, почта).

## «Не найдено»

12. Операция над ресурсом, к которому обращается запрос (получить, изменить, отменить, деактивировать ресурс из URL), возвращает `null` или `false`. Контроллер отвечает 404.
13. Операция, для которой ресурс - входные данные (сформировать по нему что-то, создать дочерний объект), бросает `NotFoundException`.

## Контроллер

14. Контроллер в `Api/Controllers/V{N}/`, `[ApiVersion]` ровно одна, маршрут `api/v{version:apiVersion}/{ресурс}`.
15. Хендлер - параметром action-метода, не через конструктор и без `[FromServices]`.
16. В action один вызов хендлера и выбор HTTP-ответа по результату (`NotFound()`, `NoContent()`, `CreatedAtAction`). Без проверок, `try`/`catch` и вызовов нескольких хендлеров.

## Адаптеры Consumer и Scheduler

17. Адаптер сообщения Kafka - в `Consumer/Messaging/`, `{Event}MessageHandler`, `internal sealed`. Он разбирает тело и вызывает хендлер по интерфейсу `IHandler<,>`. Бизнес-логики нет. Невалидное тело - исключение, не тихий возврат.
18. Задача по расписанию привязывается к хендлеру `AddJob<TRequest, TResult>(name)` в `Program.cs`. Прикладных классов в `Scheduler` не создавай. Тип входа задачи - класс с публичным конструктором без параметров в папке операции.

## Так и не так

```csharp
// Так
[HttpGet("{id:guid}")]
public async Task<ActionResult<CreditReportDto>> GetReportById(
    Guid id,
    GetReportByIdHandler handler,
    CancellationToken ct)
{
    var report = await handler.HandleAsync(id, ct);

    return report is null ? NotFound() : Ok(report);
}

// Не так
public CreditReportsController(GetReportByIdHandler getById, RequestReportHandler request) { } // хендлеры в конструкторе

public async Task<IActionResult> RequestReport(RequestCreditReportRequest request, ...)
{
    if (request.Inn.Length != 10) { return BadRequest(); }       // проверка в контроллере
    var existing = await getSummaries.HandleAsync(...);         // второй хендлер
    return Ok(await sender.Send(new RequestReportCommand(...))); // медиатор
}

public sealed class RequestReportHandler(GetReportByIdHandler getById) { } // хендлер вызывает хендлер

logger.LogInformation("Отчёт для ИНН {Inn}", inn.Value);        // персональные данные в логе
```
