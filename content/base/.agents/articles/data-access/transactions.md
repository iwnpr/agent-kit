---
when: несколько команд к базе должны выполниться вместе, нужен снимок данных или уровень изоляции, пишешь в две базы, выбираешь повтор при сбое
source: articles/data-access/human.md
source_sha256: e4acbed2e10c4f33bbe1dec44b7fce3b2d63f284f4777c28380742d47247e9a7
creditinfo: "0.7"
---

# Транзакции и атомарность

Транзакция живёт в Infrastructure, в одном методе репозитория или класса запроса (`data-structure.md` статьи `clean-architecture`, правило 11).

## Когда

1. Транзакция нужна, если несколько команд должны примениться вместе, несколько чтений должны видеть один снимок или команде нужны `ReadOnly` и уровень изоляции. Одной обычной команде, в том числе вызову функции, транзакция не нужна.
2. Две команды без транзакции - два автокоммита. Не пиши код, который считает их атомарными.

## Как

3. `await using var tx = transactions.Begin();` - в том же методе, где выполняются команды. Обычный `using` не используй.
4. `Begin` не выноси в хелпер, особенно `async`: команды вызывающего кода пойдут мимо транзакции.
5. Транзакцию параметром не передавай: команды `IPostgresCommandRunner` и `IPostgresLinqRunner` того же источника внутри блока попадают в неё сами. Смешивать их в одной транзакции можно.
6. `await tx.CommitAsync(ct)` - явно, последней строкой блока.
7. Именованный источник: фабрику бери тем же ключом - `[FromKeyedServices({Name}Source)] IPostgresTransactionFactory`.
8. Команды внутри - последовательно. `Task.WhenAll`, `Task.Run`, fire-and-forget внутри блока не используй.
9. Вложенный `Begin` того же источника не пиши.
10. `AllowDuplicateExecution` внутри транзакции не используй.
11. Процедуру с `COMMIT`/`ROLLBACK` внутри в транзакции не вызывай.
12. Запись, которая должна сохраниться при откате (аудит, журнал ошибок), - после блока, не внутри.
13. Таймауты транзакции (`LockTimeout`, `IdleTimeout`, `MaxDuration`) не отключай и не увеличивай без причины. Причина - комментарием рядом с `PostgresTransactionOptions`.

## Повтор

14. Повтор отдельной команды при неизвестном исходе (`AllowDuplicateExecution`) - только вне транзакции: для чтения и для идемпотентной записи.
15. На `RepeatableRead` и `Serializable` используй `transactions.ExecuteWithRetryAsync(body, options, PostgresTransactionRetryPolicy.OnSerializationFailure(maxAttempts: 3), ct)`. В теле нет Kafka, HTTP, файлов и других внешних эффектов.

## Несколько источников

16. Транзакция привязана к одному источнику. Распределённых транзакций нет. Операция пишет в две базы - в отчёте опиши, что будет, если вторая запись упадёт после первой, и как это решено (повтор, идемпотентность, компенсация). Не решено в спеке - остановись и спроси человека.

## Так и не так

```csharp
// Так
await using var tx = transactions.Begin();

await runner.ExecuteAsync("CreditReports.UpdateStatus", (db, token) => ..., ct);
await runner.ExecuteAsync("CreditReports.AddStatusChange", (db, token) => ..., ct);

await tx.CommitAsync(ct);

// Не так
async Task<IPostgresTransaction> StartAsync() => transactions.Begin();         // Begin в хелпере
using var tx = transactions.Begin();                                         // не await using
await Task.WhenAll(first.ExecuteAsync(a, ct), second.ExecuteAsync(b, ct));   // параллельно в транзакции
await runner.ExecuteNonQueryAsync(logFailure, ct);                           // аудит внутри блока - откатится вместе с ним

await transactions.ExecuteWithRetryAsync(async token =>
{
    await runner.ExecuteNonQueryAsync(command, token);
    await producer.ProduceAsync(message, token);                             // внешний эффект повторится с транзакцией
}, options, retryPolicy, ct);
```
