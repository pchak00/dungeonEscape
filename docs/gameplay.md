# Playing Dungeon Escape

Choose a dungeon and pathfinding algorithm. In procedural mode, leave the seed blank to generate one or enter a signed 32-bit seed to replay a layout with the same settings. Move with **WASD**, arrow keys, or the on-screen arrows. Use **Stun Guard** or **Wall Breaker** from the inventory, then select a highlighted guard or wall. Instant pickups such as Key Magnet activate when collected.

The browser stores the active session identifier. **Continue game** restores the committed dungeon after a page refresh or server restart. **Menu** leaves the session available and **End session** removes its saved progress. After escape, the browser shows the server-calculated score and offers the **Leaderboard**, **Run history**, and **Choose next dungeon**.

## Game rules

Collect the required keys and reach the gate. The Cellar requires two keys and The Catacombs requires three. Each successful move or activated stored power-up advances a turn. A Hunter with no route can try a random legal neighbor.

Extra Life and Key Magnet activate on pickup. Completing a key set awards a random stored power-up. Stun Guard prevents the selected guard from moving for five turns, and Wall Breaker removes the selected wall for the rest of the run.

On capture with lives remaining, you return to the entrance and keep collected keys, inventory, and removed walls. Losing the last life restores the original layout and starting lives and clears the inventory.

## Standalone CLI

```bash
dotnet run --project src/DungeonEscape.Cli
```

- Enter a number to choose a menu option. Choose **Move** and then enter **W**, **A**, **S**, or **D** to move one cell.
- Choose **Procedural dungeon**, select a difficulty, and enter a signed 32-bit seed or leave it blank. The seed is displayed during play and on resume. Enter it with the same difficulty to replay the original layout and placements.
- **Custom procedural dungeon (classic rules)** keeps the original 9–49 row and column options and requires 2 of 4 keys.
- Choose **Use a power-up** to select a numbered guard to stun or a wall to remove. Enter wall coordinates as the zero-based row followed by the zero-based column shown on the map.
- Step on Key Magnet to collect one random uncollected key. Complete a key set to earn a random stored power-up.
- After escaping, you can select another dungeon. Predefined and classic custom dungeons carry over your remaining lives and inventory. Starting a difficulty-based dungeon grants its configured lives and an empty inventory.

The game saves as `game.json` in the directory you launch it from. It autosaves when a maze starts and after each valid turn. Choose **Resume game** to continue an in-progress save, including supported legacy saves. Starting a new maze replaces the previous save.

## Procedural difficulty

| Difficulty | Grid | Enemies | Starting lives | Gate requirement | Placed power-ups |
| --- | --- | --- | ---: | ---: | ---: |
| Easy | 11 × 11 | 1 Sentinel | 5 | 2 of 4 (50%) | 6 |
| Normal | 21 × 21 | 1 Hunter, 1 Sentinel, 1 Wraith | 3 | 6 of 8 (70%, rounded up) | 4 |
| Hard | 31 × 31 | 2 Hunters, 1 Sentinel, 2 Wraiths | 2 | 12 of 12 (100%) | 2 |

Hunters chase every unstunned turn. Sentinels patrol, pursue within their Manhattan detection radius when they have a clear line of sight, and resume their patrol when sight is lost. Wraiths move on their first eligible turn and alternate between moving and skipping. Stunned turns pause their cadence.

Capture resets enemy positions, stuns, and behaviour state. Generation connects every key and the gate through walkable cells. Escaping also depends on enemy movement and the player's decisions.

