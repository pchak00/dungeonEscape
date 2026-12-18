using DungeonEscape.Cli;
using DungeonEscape.Core.Persistence;

new ConsoleGame(Console.In, Console.Out, new JsonGamePersistence()).Run();
