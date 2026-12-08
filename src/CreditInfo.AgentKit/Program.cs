using CreditInfo.AgentKit;
using CreditInfo.AgentKit.Commands;
using CreditInfo.AgentKit.Content;

const string Help = """
                    agent-kit - набор правил, навыков и шаблонов для агентной разработки

                    Команды:
                      init     установить набор в проект
                      update   обновить набор до версии инструмента
                      check    проверить, что набор не правили руками и версии совпадают

                    Параметры:
                      --path <папка>        корень проекта (по умолчанию текущая папка)
                      --profile <имя>       только init: service | library | legacy (по умолчанию service)
                      --dry-run             только init и update: показать, что изменится
                      --force               перезаписать файлы без вопроса (init спрашивает подтверждение сам)
                      --version             версия набора
                    """;

try
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
    {
        Console.WriteLine(Help);
        return args.Length == 0 ? 2 : 0;
    }

    if (args[0] == "--version")
    {
        Console.WriteLine(Common.KitVersion);
        return 0;
    }

    var options = Options.Parse(args.Skip(1));
    var content = KitContent.Embedded();
    return args[0] switch
    {
        "init" => InitCommand.Run(options, content, Console.Out, Console.IsInputRedirected ? null : Console.In),
        "update" => UpdateCommand.Run(options, content, Console.Out),
        "check" => CheckCommand.Run(options, Console.Out),
        _ => Fail($"Неизвестная команда: {args[0]}"),
    };
}
catch (ArgumentException e)
{
    return Fail(e.Message);
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Ошибка: {e.Message}");
    return 1;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    Console.Error.WriteLine("Справка: agent-kit --help");
    return 2;
}
