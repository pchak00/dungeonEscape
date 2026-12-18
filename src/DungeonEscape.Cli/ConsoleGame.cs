using System.Globalization;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Cli;

internal sealed class ConsoleGame(TextReader input, TextWriter output, IGamePersistence persistence)
{
    private const string MainMenu = """
        1. New game
        2. Resume game
        3. Quit
        """;

    private const string MazeMenu = """
        Choose a dungeon
        1. The Cellar (6 x 8)
        2. The Catacombs (9 x 12)
        3. Procedural dungeon
        4. Custom procedural dungeon (classic rules)
        """;

    private const string TurnMenu = """
        1. Move
        2. Use a power-up
        3. Quit
        """;

    private const string PowerUpMenu = """
        Choose a power-up
        1. Stun Guard
        2. Remove Wall
        3. Cancel
        """;

    private const string ContinueMenu = """
        Enter another dungeon?
        1. Yes
        2. Quit
        """;

    private readonly GameDisplay display = new(output);
    private bool endOfInput;

    public void Run()
    {
        output.WriteLine("Dungeon Escape");
        while (!endOfInput)
        {
            GameEngine? engine;
            switch (ReadChoice(MainMenu, 3))
            {
                case 1:
                    engine = CreateGame();
                    break;
                case 2:
                    engine = ResumeGame();
                    break;
                default:
                    output.WriteLine("Thanks for playing!");
                    return;
            }

            if (engine is not null)
            {
                PlaySession(engine);
                break;
            }
        }

        output.WriteLine("Thanks for playing!");
    }

    private GameEngine? CreateGame()
    {
        while (!endOfInput)
        {
            output.WriteLine("Enter your player name");
            string? name = ReadInput();
            if (name is null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                return new GameEngine(new Player(name, new Coordinate(0, 0), new Inventory()), persistence);
            }

            output.WriteLine("Player name cannot be blank.");
        }

        return null;
    }

    private GameEngine? ResumeGame()
    {
        try
        {
            GameEngine? engine = GameEngine.ResumeGame(persistence);
            if (engine is null)
            {
                output.WriteLine("No in-progress save found.");
            }

            return engine;
        }
        catch (GamePersistenceException error)
        {
            output.WriteLine(error.Message);
            return null;
        }
    }

    private void PlaySession(GameEngine engine)
    {
        try
        {
            do
            {
                if (engine.Status != GameStatus.Playing && !StartMaze(engine))
                {
                    return;
                }

                display.WriteState(engine);
                PlayTurns(engine);
            }
            while (engine.Status == GameStatus.MazeCompleted && ReadChoice(ContinueMenu, 2) == 1);
        }
        catch (GamePersistenceException error)
        {
            output.WriteLine(error.Message);
        }
    }

    private bool StartMaze(GameEngine engine)
    {
        switch (ReadChoice(MazeMenu, 4))
        {
            case int mazeId when mazeId is 1 or 2:
                engine.StartMaze(mazeId);
                return true;
            case 3:
                return StartProceduralDungeon(engine);
            case 4:
                if (ReadDimension("rows") is not int rows || ReadDimension("columns") is not int columns)
                {
                    return false;
                }

                if (!TryReadSeed(out int? seed))
                {
                    return false;
                }

                engine.StartGeneratedMaze(rows, columns, seed);
                return true;
            default:
                return false;
        }
    }

    private bool StartProceduralDungeon(GameEngine engine)
    {
        Difficulty[] difficulties = Enum.GetValues<Difficulty>();
        string options = string.Join(Environment.NewLine, difficulties.Select((difficulty, index) =>
        {
            DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(difficulty);
            return $"{index + 1}. {difficulty} ({configuration.Rows} x {configuration.Columns}, "
                + $"enemies {configuration.EnemyCount}, lives {configuration.StartingLives})";
        }));

        if (ReadChoice($"Choose a difficulty{Environment.NewLine}{options}", difficulties.Length) is not int choice
            || !TryReadSeed(out int? seed))
        {
            return false;
        }

        engine.StartProceduralDungeon(DungeonDifficulties.GetConfiguration(difficulties[choice - 1]), seed);
        return true;
    }

    private bool TryReadSeed(out int? seed)
    {
        seed = null;
        output.WriteLine("Enter an integer seed or press Enter for a random seed");
        while (ReadInput() is string value)
        {
            if (value.Length == 0)
            {
                return true;
            }

            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                seed = parsed;
                return true;
            }

            output.WriteLine("Enter a whole number from -2147483648 to 2147483647 or leave it blank.");
        }

        return false;
    }

    private int? ReadDimension(string label)
    {
        output.WriteLine($"Enter the number of {label} ({DungeonGenerator.MinimumDimension}–{DungeonGenerator.MaximumDimension})");
        while (ReadInput() is string value)
        {
            if (int.TryParse(value, out int size)
                && size is >= DungeonGenerator.MinimumDimension and <= DungeonGenerator.MaximumDimension)
            {
                return size;
            }

            output.WriteLine($"Enter a whole number from {DungeonGenerator.MinimumDimension} to {DungeonGenerator.MaximumDimension}.");
        }

        return null;
    }

    private void PlayTurns(GameEngine engine)
    {
        while (!endOfInput && engine.Status == GameStatus.Playing)
        {
            TurnResult? turn;
            switch (ReadChoice(TurnMenu, 3))
            {
                case 1:
                    turn = MovePlayer(engine);
                    break;
                case 2:
                    turn = UsePowerUp(engine);
                    break;
                default:
                    return;
            }

            if (turn is not null)
            {
                display.WriteTurn(engine, turn);
            }
        }
    }

    private TurnResult? MovePlayer(GameEngine engine)
    {
        while (!endOfInput)
        {
            output.WriteLine("Move with W (up), A (left), S (down), or D (right)");
            string? command = ReadInput();
            if (command is null)
            {
                return null;
            }

            Direction? direction = command.ToUpperInvariant() switch
            {
                "W" => Direction.Up,
                "A" => Direction.Left,
                "S" => Direction.Down,
                "D" => Direction.Right,
                _ => null
            };
            if (direction is Direction move)
            {
                return engine.MovePlayer(move);
            }

            output.WriteLine("Enter W, A, S, or D.");
        }

        return null;
    }

    private TurnResult? UsePowerUp(GameEngine engine)
    {
        Inventory inventory = engine.Player.Inventory;
        if (inventory.IsEmpty)
        {
            output.WriteLine("Your inventory is empty.");
            return null;
        }

        display.WriteInventory(inventory);
        switch (ReadChoice(PowerUpMenu, 3))
        {
            case 1:
                return StunGuard(engine, inventory);
            case 2:
                return RemoveWall(engine, inventory);
            default:
                return null;
        }
    }

    private TurnResult? StunGuard(GameEngine engine, Inventory inventory)
    {
        if (inventory.CountPowerUps(StoredPowerUpType.StunGuard) == 0)
        {
            display.WriteError(TurnError.PowerUpUnavailable);
            return null;
        }

        IReadOnlyList<Guard> guards = engine.ActiveMaze.Guards;
        output.WriteLine("Choose a guard number");
        for (int index = 0; index < guards.Count; index++)
        {
            Coordinate location = guards[index].Location;
            output.WriteLine($"{index + 1}. {guards[index].Type} at ({location.Row}, {location.Column})");
        }

        string? choice = ReadInput();
        if (choice is null)
        {
            return null;
        }

        if (!int.TryParse(choice, out int guardNumber))
        {
            display.WriteError(TurnError.InvalidGuardNumber);
            return null;
        }

        return engine.UseStunPowerUp(guardNumber);
    }

    private TurnResult? RemoveWall(GameEngine engine, Inventory inventory)
    {
        if (inventory.CountPowerUps(StoredPowerUpType.RemoveWall) == 0)
        {
            display.WriteError(TurnError.PowerUpUnavailable);
            return null;
        }

        int? row = ReadCoordinate("Enter the wall row");
        if (row is not int wallRow)
        {
            return null;
        }

        int? column = ReadCoordinate("Enter the wall column");
        return column is int wallColumn ? engine.UseRemoveWallPowerUp(new Coordinate(wallRow, wallColumn)) : null;
    }

    private int? ReadCoordinate(string prompt)
    {
        output.WriteLine(prompt);
        string? value = ReadInput();
        if (value is null)
        {
            return null;
        }

        if (int.TryParse(value, out int coordinate) && coordinate >= 0)
        {
            return coordinate;
        }

        output.WriteLine("Enter a non-negative whole number.");
        return null;
    }

    private int? ReadChoice(string menu, int optionCount)
    {
        output.WriteLine(menu);
        while (!endOfInput)
        {
            string? inputValue = ReadInput();
            if (inputValue is null)
            {
                return null;
            }

            if (int.TryParse(inputValue, out int choice) && choice >= 1 && choice <= optionCount)
            {
                return choice;
            }

            output.WriteLine($"Enter a menu number from 1 to {optionCount}.");
        }

        return null;
    }

    private string? ReadInput()
    {
        string? line = input.ReadLine();
        endOfInput = line is null;
        return line?.Trim();
    }
}
