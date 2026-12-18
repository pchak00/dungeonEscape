const powerUpNames = {
    StunGuard: "Stun Guard",
    RemoveWall: "Wall Breaker",
    ExtraLife: "Extra Life",
    KeyMagnet: "Key Magnet"
};

const groundMarks = { StunGuard: "·", RemoveWall: "›", ExtraLife: "♥", KeyMagnet: "M" };
const guardMarks = { hunter: "H", sentinel: "S", wraith: "W" };

export const algorithmName = algorithm => algorithm === "aStar" ? "A*" : "BFS";
export const capitalize = text => text ? text[0].toUpperCase() + text.slice(1) : "";
const cellKey = cell => cell.row + "," + cell.column;

export function eventMessage(event) {
    const powerUp = powerUpNames[event.data] ?? event.data;
    switch (event.type) {
        case "keyCollected": return ["gain", "Key collected · " + event.data];
        case "powerUpCollected": return ["gain", "Picked up " + powerUp];
        case "powerUpUsed": return ["progress", powerUp + " activated"];
        case "setCompleted": return ["gain", "Key set complete · " + event.data];
        case "rewardGranted": return ["gain", "Reward · " + powerUp];
        case "playerCaptured": return ["warning", "A guard caught you. You lost a life."];
        case "mazeRestarted": return ["progress", event.data === "manual"
            ? "Dungeon restarted." : "Out of lives. The dungeon restarted."];
        case "mazeCompleted": return ["gain", "You escaped the dungeon!"];
        default: return null;
    }
}

function marker(className, text = "") {
    const element = document.createElement("span");
    element.className = "marker " + className;
    element.textContent = text;
    element.setAttribute("aria-hidden", "true");
    return element;
}

export function renderBoard(board, state, targeting, onTarget) {
    const wallCells = new Set(state.walls.map(cellKey));
    const keys = new Map(state.remainingKeys.map(key => [cellKey(key.position), key]));
    const items = new Map(state.groundPowerUps.map(item => [cellKey(item.position), item]));
    const guards = new Map();
    for (const guard of state.guards) {
        const key = cellKey(guard.position);
        if (!guards.has(key)) guards.set(key, []);
        guards.get(key).push(guard);
    }

    const entrance = cellKey(state.entrance);
    const exit = cellKey(state.exit);
    const player = cellKey(state.player.position);
    const fragment = document.createDocumentFragment();
    board.style.setProperty("--columns", state.columns);
    for (let row = 0; row < state.rows; row++) {
        for (let column = 0; column < state.columns; column++) {
            const key = cellKey({ row, column });
            const occupied = guards.get(key) ?? [];
            const targetWall = targeting === "removeWall" && wallCells.has(key);
            const targetGuard = targeting === "stunGuard" && occupied.length > 0;
            const targetable = targetWall || targetGuard;
            const tile = document.createElement(targetable ? "button" : "div");
            tile.className = "tile";
            tile.dataset.row = row;
            tile.dataset.column = column;
            const labels = [];
            if (wallCells.has(key)) {
                tile.classList.add("wall");
                labels.push("Wall");
            }
            if (key === entrance) {
                tile.classList.add("entrance");
                labels.push("Entrance");
            }
            if (key === exit) {
                tile.append(marker(state.exitOpen ? "gate open" : "gate"));
                labels.push(state.exitOpen ? "Open gate" : "Locked gate");
            }
            if (keys.has(key)) {
                tile.append(marker("key"));
                labels.push(keys.get(key).name);
            }
            if (items.has(key)) {
                const item = items.get(key);
                const style = item.type[0].toLowerCase() + item.type.slice(1);
                tile.append(marker("item " + style, groundMarks[item.type] ?? "+"));
                labels.push(powerUpNames[item.type] + (item.activatesImmediately ? " (activates on pickup)" : ""));
            }
            if (occupied.length) {
                for (const guard of occupied) {
                    labels.push("#" + guard.id + " " + capitalize(guard.type) +
                        (guard.stunTurnsRemaining > 0 ? " (stunned)" : ""));
                }
                const first = occupied[0];
                tile.append(marker("enemy " + first.type + (first.stunTurnsRemaining > 0 ? " stunned" : ""),
                    guardMarks[first.type]));
                if (occupied.length > 1) {
                    const count = document.createElement("span");
                    count.className = "group-count";
                    count.textContent = occupied.length;
                    tile.append(count);
                }
            }
            if (key === player) {
                tile.append(marker("player"));
                tile.dataset.player = "";
                labels.push("Player");
            }
            if (labels.length) tile.title = labels.join(" · ");
            if (targetable) {
                tile.type = "button";
                tile.classList.add("targetable");
                tile.setAttribute("aria-label", labels.join(" · ") + " at row " + row + ", column " + column);
                tile.addEventListener("click", () => onTarget(targetWall ? { target: { row, column } } : { guards: occupied }));
            }
            fragment.append(tile);
        }
    }
    board.replaceChildren(fragment);

    const playerTile = board.querySelector("[data-player]");
    const viewport = board.parentElement;
    const tileBounds = playerTile.getBoundingClientRect();
    const viewBounds = viewport.getBoundingClientRect();
    if (tileBounds.left < viewBounds.left || tileBounds.right > viewBounds.right - viewport.offsetWidth + viewport.clientWidth) {
        viewport.scrollLeft += tileBounds.left - viewBounds.left - viewport.clientWidth / 2;
    }
    if (tileBounds.top < viewBounds.top || tileBounds.bottom > viewBounds.bottom - viewport.offsetHeight + viewport.clientHeight) {
        viewport.scrollTop += tileBounds.top - viewBounds.top - viewport.clientHeight / 2;
    }
}
