using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Cli;

internal sealed class GameDisplay(TextWriter output)
{
    public void WriteState(GameEngine engine)
    {
        output.WriteLine();
        output.WriteLine($"Dungeon: {engine.ActiveMaze.Name}");
        output.WriteLine($"Player: {engine.Player.Name}");
        output.WriteLine($"Lives: {engine.Player.Lives}");
        output.WriteLine($"Keys collected: {engine.CollectedKeys}/{engine.TotalKeys}");
        output.WriteLine(engine.MeetsExitRequirement
            ? "Gate open"
            : $"Gate locked · {engine.CollectedKeys} of {engine.RequiredKeys} keys collected");
        WriteInventory(engine.Player.Inventory);
        WriteMaze(engine.ActiveMaze, engine.MeetsExitRequirement);
    }

    public void WriteInventory(Inventory inventory)
    {
        output.WriteLine($"Inventory: Stun Guard ({inventory.CountPowerUps(StoredPowerUpType.StunGuard)}), "
            + $"Remove Wall ({inventory.CountPowerUps(StoredPowerUpType.RemoveWall)})");
    }

    public void WriteTurn(GameEngine engine, TurnResult result)
    {
        if (result.Error is TurnError error)
        {
            WriteError(error);
            return;
        }

        foreach (GameEvent gameEvent in result.Events)
        {
            output.WriteLine(gameEvent.Type switch
            {
                GameEventType.PlayerMoved => $"Player moved {gameEvent.Data.ToLowerInvariant()}.",
                GameEventType.KeyCollected => $"Key collected: {gameEvent.Data}",
                GameEventType.PowerUpCollected => $"Power-up collected: {PowerUpName(gameEvent.Data)}",
                GameEventType.PowerUpUsed => $"Power-up used: {PowerUpName(gameEvent.Data)}",
                GameEventType.SetCompleted => $"Key set completed: {gameEvent.Data}",
                GameEventType.RewardGranted => $"Reward received: {PowerUpName(gameEvent.Data)}",
                GameEventType.PlayerCaptured => "A guard caught you.",
                GameEventType.MazeRestarted => "All lives lost. You returned to the dungeon entrance.",
                GameEventType.MazeCompleted => "You escaped the dungeon!",
                _ => throw new ArgumentOutOfRangeException(nameof(result), gameEvent.Type, "Unknown game event.")
            });
        }

        WriteState(engine);
    }

    public void WriteError(TurnError error)
    {
        output.WriteLine(error switch
        {
            TurnError.OutOfBounds => "That move would take you outside the dungeon.",
            TurnError.BlockedByWall => "A wall blocks that move.",
            TurnError.PowerUpUnavailable => "That power-up is unavailable in your inventory.",
            TurnError.InvalidGuardNumber => "Choose a valid guard number.",
            TurnError.WallNotFound => "There is no removable wall at that location.",
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        });
    }

    private void WriteMaze(Maze maze, bool gateOpen)
    {
        output.WriteLine();
        output.Write("   ");
        for (int column = 0; column < maze.ColumnCount; column++)
        {
            output.Write($" {column,-2}");
        }

        output.WriteLine();
        for (int row = 0; row < maze.RowCount; row++)
        {
            output.Write($"{row,2} ");
            for (int column = 0; column < maze.ColumnCount; column++)
            {
                output.Write(SymbolAt(maze, new Coordinate(row, column), gateOpen));
            }

            output.WriteLine();
        }

        output.WriteLine("P Player   G Guard   K Key   S Stored power-up   I Instant power-up");
        output.WriteLine("= Wall     |_| Entrance     |#| Locked gate     | | Open gate     . Empty");
    }

    private static string SymbolAt(Maze maze, Coordinate location, bool gateOpen)
    {
        if (maze.HasPlayerAt(location))
        {
            return " P ";
        }

        if (maze.GetGuardsAt(location).Count > 0)
        {
            return " G ";
        }

        CellType cell = maze.GetCellTypeAt(location);
        if (cell == CellType.Wall)
        {
            return " = ";
        }

        IReadOnlyList<IItem> items = maze.GetItemsAt(location);
        if (items.Any(item => item is InstantPowerUp))
        {
            return " I ";
        }

        if (items.Any(item => item is StoredPowerUp))
        {
            return " S ";
        }

        if (maze.KeyMagnetsAt(location).Any(key => !key.IsFound))
        {
            return " K ";
        }

        return cell switch
        {
            CellType.Entrance => "|_|",
            CellType.Exit => gateOpen ? "| |" : "|#|",
            _ => " . "
        };
    }

    private static string PowerUpName(string type) => type switch
    {
        nameof(StoredPowerUpType.StunGuard) => "Stun Guard",
        nameof(StoredPowerUpType.RemoveWall) => "Remove Wall",
        nameof(InstantPowerUpType.ExtraLife) => "Extra Life",
        nameof(InstantPowerUpType.KeyMagnet) => "Key Magnet",
        _ => type
    };
}
