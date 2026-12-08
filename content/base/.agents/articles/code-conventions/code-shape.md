---
when: пишешь или меняешь класс, метод, конструктор
source: articles/code-conventions/human.md
source_sha256: 31f3334a9afef6d03016c4a2caa62882c869a047f690f059c62613ea29fbf2ee
---

# Форма кода

Форматирование, скобки, using и пространства имён задаёт `.editorconfig` и проверяет сборка. Руками не форматируй, настройки `.editorconfig` и анализаторов не меняй, предупреждения не подавляй.

## Правила

1. Один публичный тип - один файл с именем типа. Исключения: вложенные типы и маленький record параметров рядом с классом, который его использует.
2. Порядок членов: константы, статические поля, поля, конструкторы, `Dispose`, свойства, индексаторы, события, публичные методы, остальные методы, вложенные типы.
3. `#region` не используется.
4. Пороги: файл больше 400-500 строк, метод больше 30-40 строк, больше 4-5 параметров, вложенность больше 3 уровней. Если твой код переходит порог, остановись: предложи декомпозицию или запиши в отчёт по задаче, почему оставил как есть. Параметры объединяй в record.
5. Вложенность снижай ранним выходом и выделением методов.
6. Обычный конструктор или primary constructor - выбери одну форму на класс. В существующем классе сохраняй ту, что уже есть.
7. Зависимости из DI на `null` не проверяй.

## Так и не так

```csharp
// Так
public async Task HandleAsync(long orderId, CancellationToken cancellationToken)
{
    var order = await _orders.FindAsync(orderId, cancellationToken)
        ?? throw new NotFoundException($"Заказ {orderId} не найден");

    if (order.Status != OrderStatus.New)
    {
        throw new DomainException($"Заказ {orderId} уже обработан");
    }

    await ProcessAsync(order, cancellationToken);
}

// Не так
public OrderService(IOrderRepository orders)
{
    _orders = orders ?? throw new ArgumentNullException(nameof(orders)); // DI не передаст null
}

public async Task HandleAsync(long orderId, CancellationToken cancellationToken)
{
    var order = await _orders.FindAsync(orderId, cancellationToken);
    if (order != null)
    {
        if (order.Status == OrderStatus.New)
        {
            if (order.Items.Count > 0)
            {
                // ...
            }
        }
    }
}
```
