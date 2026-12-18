using UniversityEscape.Cli;
using UniversityEscape.Core.Persistence;

new ConsoleGame(Console.In, Console.Out, new JsonGamePersistence()).Run();
