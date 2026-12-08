---
when: пишешь или меняешь код на C#
source: articles/code-conventions/human.md
source_sha256: 31f3334a9afef6d03016c4a2caa62882c869a047f690f059c62613ea29fbf2ee
---

# Практики C#

`var`, null-операторы, pattern matching с приведением типов и большая часть стиля подсвечиваются или проверяются `.editorconfig`. Здесь то, что машина не решит.

## Главное правило

Понятность важнее компактности. Из двух вариантов выбирай тот, который средний разработчик команды поймёт с первого прочтения, даже если он длиннее. Если другое правило в конкретном месте делает код менее понятным, прав этот принцип.

```csharp
// Так
var hasSevereOverdue = subject.Loans
    .Where(loan => loan.IsActive)
    .Any(loan => loan.HasOverdueLongerThan(SevereOverdueDays));

if (hasSevereOverdue)

// Не так
if (subject.Loans.Any(l => l.ClosedAt is null && l.Overdue.Any(o => o.Days > 90 && o.Amount > 0)))
```

## Правила

1. Не вкладывай тернарные операторы. Больше одного условия - `if`/`else` или switch expression.
2. Switch expression - когда ветки простые и их немного. Вложенные паттерны, list patterns и паттерны глубже одного уровня свойств - только если они читаются проще обычного `if`.
3. LINQ - method syntax. Агрегации с побочными эффектами, несколько результатов за проход и сложную логику в лямбде пиши через `foreach`.
4. Интерполяция вместо конкатенации и `string.Format`. SQL никогда не собирается из значений конкатенацией или интерполяцией в обычную строку, только параметрами.
5. Ошибки передаются исключениями. Не возвращай `bool`, `null` или `Result<T>`, чтобы сообщить об ошибке. Какие типы исключений бросать, сказано в правилах стека.
6. Сообщение исключения на русском и без персональных данных. Исключение не логируй там, где бросаешь.
7. Текущее время - только из внедрённого `TimeProvider` (`GetUtcNow()`), не `DateTime.Now` и не `DateTime.UtcNow`. Время в UTC. Нужно время в нескольких местах одной операции - возьми один раз и передай.
8. В библиотеках с `net8.0` среди таргетов не используй API новее .NET 8 без `#if`. Возможности языка C# 13 и 14 использовать можно. Проверка - сборка под оба таргета.

## Так и не так

```csharp
// Так
var order = await _orders.FindAsync(orderId, cancellationToken)
    ?? throw new NotFoundException($"Заказ {orderId} не найден");

order.MarkProcessed(_timeProvider.GetUtcNow());

// Не так
if (order is null) return false;          // ошибка спрятана в bool
order.ProcessedAt = DateTime.Now;         // локальное время, не подменяется в тестах

var sql = $"select * from orders where id = {orderId}";   // SQL из строки
```
