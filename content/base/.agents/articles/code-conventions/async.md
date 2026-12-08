---
when: пишешь асинхронный код, запускаешь операции параллельно, выбираешь Task или ValueTask
source: articles/code-conventions/human.md
source_sha256: 31f3334a9afef6d03016c4a2caa62882c869a047f690f059c62613ea29fbf2ee
---

# Асинхронный код

## Правила

1. Только `async`/`await`. `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` запрещены, в том числе после `Task.WhenAll`: результат забирай через `await`.
2. `CancellationToken` принимай во всех асинхронных методах и передавай дальше по цепочке.
3. `ConfigureAwait(false)` - только в коде библиотек. В коде сервисов не пиши.
4. Возвращай `Task`. `ValueTask` - только если измерение показало, что он нужен. Измерения нет - `Task`.
5. Независимые операции можно запускать через `Task.WhenAll`, кроме обращений к базе данных на одном соединении или внутри одной транзакции. Там запросы строго последовательно: одно соединение не выполняет два запроса одновременно.
6. Не делай обращения к базе параллельными ради ускорения, если спека этого не требует. Нужна параллельность к базе - отдельные соединения вне транзакции, и только по согласованию с человеком.

## Так и не так

```csharp
// Так: независимые внешние вызовы
var subjectTask = _subjectClient.GetAsync(subjectId, cancellationToken);
var scoreTask = _scoringClient.GetAsync(subjectId, cancellationToken);
await Task.WhenAll(subjectTask, scoreTask);

var subject = await subjectTask;
var score = await scoreTask;

// Так: запросы в транзакции по очереди
await using var transaction = _transactionFactory.Begin();
await _orders.LockAsync(orderId, cancellationToken);
await _payments.LockAsync(orderId, cancellationToken);
await transaction.CommitAsync(cancellationToken);

// Не так
await Task.WhenAll(
    _orders.LockAsync(orderId, cancellationToken),      // упадёт: одно соединение,
    _payments.LockAsync(orderId, cancellationToken));   // два запроса одновременно

var subject = subjectTask.Result;                       // .Result запрещён
```
