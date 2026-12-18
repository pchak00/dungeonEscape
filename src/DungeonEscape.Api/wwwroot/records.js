import { api, ApiError } from "./api.js";
import { capitalize } from "./presentation.js";

const byId = id => document.getElementById(id);
const panel = byId("records");
const filters = byId("leaderboard-filters");
const wrapper = byId("records-table");
const status = byId("records-status");
const table = wrapper.querySelector("table");
const pageSize = 20;
let version = 0;
let sessionId = null;
let offset = 0;

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: "medium" });
const pointsFormat = new Intl.NumberFormat();

function renderTable(headers, rows) {
    const heading = document.createElement("tr");
    for (const label of headers) {
        const cell = document.createElement("th");
        cell.scope = "col";
        cell.textContent = label;
        heading.append(cell);
    }
    table.tHead.replaceChildren(heading);
    table.tBodies[0].replaceChildren(...rows.map(values => {
        const row = document.createElement("tr");
        for (const value of values) {
            const cell = document.createElement("td");
            cell.textContent = value;
            row.append(cell);
        }
        return row;
    }));
}

function dungeonLabel(run) {
    const label = run.difficulty ? capitalize(run.difficulty) : run.dungeonName;
    return run.seed === null ? label : label + " · " + run.seed;
}

async function load() {
    const request = ++version;
    wrapper.hidden = true;
    panel.setAttribute("aria-busy", "true");
    byId("history-pages").hidden = true;
    status.hidden = false;
    status.textContent = sessionId ? "Loading run history…" : "Loading leaderboard…";

    try {
        const difficulty = byId("rank-difficulty").value;
        const seed = byId("rank-seed").value;
        const query = {};
        if (difficulty) query.difficulty = difficulty;
        if (seed) query.seed = seed;
        const runs = sessionId ? await api.history(sessionId, offset, pageSize + 1) : await api.leaderboard(query);
        if (request !== version) return;

        const date = run => dateFormat.format(new Date(run.completedAt));
        const score = run => pointsFormat.format(run.score);
        if (sessionId) {
            renderTable(["Dungeon", "Score", "Keys", "Turns", "Captures", "Escaped"], runs.slice(0, pageSize).map(run =>
                [dungeonLabel(run), score(run), run.collectedKeys + " / " + run.requiredKeys,
                    run.turns, run.captures, date(run)]));
            byId("history-pages").hidden = offset === 0 && runs.length <= pageSize;
            byId("history-previous").disabled = offset === 0;
            byId("history-next").disabled = runs.length <= pageSize;
        } else {
            renderTable(["Rank", "Player", "Score", "Difficulty / seed", "Turns", "Escaped"], runs.map(run =>
                [run.rank, run.playerName, score(run), dungeonLabel(run), run.turns, date(run)]));
        }
        wrapper.hidden = runs.length === 0;
        status.hidden = runs.length > 0;
        status.textContent = sessionId ? "No completed runs in this session." : "No ranked runs match these filters.";
    } catch (error) {
        if (request !== version) return;
        status.textContent = error instanceof ApiError ? error.message : "Could not connect to the game server.";
        if (sessionId) {
            byId("history-pages").hidden = offset === 0;
            byId("history-previous").disabled = offset === 0;
            byId("history-next").disabled = true;
        }
    } finally {
        if (request === version) panel.setAttribute("aria-busy", "false");
    }
}

export function showRecords(id = null) {
    sessionId = id;
    offset = 0;
    panel.hidden = false;
    byId("records-title").textContent = id ? "Run history" : "Leaderboard";
    filters.hidden = Boolean(id);
    byId("records-back").focus();
    void load();
}

export function hideRecords() {
    version++;
    panel.hidden = true;
    panel.setAttribute("aria-busy", "false");
}

filters.addEventListener("submit", event => {
    event.preventDefault();
    void load();
});
byId("history-previous").addEventListener("click", () => {
    offset = Math.max(0, offset - pageSize);
    void load();
});
byId("history-next").addEventListener("click", () => {
    offset += pageSize;
    void load();
});
