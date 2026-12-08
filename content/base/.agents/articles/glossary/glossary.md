---
when: называешь тип, член или переменную по термину предметной области, разбираешь легаси-код, пишешь спеку, отчёт или документацию
source: articles/glossary/human.md
source_sha256: 575360f98046a5ce8597de500daffe3801cfd218cbe3ffb2d9e50bc2608cfe10
---

# Словарь терминов

## Правила

1. Термин из таблицы пиши в новом коде только так, как в колонке «В коде».
2. Аббревиатура длиннее двух букв - как слово: `Inn`, `Snils`, `Smev`.
3. Колонка «В легаси» - как этот термин называется в существующих сервисах. По ней понимай, о чём легаси-код. В легаси-сервисе следуй его коду и не переименовывай.
4. Термина нет в таблице и в коде проекта - остановись и спроси человека. Не придумывай перевод.
5. Встретил в легаси имя, которого нет в колонке «В легаси», но смысл совпадает с термином - отметь это в отчёте по задаче, чтобы его добавили в словарь.
6. В документации, спеках и отчётах пиши термины разработки из второй таблицы. Не используй слова из колонки «Не писать».

## Предметная область

| Термин | В коде | В легаси |
|---|---|---|
| БКИ | `CreditBureau` | префикс `Bureau` в именах БД и контекстов |
| Кредитная история (КИ) | `CreditHistory` | |
| Титульная / основная / дополнительная (закрытая) / информационная часть КИ | `TitlePart` / `MainPart` / `AdditionalPart` / `InformationalPart` | `SubjectTitleData` |
| Субъект КИ | `Subject` | `TdSubject`, `TeSubject`, `ParsedSubject` |
| Физическое лицо | `NaturalPerson` | `TdNaturalPersons`, `NaturalPersonSubject`, `PersonInfo` |
| Юридическое лицо | `LegalPerson` | `TdLegalPersons`, `LegalPersonSubject` |
| Источник формирования КИ | `Source` | `ISource`, `OrgSource`, `PersonSource` |
| Пользователь КИ | `CreditHistoryUser` | `User`, `TdUser`, `DBUser`, `AgentUser`, `DataUserInfo` |
| Кредитный отчёт | `CreditReport` | `HumanBureauCreditReports`, `OrganizationCreditReport` |
| Согласие субъекта | `Consent` | `TeConsentPurpose` (цель согласия) |
| ЦККИ | `Ckki` | `Ckki` |
| Код субъекта | `SubjectCode` | |
| Самозапрет на кредиты | `SelfForbidden` (не `Forbidden`) | `Forbidden` |
| ИНН, СНИЛС, ОГРН, СМЭВ | `Inn`, `Snils`, `Ogrn`, `Smev` | те же, `TdOgrn` |
| УКЭП / УНЭП | `QualifiedSignature` / `NonQualifiedSignature` | |
| Триггер | `Trigger` | `TriggerSubscribeData`, `TriggerUnsubscribeData` |

Не пиши `TitleData` и `InformationPart`: части КИ называются как в XSD кредитного отчёта.

Префиксы `Td`, `Te`, `Tr` в легаси - часть имени таблицы БД, а не термин.

В `notifications` `Source` - источник уведомлений, а не источник формирования КИ.

## Разработка

| Термин | В коде | Не писать |
|---|---|---|
| Хост | `Api`, `Scheduler`, `Consumer` | |
| Мигрирующий хост | нет | «владелец схемы» |
| Общая версия пакетов | нет | «флит» |
| Тег релиза | нет | |
| Профиль доступа к БД: DB-first (по умолчанию), code-first | нет | |
| Источник данных | `Postgres:{Name}`, ключ `{Name}Source` | |
| Именованный источник | `{Name}Source` | |
| Граница владения, правило владения | нет | |
| Хендлер | `{Operation}Handler` | «команда», «use case» |
| Класс запроса | `{Name}Query` | |
| Record параметров | `{Name}Params` | |
| Агрегат | `{Entity}`, `I{Entity}Repository` | |
| Модель хранения | `{Entity}Record` | «таблица», `{Entity}Table` |
| Порт | `I{Name}` в `Application/Interfaces` | |
| Адаптер хоста | контроллер, `{Event}MessageHandler` | |
| Ограниченный контекст | `{BoundedContext}` | |
| Спека | нет | «таска», «ТЗ» |
| Файл состояния | нет | |
| Отчёт по задаче | нет | |
| Профиль проекта: `service`, `library`, `legacy` | нет | |
| Операция | папка операции: `RequestReport` | |
| Ресурс | папка ресурса, мн. ч.: `CreditReports` | |
| Сущность | `{Entity}` в `Domain/Entities` | |
| Value object | `{Name}` в `Domain/ValueObjects` | |
| Доменное событие | `{Entity}{Action}Event` в `Domain/Events` | |
| Интеграционное событие | `{Entity}{Action}IntegrationEvent` в `Contracts/Events` | |
| DTO | `{Entity}Dto`, `{Action}{Entity}Request` | `{Entity}Response` |
| Обработчик верхнего уровня | нет | |
| Компенсация | нет | |
| Неизвестный исход | `ExecutionOutcomeUnknown` | |
| MR | нет | «PR», «пулл-реквест» |
| Автор MR (разработчик, который вёл задачу) | нет | |
| Ревью агентом | нет | |
| Приоритет замечания: блокер, важно, мелочь; вид замечания: вопрос | нет | «suggestion», «nit» |
| Блок «Обратить внимание» | нет | |
| Ветка задачи (`<тип>/DEV-XXXX-<описание>`) | нет | «фича-ветка», «рабочая ветка» |
| Локальная ветка агента (`local/DEV-XXXX`) | нет | |
| Перенос в ветку задачи | нет | |
| Автопилот | нет | |
