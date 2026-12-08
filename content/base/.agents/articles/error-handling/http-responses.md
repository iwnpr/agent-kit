---
when: меняешь или проверяешь ответ Api на ошибку, выбираешь HTTP-статус, подключаешь обработчик исключений, настраиваешь контроллер
source: articles/error-handling/human.md
source_sha256: 1c7a96db41c962af66d83e268bbf28539e3cd0764e0ac011d7dc3c8153e398e0
creditinfo: "0.7"
---

# Ответ клиенту на ошибку

Правила для профиля `service`. В легаси-сервисе следуй коду проекта.

## Образцы

- Подключение: `AddCreditInfoAspNetCore()` и `UseCreditInfoAspNetCore()` в `Program.cs` шаблона.
- Свой обработчик для нестандартного статуса: `notifications`.

## Правила

1. Ответ на ошибку формирует `CreditInfo.AspNetCore` по RFC 9457 (`application/problem+json`). Не пиши свой middleware и свой обработчик исключений для стандартных статусов.
2. Маппинг: `NotFoundException` 404 (`not-found`), `BusinessValidationException` 400 (`validation-failed`, поле `errors`), `DomainException` и наследники 422 (`domain-rule-violated`), `ExternalServiceException` 502 (`upstream-failure`), любое другое 500 (`internal-error`).
3. `type` - идентификатор вида ошибки (`https://errors.creditinfo.ru/problems/{имя}`), а не рабочая ссылка. Страницы по адресу нет. Не делай переходов по нему и не обещай документацию.
4. `title` - стандартная фраза статуса. `detail` - сообщение исключения: для любого `CreditInfoException` во всех окружениях, для остальных только в Development. `traceId` есть всегда.
5. Контроллер не содержит `try`/`catch` и не выбирает статус по типу исключения. Он вызывает хендлер и выбирает ответ по результату (`null` или `false` - 404).
6. Ошибки атрибутов DataAnnotations на DTO обрабатывает ASP.NET Core, ответ 400 в своём формате (другие `type`, `title`, ключи `errors` - пути свойств модели). Это известное ограничение, не исправляй его в сервисе.
7. Потребителю API опирайся на статус и `type`. Не разбирай `detail` программно.
8. Статусы вне пункта 2 (409, 503, 413 и другие) библиотека не отдаёт. Выбор способа - решение разработчика в каждом случае. Известны два пути: контроллер выбирает статус по результату хендлера, или свой `IExceptionHandler` в `Api`, стоящий в конвейере раньше обработчика библиотеки, с ответом через `IProblemDetailsService`.
9. Стоп-условие: если нужен статус вне пункта 2, не выбирай путь сам. Остановись, опиши ситуацию и спроси разработчика, какой путь использовать.
10. 401, 403, 415 и 429 в статью не входят. Не добавляй их без запроса.

## Так и не так

```csharp
// Так: контроллер выбирает ответ по результату хендлера
var report = await handler.HandleAsync(new GetReportRequest(id), ct);

return report is null ? NotFound() : Ok(report);

// Не так: try/catch и статус по типу исключения в контроллере
try { ... }
catch (NotFoundException) { return NotFound(); }
catch (DomainException ex) { return UnprocessableEntity(ex.Message); }
```
