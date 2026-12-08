---
when: пишешь try/catch, переводишь ошибку БД или внешнего сервиса, работаешь с отменой (OperationCanceledException), решаешь, кто логирует исключение
source: articles/error-handling/human.md
source_sha256: 1c7a96db41c962af66d83e268bbf28539e3cd0764e0ac011d7dc3c8153e398e0
creditinfo: "0.7"
---

# Где ловить исключения

Правила для профиля `service`. В легаси-сервисе следуй коду проекта.

## Образцы

- Перевод ошибки функции: `GenerateCreditReportQuery` в шаблоне.
- Клиент внешнего сервиса: клиенты в `Infrastructure/Integrations`.

## Правила

1. Исключение по умолчанию идёт наверх. `catch` разрешён только в трёх случаях: перевод на границе, компенсация с `throw;`, пакетная обработка элементов.
2. Если случай не подходит ни под один из трёх - остановись и спроси разработчика. Не добавляй `catch` «на всякий случай».
3. Перевод делается только в Infrastructure: класс запроса, клиент внешнего сервиса, адаптер сообщения. В хендлере, контроллере и Domain `catch` нет.
4. При переводе сохраняй исходное исключение внутренним: `new DomainException(message, ex)`. Переводи только известное и ожидаемое (конкретный `SqlState`, `HttpRequestException`, `JsonException`).
5. Переброс - `throw;`. Никогда `throw ex;`.
6. Бизнес-ошибку хранимой функции переводи в `DomainException` через `catch (PostgresRaisedException ex) when (ex.SqlState == "...")`. Остальные `PostgresRaisedException` и `PostgresOperationException` не ловятся.
7. Клиент внешнего сервиса переводит сетевую ошибку, таймаут, 5xx и неразбираемый ответ в `ExternalServiceException(ServiceName, сообщение, ex)`. Сообщение без адресов, хостов и текста чужой ошибки. Ответ, предусмотренный сценарием (чужой сервис вернул 404), возвращай результатом.
8. Компенсация: верни систему в согласованное состояние и брось то же исключение (`throw;`). Компенсирующий вызов делай с `CancellationToken.None`. Исключение не логируй и не подменяй.
9. Пакетная обработка: `try`/`catch` на элемент, не на весь цикл. В `catch` пиши `LogError` с идентификатором элемента (не содержимым). В конце запуска пиши итог (обработано, с ошибкой). Сбой самого запуска (источник недоступен) завершает запуск исключением после итога.
10. `OperationCanceledException` не ловится и не оборачивается. В разрешённом `catch (Exception)` ставь фильтр `when (ex is not OperationCanceledException)`.
11. Свой таймаут отличай от внешней отмены: `catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)`.
12. Исключение не логируется при броске, переводе и компенсации. Логирует верхний уровень: `CreditInfoExceptionHandler` (Api), консьюмер `CreditInfo.Kafka` (Consumer), Hangfire (Scheduler). Исключение пакетной обработки логирует сам цикл.
13. Не пиши свой цикл повторов поверх `CreditInfo.Postgres`: повторы делает пакет.
14. Ошибки старта (`ConfigurationValidationException`, `MigrationException`, незарегистрированная зависимость) не ловятся.
15. Молчаливый `catch`, `catch { return null; }` и `catch (Exception) { logger.LogError(...); throw; }` запрещены.

## Так и не так

```csharp
// Так: перевод ожидаемой бизнес-ошибки функции
try
{
    return await runner.ExecuteScalarValueAsync<Guid>(command, ct);
}
catch (PostgresRaisedException ex) when (ex.SqlState == "CI001")
{
    throw new DomainException("Отчёт по записи уже сформирован.", ex);
}

// Так: компенсация
try
{
    await storage.UploadAsync(key, content, ct);
}
catch (Exception)
{
    await files.MarkUploadFailedAsync(fileId, CancellationToken.None);
    throw;
}

// Не так: проглотили, залогировали и перебросили, стёрли стек
catch (Exception) { }
catch (Exception ex) { logger.LogError(ex, "Ошибка"); throw; }
catch (Exception ex) { throw ex; }
```
