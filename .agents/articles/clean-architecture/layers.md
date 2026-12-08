---
when: добавляешь проект, тип, папку или ссылку между проектами сервиса; решаешь, куда положить новый файл
source: articles/clean-architecture/human.md
source_sha256: f612b8fa5ee9636f55dd8d7005ab02ce331add141bd4144d5da66883d93f9e3f
creditinfo: "0.7"
---

# Слои и проекты сервиса

Правила для профиля `service`. В легаси-сервисе следуй структуре проекта и не перестраивай её.

Образец структуры - `creditinfo-template/templates/service`. Если правило расходится с шаблоном, прав шаблон: следуй ему и отметь расхождение в отчёте по задаче.

## Правила

1. Ссылки между проектами только такие: хосты (`Api`, `Scheduler`, `Consumer`) -> `Application`, `Infrastructure`; `Infrastructure` -> `Application`, `Domain`; `Application` -> `Domain`, `Contracts`. `Domain` и `Contracts` не ссылаются на проекты сервиса. Другую ссылку не добавляй.
2. `Application` не ссылается на `Infrastructure` и на пакеты доступа к данным (`CreditInfo.Postgres*`, `CreditInfo.Migrations`, linq2db). `Domain` из пакетов `CreditInfo.*` ссылается только на `CreditInfo.Abstractions`.
3. Проекты `Domain` и `Tests.Domain` есть всегда. Нет инвариантов - оставь `Domain` пустым. Не создавай сущность со свойствами и без поведения, чтобы его заполнить.
4. Код в `Domain` появляется, когда сервис сам решает, допустима ли операция: недопустимые состояния и переходы, правило для нескольких сценариев.
5. Сущность: приватные сеттеры, приватный конструктор, `Create(...)` для новой и `Restore(...)` для сохранённой, изменение состояния только методами с проверкой. Время приходит параметром. Образец - `ServiceTemplate.Domain/Entities/Sample.cs`.
6. Нарушение правила домена - `DomainException` из `CreditInfo.Abstractions.Exceptions`. Свой базовый класс исключений не заводи.
7. В `Contracts` только DTO (`DTOs/{Ресурс}/`) и интеграционные события (`Events/`). Интерфейсов контроллеров и ссылок на `Domain` нет. XML-документация в `Contracts` обязательна.
8. DTO из `Contracts` - вход и выход хендлера напрямую. Дублирующие `Command`- и `Query`-типы не создавай. Тип входа, который не часть публичного контракта (фильтры GET-списка, вход задачи по расписанию), клади в `Application/{Ресурс}/{Операция}/`.
9. Куда класть - по таблице:

| Что | Куда |
|---|---|
| сущность, value object, перечисление | `Domain/Entities`, `Domain/ValueObjects`, `Domain/Enumerations` |
| интерфейс репозитория | `Domain/Repositories` |
| хендлер и всё, что нужно только ему | `Application/{Ресурс}/{Операция}/` |
| маппинг сущности в DTO для нескольких операций ресурса | `Application/{Ресурс}/{Entity}MappingExtensions.cs`, руками |
| общее для сервиса, не привязанное к ресурсу | `Application/Common/` |
| порт во внешний мир (`IDbQuery`, кэш, файлы, внешний API) | `Application/Interfaces/` |
| DTO и интеграционное событие | `Contracts/DTOs/{Ресурс}/`, `Contracts/Events/` |
| репозиторий, модель хранения, маппинг, класс запроса | `Infrastructure/Database/Repositories`, `Records`, `Mapping`, `Queries` |
| миграция | `Infrastructure/Migrations/V{NNNN}__{name}.sql` |
| клиент внешнего сервиса | `Infrastructure/Integrations/` |
| контроллер | `Api/Controllers/V{N}/` |
| адаптер сообщения Kafka | `Consumer/Messaging/` |
| регистрация в DI | `DependencyInjection.cs` своего слоя |

10. Папок `Abstractions/`, `Services/`, `Mapping/`, `Validation/`, `Exceptions/` в `Application` не создавай. Суффикс `Service` в `Application` запрещён.
11. Каждый слой регистрирует свои зависимости расширением `IHostApplicationBuilder`: `AddApplication()`, `AddInfrastructure()`, `AddApi()`.
12. Новый проект слоя - только по согласованию с человеком. Формат `{BoundedContext}.{Layer}.{Sublayer}`, не больше трёх сегментов, проекты одного уровня не ссылаются друг на друга.
13. Решение - `.slnx`, тестовые проекты в папке решения `/Tests/`. Структура тестового проекта повторяет структуру тестируемого.
14. Имена - по таблице раздела 12.7 статьи. Основное: `{Operation}Handler`, `{Entity}Dto`, `{Action}{Entity}Request`, `{Entity}Record`, `{Entity}Mapping`, `{Name}Query`, `{Name}Params`, `I{Entity}Repository`, `{Event}MessageHandler`. Аббревиатура в имени проекта - как слово: `Api`.

## Так и не так

```csharp
// Так: Contracts - плоский DTO, формат проверяют атрибуты
/// <summary>
/// Запрос на формирование кредитного отчёта.
/// </summary>
/// <param name="Inn">ИНН субъекта.</param>
public sealed record RequestCreditReportRequest(
    [Required, RegularExpression(@"^(\d{10}|\d{12})$")] string Inn);

// Не так
public sealed record CreditReportResponse(Inn Inn);            // Contracts ссылается на Domain, суффикс Response
public interface ICreditReportsController { }                  // интерфейса контроллера в Contracts нет
public sealed class CreditReport { public string Status { get; set; } = ""; } // анемичная сущность
// Application/Abstractions/IHandler.cs                         // IHandler - из CreditInfo.Abstractions
```
