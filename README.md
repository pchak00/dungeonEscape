# Dungeon Escape

Dungeon Escape is a turn-based C# strategy game with a browser interface and a standalone console application. Collect enough keys to open the gate and escape before the guards catch you. The Cellar requires 2 of 4 keys, and The Catacombs requires 3 of 6.

## Run the web application

Install the .NET 10 SDK and run from the repository root.

```bash
dotnet run --project src/DungeonEscape.Api -- --urls http://localhost:5178
```

Open [the game](http://localhost:5178) in a browser. Choose a dungeon and pathfinding algorithm. In procedural mode, leave the seed blank to generate one or enter a signed 32-bit seed to replay a layout with the same settings. Move with **WASD**, arrow keys, or the on-screen arrows. Use **Stun Guard** or **Wall Breaker** from the inventory, then select a highlighted guard or wall. Instant pickups such as Key Magnet activate when collected.

The browser stores the active session identifier, so **Continue game** can open it after a refresh. **Menu** leaves the session running and **End session** removes it. After escape, **Choose next dungeon** applies the same progression rules as the console.

For a browser playthrough, start an Easy procedural dungeon with seed `-317` and BFS. The movement sequence `DDSSSSDDDDWWDDSSSSSSAA` reaches the gate. To check targeted power-ups, pick up a Stun Guard, select it in the inventory, then click the highlighted Sentinel. Refresh and choose **Continue game** to verify progress. To check session isolation, open a private window and start another game.
