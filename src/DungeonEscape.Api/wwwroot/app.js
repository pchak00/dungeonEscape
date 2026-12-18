import { api, ApiError } from "./api.js";
import { algorithmName, capitalize, eventMessage, renderBoard } from "./presentation.js";

import { hideRecords, showRecords } from "./records.js";

const byId = id => document.getElementById(id);
const menu = byId("menu");
const game = byId("game");
const form = byId("game-form");
const notice = byId("notice");
const board = byId("board");
const mode = byId("mode");
const guardDialog = byId("guard-dialog");
const confirmation = byId("confirmation");
const inventoryButtons = [...document.querySelectorAll("[data-power]")];
const movementButtons = [...document.querySelectorAll("[data-move]")];
const storageKey = "dungeonEscape.activeGame";

let activeId = readActiveId();
let state = null;
let catalog = null;
let busy = false;
let needsSync = false;
let choosingNext = false;
let targeting = null;
let confirmAction = null;
let recentEvents = [];
let recordsOrigin = "menu";

function readActiveId() {
    try {
        const value = localStorage.getItem(storageKey);
        return /^[A-Za-z0-9_-]{43}$/.test(value ?? "") ? value : null;
    } catch {
        return null;
    }
}

function saveActiveId(id) {
    activeId = id;
    try {
        if (id) localStorage.setItem(storageKey, id);
        else localStorage.removeItem(storageKey);
    } catch {
        // Sessions remain usable when browser storage is unavailable.
    }
    updateControls();
}

function setNotice(message = "") {
    notice.textContent = message;
    notice.hidden = !message;
}

function setOptions(select, options) {
    select.replaceChildren(...options.map(([value, label]) => new Option(label, value)));
}

function updateModeFields() {
    const selected = mode.value || "predefined";
    byId("dungeon-field").hidden = selected !== "predefined";
    byId("difficulty-field").hidden = selected !== "procedural";
    byId("dimensions-field").hidden = selected !== "classic";
    byId("seed-field").hidden = selected === "predefined";
    for (const id of ["rows", "columns"]) byId(id).required = selected === "classic";
    for (const id of ["rows", "columns", "seed"]) {
        byId(id).disabled = byId(id).closest("[hidden]") !== null;
    }
}

function updateControls() {
    const canPlay = !busy && !needsSync && state?.status === "playing";
    byId("continue-panel").hidden = !activeId || choosingNext;
    byId("continue").disabled = busy;
    byId("end-session").disabled = busy;
    byId("reload-catalog").disabled = busy;
    byId("start").disabled = busy || !catalog;
    byId("cancel-next").disabled = busy;
    byId("restart").disabled = busy || needsSync;
    byId("return-menu").disabled = busy;
    byId("refresh-state").disabled = busy;
    byId("refresh-state").hidden = !needsSync;
    byId("next-dungeon").hidden = state?.status !== "mazeCompleted";
    byId("next-dungeon").disabled = busy || needsSync || !catalog;
    for (const button of movementButtons) button.disabled = !canPlay;
    for (const button of inventoryButtons) {
        const count = inventoryCount(button.dataset.power);
        button.disabled = !canPlay || count === 0;
        button.setAttribute("aria-pressed", String(targeting === button.dataset.power));
    }
}

async function exclusive(action) {
    if (busy) return;
    busy = true;
    updateControls();
    try {
        await action();
    } catch (error) {
        setNotice(error instanceof ApiError ? error.message : "The server is unreachable. Check your connection and try again.");
    } finally {
        busy = false;
        updateControls();
    }
}

async function loadCatalog() {
    try {
        const [dungeons, difficulties] = await Promise.all([api.dungeons(), api.difficulties()]);
        const modeNames = { predefined: "Predefined dungeon", procedural: "Procedural dungeon", classic: "Classic custom dungeon" };
        setOptions(mode, dungeons.modes.map(value => [value, modeNames[value]]));
        setOptions(byId("dungeon"), dungeons.predefined.map(option =>
            [option.id, option.name + " · " + option.rows + " × " + option.columns]));
        setOptions(byId("difficulty"), difficulties.map(option =>
            [option.id, capitalize(option.id) + " · " + option.rows + " × " + option.columns]));
        byId("difficulty").value = "normal";
        setOptions(byId("algorithm"), dungeons.pathfindingAlgorithms.map(value => [value, algorithmName(value)]));
        for (const id of ["rows", "columns"]) {
            byId(id).min = dungeons.classicDimensions.minimum;
            byId(id).max = dungeons.classicDimensions.maximum;
        }
        catalog = dungeons;
        byId("reload-catalog").hidden = true;
        updateModeFields();
        setNotice();
    } catch (error) {
        byId("reload-catalog").hidden = false;
        throw error;
    }
}

function showMenu(next = false) {
    hideRecords();
    choosingNext = next;
    targeting = null;
    game.hidden = true;
    menu.hidden = false;
    byId("subtitle").textContent = next ? state.dungeonName + " escaped" : "Collect the keys. Reach the gate.";
    byId("menu-title").textContent = next ? "Choose next dungeon" : "New game";
    byId("name-field").hidden = next;
    byId("player-name").disabled = next;
    byId("algorithm-field").hidden = next;
    byId("algorithm").disabled = next;
    byId("cancel-next").hidden = !next;
    byId("start").textContent = next ? "Enter dungeon" : "Start game";
    updateModeFields();
    updateControls();
}

function showGame() {
    hideRecords();
    choosingNext = false;
    game.hidden = false;
    menu.hidden = true;
    drawGame();
}

function openRecords(history) {
    if (busy) return;
    recordsOrigin = game.hidden ? "menu" : "game";
    menu.hidden = true;
    game.hidden = true;
    setNotice();
    byId("subtitle").textContent = history ? "Completed dungeons in this session" : "Official procedural dungeons";
    showRecords(history ? activeId : null);
}

function drawCompletion(context) {
    const completed = state.status === "mazeCompleted";
    byId("completion").hidden = !completed;
    if (!completed) return;

    byId("final-score").textContent = new Intl.NumberFormat().format(state.finalScore);
    const values = [
        ["Keys", state.collectedKeys + " / " + state.requiredKeys],
        ["Turns", state.turnCount],
        ["Captures", state.captureCount],
        ["Lives", state.player.lives],
        [state.difficulty ? "Difficulty" : "Mode", context]
    ];
    if (state.seed !== null) values.push(["Seed", state.seed]);
    byId("completion-details").replaceChildren(...values.map(([label, value]) => {
        const item = document.createElement("div");
        const name = document.createElement("dt");
        const text = document.createElement("dd");
        name.textContent = label;
        text.textContent = value;
        item.append(name, text);
        return item;
    }));
}

function inventoryCount(type) {
    return state?.inventory.find(item => item.type === type)?.count ?? 0;
}

function drawGame() {
    const context = state.difficulty ? capitalize(state.difficulty) : state.mode === "classic" ? "Classic" : "Predefined";
    byId("subtitle").textContent = state.dungeonName + " · " + context;
    drawCompletion(context);
    const lives = byId("lives");
    lives.textContent = "♥".repeat(Math.min(state.player.lives, 5));
    lives.setAttribute("aria-label", state.player.lives + " lives");
    if (state.player.lives > 5) {
        const count = document.createElement("span");
        count.className = "life-count";
        count.textContent = " × " + state.player.lives;
        lives.replaceChildren("♥", count);
    }
    byId("key-count").textContent = state.collectedKeys + " / " + state.requiredKeys;
    byId("turn-count").textContent = state.turnCount;
    byId("seed-stat").hidden = state.seed === null;
    byId("seed-value").textContent = state.seed ?? "";
    const gate = byId("gate-status");
    gate.textContent = state.status === "mazeCompleted" ? "Dungeon escaped" : state.exitOpen ? "Gate open" : "Gate locked";
    gate.classList.toggle("open", state.exitOpen);
    byId("stun-count").textContent = inventoryCount("stunGuard");
    byId("wall-count").textContent = inventoryCount("removeWall");
    byId("pathfinding").textContent = "Pathfinding · " + algorithmName(state.pathfinding);
    byId("threat").hidden = !state.guards.some(guard => guard.mode === "pursuit");

    const hint = byId("target-hint");
    hint.hidden = !targeting;
    hint.textContent = targeting === "stunGuard" ? "Select a highlighted guard." :
        targeting === "removeWall" ? "Select a highlighted wall." : "";
    byId("cancel-target").hidden = !targeting;
    byId("event-log").replaceChildren(...(recentEvents.length ? recentEvents : [["", "No events yet."]]).map(([tone, message]) => {
        const item = document.createElement("li");
        item.className = tone;
        item.textContent = message;
        return item;
    }));
    renderBoard(board, state, targeting, chooseTarget);
    updateControls();
}

function applyState(next, resetLog = false) {
    if (resetLog || state?.gameId !== next.gameId) recentEvents = [];
    if (state?.gameId !== next.gameId || state.revision !== next.revision) {
        const events = next.events.map(eventMessage).filter(Boolean).reverse();
        recentEvents = [...events, ...recentEvents].slice(0, 8);
    }
    state = next;
    needsSync = false;
    targeting = null;
    saveActiveId(next.gameId);
}

function gameExpired() {
    state = null;
    recentEvents = [];
    needsSync = false;
    saveActiveId(null);
    showMenu();
    setNotice("That game has expired or ended. Start a new game to keep playing.");
}

async function loadGame(open) {
    if (!activeId) return;
    try {
        const next = await api.read(activeId);
        applyState(next);
        if (open) showGame();
        setNotice();
    } catch (error) {
        if (error instanceof ApiError && error.status === 404) gameExpired();
        else throw error;
    }
}

function selection() {
    const dungeon = { mode: mode.value };
    if (dungeon.mode === "predefined") {
        dungeon.dungeonId = Number(byId("dungeon").value);
    } else {
        if (byId("seed").value !== "") dungeon.seed = byId("seed").valueAsNumber;
        if (dungeon.mode === "procedural") dungeon.difficulty = byId("difficulty").value;
        else {
            dungeon.rows = byId("rows").valueAsNumber;
            dungeon.columns = byId("columns").valueAsNumber;
        }
    }
    return dungeon;
}

async function playAction(action, fields = {}) {
    if (!state || needsSync || busy) return;
    await exclusive(async () => {
        try {
            const next = await api.action(state.gameId, action, { expectedRevision: state.revision, ...fields });
            applyState(next, action === "restart" || action === "next-dungeon");
            showGame();
            setNotice();
        } catch (error) {
            await handleActionError(error);
        }
    });
}

async function handleActionError(error) {
    if (error instanceof ApiError && error.status === 404) {
        gameExpired();
        return;
    }
    if (error instanceof ApiError && error.code === "stale-revision") {
        try {
            await loadGame(!game.hidden);
            if (state) setNotice("The game changed in another request. The current state is now displayed.");
        } catch {
            requireSync();
        }
        return;
    }
    if (!(error instanceof ApiError) || error.status >= 500) {
        requireSync(error instanceof ApiError && error.code === "persistence-unavailable"
            ? error.message : undefined);
        return;
    }
    setNotice(error.message);
}

function requireSync(message = "The action result is unknown. Refresh the state before sending another action.") {
    needsSync = true;
    targeting = null;
    if (state) showGame();
    setNotice(message);
    updateControls();
}

function move(direction) {
    if (state?.status === "playing" && !targeting) void playAction("move", { direction });
}

function chooseTarget(choice) {
    if (busy || needsSync) return;
    if (choice.target) {
        void playAction("powerups", { type: "removeWall", target: choice.target });
    } else if (choice.guards.length === 1) {
        stun(choice.guards[0].id);
    } else {
        byId("guard-options").replaceChildren(...choice.guards.map(guard => {
            const button = document.createElement("button");
            button.type = "button";
            button.className = "primary";
            button.textContent = capitalize(guard.type) + " #" + guard.id;
            button.addEventListener("click", () => {
                guardDialog.close();
                stun(guard.id);
            });
            return button;
        }));
        guardDialog.showModal();
    }
}

function stun(id) {
    void playAction("powerups", { type: "stunGuard", guardId: id });
}

function confirm(title, detail, action) {
    byId("confirm-title").textContent = title;
    byId("confirm-text").textContent = detail;
    confirmAction = action;
    confirmation.showModal();
}

confirmation.addEventListener("close", () => {
    const action = confirmAction;
    confirmAction = null;
    if (confirmation.returnValue === "confirm") void action?.();
    confirmation.returnValue = "";
});

mode.addEventListener("change", updateModeFields);
form.addEventListener("submit", event => {
    event.preventDefault();
    if (!catalog || busy) return;
    if (choosingNext) {
        if (needsSync) {
            void exclusive(() => loadGame(true));
            return;
        }
        void playAction("next-dungeon", { dungeon: selection() });
        return;
    }

    void exclusive(async () => {
        const next = await api.create({
            playerName: byId("player-name").value.trim(),
            dungeon: selection(),
            pathfinding: byId("algorithm").value
        });
        applyState(next, true);
        showGame();
        setNotice();
    });
});

byId("menu-leaderboard").addEventListener("click", () => openRecords(false));
byId("game-leaderboard").addEventListener("click", () => openRecords(false));
byId("menu-history").addEventListener("click", () => openRecords(true));
byId("game-history").addEventListener("click", () => openRecords(true));
byId("records-back").addEventListener("click", () => recordsOrigin === "game" && state ? showGame() : showMenu());
byId("continue").addEventListener("click", () => void exclusive(() => loadGame(true)));
byId("reload-catalog").addEventListener("click", () => void exclusive(loadCatalog));
byId("refresh-state").addEventListener("click", () => void exclusive(() => loadGame(true)));
byId("cancel-next").addEventListener("click", showGame);
byId("next-dungeon").addEventListener("click", () => showMenu(true));
byId("return-menu").addEventListener("click", () => {
    setNotice();
    showMenu();
});
byId("end-session").addEventListener("click", () => confirm("End session?", "This removes the game and its progress.", () =>
    exclusive(async () => {
        try {
            const current = await api.read(activeId);
            await api.end(current.gameId, current.revision);
            saveActiveId(null);
            state = null;
            recentEvents = [];
            needsSync = false;
            setNotice("Game session ended.");
        } catch (error) {
            await handleActionError(error);
        }
    })));
byId("restart").addEventListener("click", () => confirm("Restart dungeon?",
    "The original layout and starting lives will be restored. Collected keys and inventory will be cleared.",
    () => playAction("restart")));
byId("cancel-target").addEventListener("click", () => {
    targeting = null;
    drawGame();
});
for (const button of inventoryButtons) {
    button.addEventListener("click", () => {
        targeting = targeting === button.dataset.power ? null : button.dataset.power;
        drawGame();
    });
}
for (const button of movementButtons) button.addEventListener("click", () => move(button.dataset.move));

const keyDirections = { w: "up", a: "left", s: "down", d: "right",
    arrowup: "up", arrowleft: "left", arrowdown: "down", arrowright: "right" };
document.addEventListener("keydown", event => {
    if (game.hidden || confirmation.open || guardDialog.open || event.ctrlKey || event.metaKey || event.altKey) return;
    const direction = keyDirections[event.key.toLowerCase()];
    if (!direction) return;
    event.preventDefault();
    if (!event.repeat) move(direction);
});

showMenu();
void exclusive(async () => {
    if (activeId) {
        try {
            await loadGame(false);
        } finally {
            const previousNotice = notice.textContent;
            await loadCatalog();
            if (previousNotice) setNotice(previousNotice);
        }
    } else {
        await loadCatalog();
    }
});
