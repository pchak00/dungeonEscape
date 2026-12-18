export class ApiError extends Error {
    constructor(response, problem) {
        super(problem?.detail ?? problem?.title ?? "The server could not complete the request.");
        this.status = response.status;
        this.code = problem?.code;
    }
}

async function request(path, method = "GET", body) {
    const headers = { Accept: "application/json" };
    if (body !== undefined) headers["Content-Type"] = "application/json";
    const response = await fetch(path, {
        method, headers, cache: "no-store",
        body: body === undefined ? undefined : JSON.stringify(body)
    });

    if (!response.ok) {
        const problem = await response.json().catch(() => null);
        throw new ApiError(response, problem);
    }
    return response.status === 204 ? null : response.json();
}

function gamePath(id) {
    return "/api/games/" + encodeURIComponent(id);
}

export const api = {
    dungeons: () => request("/api/dungeons"),
    difficulties: () => request("/api/difficulties"),
    create: body => request("/api/games", "POST", body),
    read: id => request(gamePath(id)),
    leaderboard: filters => request("/api/leaderboard?" + new URLSearchParams(filters)),
    history: (id, offset, limit) => request(gamePath(id) + "/history?" + new URLSearchParams({ offset, limit })),
    action: (id, action, body) => request(gamePath(id) + "/" + action, "POST", body),
    end: (id, revision) => request(gamePath(id) + "?expectedRevision=" + revision, "DELETE")
};
