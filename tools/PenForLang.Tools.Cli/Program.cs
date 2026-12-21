using PenForLang.Tools.Cli;

// Русские сообщения команд assets: консоль Windows по умолчанию не UTF-8.
try
{
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
}
catch (IOException)
{
    // Вывод перенаправлен или консоли нет: кодировка не нужна.
}

return PflApp.Run(args, Console.Out, Console.Error);
