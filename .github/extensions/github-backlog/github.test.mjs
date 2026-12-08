import { test } from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { runInNewContext } from "node:vm";
import { loadProject } from "./github.mjs";
import { startServer } from "./server.mjs";

const pageInfo = { hasNextPage: false };
test("/backlog opens or focuses one canvas through the runtime and surfaces invalid arguments or failures", async () => {
    const manifest = JSON.parse(await readFile(new URL("extension.json", import.meta.url), "utf8"));
    const source = (await readFile(new URL("extension.mjs", import.meta.url), "utf8")).replace(/^import .*;\r?$/gm, "");
    let options;
    let fail = false;
    const opens = [];
    await runInNewContext(`(async () => { ${source} })()`, {
        manifest,
        joinSession: async value => {
            options = value;
            return { rpc: { canvas: { open: async input => {
                if (fail) throw new Error("Canvas unavailable");
                opens.push(JSON.parse(JSON.stringify(input)));
            } } } };
        },
        createCanvas: value => value,
        CanvasError: Error,
        loadProject,
        startServer: () => { throw new Error("Commands must use the runtime canvas API."); },
    });
    const command = options.interaction.commands.find(command => command.name === "backlog");
    assert.ok(command);
    await command.handler({ args: "" });
    await command.handler({ args: "   " });
    assert.deepEqual(opens, Array(2).fill({
        canvasId: "github-backlog", instanceId: "fingvibe-open-backlog", input: {},
    }));
    await assert.rejects(command.handler({ args: "unexpected" }), /Usage: \/backlog/);
    assert.equal(opens.length, 2);
    fail = true;
    await assert.rejects(command.handler({ args: "" }), /Canvas unavailable/);
});

function issue(id, state = "OPEN", overrides = {}) {
    return {
        id, isArchived: false,
        fieldValues: { nodes: [
            { name: "Ready", field: { name: "Status" } },
            { pullRequests: { nodes: [{ number: 12, url: "https://github.com/a/b/pull/12", state: "OPEN" }], pageInfo } },
        ] },
        content: {
            __typename: "Issue", number: 1, title: "<img src=x onerror=alert(1)>", state,
            body: "Detailed ticket description with a network probe.",
            repository: { nameWithOwner: "a/b" }, url: "https://github.com/a/b/issues/1",
            parent: { id: "epic-2", number: 2, title: "Epic", url: "https://github.com/a/b/issues/2" },
            subIssuesSummary: { total: 3, completed: 1, percentCompleted: 33 },
            assignees: { nodes: [{ login: "someone" }], pageInfo },
            labels: { nodes: [{ name: "type:task", color: "123456" }], pageInfo },
        },
        ...overrides,
    };
}
function response(nodes, next = false, cursor = null) {
    return { data: { user: { projectV2: {
        title: "Backlog", view: {
            name: "Open", filter: "is:open", layout: "TABLE_LAYOUT",
            groupByFields: { nodes: [{ name: "Parent issue" }] },
            sortByFields: { totalCount: 0 },
            fields: { nodes: [{ name: "Title" }, { name: "Status" }] },
        },
        items: { nodes, pageInfo: { hasNextPage: next, endCursor: cursor } },
    } } } };
}
function epicResponse(nodes, { next = false, cursor = null, total = nodes.length } = {}) {
    return { data: { node: { subIssues: {
        nodes, totalCount: total, pageInfo: { hasNextPage: next, endCursor: cursor },
    } } } };
}

test("loads every page, preserves project order and maps the actual table fields", async () => {
    const cursors = [];
    const result = await loadProject(async (cursor, epicId) => {
        if (epicId) return epicResponse([]);
        cursors.push(cursor);
        return cursor ? response([issue("second")]) : response([
            issue("first"), issue("closed", "CLOSED"), issue("archived", "OPEN", { isArchived: true }),
            { id: "draft", content: { __typename: "DraftIssue" }, isArchived: false },
            { id: "redacted", content: null, isArchived: false },
        ], true, "next");
    });
    assert.deepEqual(cursors, [undefined, "next"]);
    assert.deepEqual(result.items.map(i => i.id), ["first", "second"]);
    assert.equal(result.items[0].status, "Ready");
    assert.deepEqual(result.items[0].assignees, ["someone"]);
    assert.equal(result.items[0].pulls[0].number, 12);
    assert.equal(result.items[0].parent.number, 2);
    assert.equal(result.items[0].subIssuesSummary.completed, 1);
    assert.equal(result.items[0].title, "<img src=x onerror=alert(1)>");
    assert.equal(result.items[0].body, "Detailed ticket description with a network probe.");
    assert.equal(result.unavailable, 1);
});

test("rejects partial API failures, missing access and repeated pagination cursors", async () => {
    await assert.rejects(loadProject(async () => ({ errors: [{ message: "Denied" }] })), /Denied/);
    await assert.rejects(loadProject(async () => ({ data: { user: null } })), /read:project/);
    await assert.rejects(loadProject(async () => response([], true, "same")), /pagination did not advance/);
    let calls = 0;
    await assert.rejects(loadProject(async () => {
        if (calls++) throw new Error("Page 2 failed");
        return response([issue("first")], true, "next");
    }), /Page 2 failed/);
});

test("does not silently approximate a changed saved view", async () => {
    for (const change of [
        { filter: "is:closed" }, { layout: "BOARD_LAYOUT" },
        { groupByFields: { nodes: [] } }, { sortByFields: { totalCount: 1 } },
    ]) {
        const value = response([]);
        Object.assign(value.data.user.projectV2.view, change);
        await assert.rejects(loadProject(async () => value), /saved view has changed/);
    }
});

test("reports nested truncation instead of implying a complete list", async () => {
    const value = issue("first");
    value.content.labels.pageInfo = { hasNextPage: true };
    const result = await loadProject(async (cursor, epicId) => epicId ? epicResponse([]) : response([value]));
    assert.equal(result.truncated, true);
});

test("Epic summaries paginate all direct children, include closed and non-project tasks, and load each parent once", async () => {
    const first = issue("first");
    first.fieldValues.nodes[0].name = "In Progress";
    const second = issue("second");
    second.content.url = "https://github.com/a/b/issues/3";
    second.fieldValues.nodes[0].name = "Done";
    const child = (id, state, name = null) => ({
        id, state, url: `https://github.com/a/b/issues/${id}`, status: name ? { name } : null,
    });
    const calls = [];
    const result = await loadProject(async (cursor, epicId) => {
        if (!epicId) return response([first, second]);
        calls.push([cursor, epicId]);
        return cursor ? epicResponse([
            child("3", "OPEN"), child("4", "OPEN", "In review"), child("5", "OPEN", "Backlog"),
        ], { total: 5 }) : epicResponse([
            child("1", "OPEN"), child("99", "CLOSED", "In progress"),
        ], { next: true, cursor: "children-next", total: 5 });
    });
    assert.deepEqual(calls, [[undefined, "epic-2"], ["children-next", "epic-2"]]);
    assert.deepEqual(result.items[0].parent.summary, { total: 5, done: 2, inProgress: 2 });
    assert.deepEqual(result.items[1].parent.summary, result.items[0].parent.summary);
    assert.equal(result.items.length, 2);
});

test("failed, inaccessible or incomplete Epic reads never publish partial summaries", async () => {
    for (const read of [
        () => ({ errors: [{ message: "Epic read denied" }] }),
        () => ({ data: { node: null } }),
        () => epicResponse([], { next: true, cursor: "same" }),
        () => epicResponse([null]),
        () => epicResponse([], { total: 1 }),
    ]) {
        await assert.rejects(loadProject(async (cursor, epicId) => epicId ? read() : response([issue("first")])),
            /denied|sub-issues|pagination|inaccessible/);
    }
});

test("loopback server serves only its assets and authenticated read-only endpoints", async t => {
    let calls = 0;
    const server = await startServer(async () => ({ items: [], revision: ++calls }));
    t.after(() => server.close());
    const origin = new URL(server.url).origin;
    const html = await fetch(server.url);
    assert.equal(html.status, 200);
    assert.match(await html.text(), /FingVibe backlog/);
    assert.match(html.headers.get("content-security-policy"), /script-src 'self'/);
    assert.equal((await fetch(`${origin}/state`)).status, 404);
    assert.equal((await fetch(`${server.url}..%2fextension.mjs`)).status, 404);
    assert.equal((await fetch(`${server.url}state`)).status, 200);
    assert.equal((await fetch(`${server.url}state`)).status, 200);
    assert.equal(calls, 1);
    const denied = await fetch(`${server.url}refresh`, { method: "POST" });
    assert.equal(denied.status, 403);
    assert.equal(calls, 1);
    const refreshed = await fetch(`${server.url}refresh`, {
        method: "POST", headers: { Origin: origin, "X-Canvas-Request": "1" },
    });
    assert.equal((await refreshed.json()).revision, 2);
});

test("refresh failures remain errors and retain the previous snapshot", async t => {
    let fail = false;
    const server = await startServer(async () => {
        if (fail) throw new Error("GitHub unavailable");
        return { items: ["previous"] };
    });
    t.after(() => server.close());
    await fetch(`${server.url}state`);
    fail = true;
    const result = await fetch(`${server.url}refresh`, {
        method: "POST", headers: { Origin: new URL(server.url).origin, "X-Canvas-Request": "1" },
    });
    assert.equal(result.status, 502);
    assert.match((await result.json()).error, /GitHub unavailable/);
    assert.deepEqual((await (await fetch(`${server.url}state`)).json()).items, ["previous"]);
});

test("agent refreshes notify the rendered canvas through the event stream", async t => {
    const server = await startServer(async () => ({ items: ["updated"] }));
    t.after(() => server.close());
    const controller = new AbortController();
    t.after(() => controller.abort());
    const response = await fetch(`${server.url}events`, { signal: controller.signal });
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    assert.match(decoder.decode((await reader.read()).value), /connected/);
    await server.refresh();
    assert.match(decoder.decode((await reader.read()).value), /"items":\["updated"\]/);
    await reader.cancel();
});

test("concurrent initial loads share one request and failed initial loads remain errors", async t => {
    let release;
    let calls = 0;
    const server = await startServer(() => {
        calls++;
        return new Promise(resolve => { release = resolve; });
    });
    t.after(() => server.close());
    const first = server.refresh();
    const second = server.refresh();
    assert.equal(calls, 1);
    release({ items: [] });
    assert.deepEqual(await first, await second);
    const failing = await startServer(async () => { throw new Error("Access denied"); });
    t.after(() => failing.close());
    const result = await fetch(`${failing.url}state`);
    assert.equal(result.status, 502);
    assert.match((await result.json()).error, /Access denied/);
});

async function mountPage(rows) {
    class Element {
        constructor(tag) {
            this.tagName = tag;
            this.children = [];
            this.attributes = {};
            this.handlers = {};
            this.style = { setProperty(name, value) { this[name] = value; } };
        }
        set textContent(value) { this.value = String(value); this.children = []; }
        get textContent() { return (this.value ?? "") + this.children.map(child => child.textContent).join(""); }
        append(...children) { this.children.push(...children); }
        prepend(child) { this.children.unshift(child); }
        replaceChildren(...children) { this.value = ""; this.children = children; }
        setAttribute(name, value) { this.attributes[name] = value; }
        addEventListener(name, handler) { this.handlers[name] = handler; }
        focus() { document.activeElement = this; }
        setSelectionRange(start, end) { this.selectionStart = start; this.selectionEnd = end; }
    }
    const elements = Object.fromEntries(["items", "loading", "error", "warning", "main", "legend", "font-controls"]
        .map(id => [id, new Element(id)]));
    let events;
    const requests = [];
    let fetchHandler = async () => ({ ok: true, json: async () => ({ items: rows }) });
    const document = {
        documentElement: new Element("html"),
        activeElement: null,
        getElementById: id => elements[id],
        querySelector: selector => elements[selector],
        createElement: tag => new Element(tag),
        createElementNS: (namespace, tag) => new Element(tag),
    };
    runInNewContext(await readFile(new URL("page.js", import.meta.url), "utf8"), {
        document,
        URL,
        EventSource: class { constructor() { events = this; } },
        fetch: (url, options) => {
            requests.push({ url, options });
            return fetchHandler(url, options);
        },
    });
    await new Promise(setImmediate);
    return { elements, events, requests, document, setFetch: handler => { fetchHandler = handler; } };
}

const rowFields = row => [row.children[0], row.children[1].children[0], ...row.children[1].children[1].children];

test("font controls resize text within bounds without fetching or losing filters, including an empty backlog", async () => {
    const rows = filterRows();
    const { elements, document, events, requests } = await mountPage(rows);
    const [decrease, increase] = elements["font-controls"].children;
    assert.equal(decrease.attributes["aria-label"], "Decrease font size");
    assert.equal(increase.attributes["aria-label"], "Increase font size");
    assert.equal(decrease.type, "button");
    assert.equal(increase.children[0].attributes["aria-hidden"], "true");
    const first = elements.items.children[0];
    badgeNamed(first.children[1].children[0], "Label: A").handlers.click();
    increase.handlers.click();
    assert.equal(document.documentElement.style["--canvas-font-size"], "14px");
    assert.equal(elements.items.children[0], first);
    assert.deepEqual(visibleNumbers(first), ["#1", "#2"]);
    for (let i = 0; i < 30; i++) increase.handlers.click();
    assert.equal(document.documentElement.style["--canvas-font-size"], "24px");
    assert.equal(increase.disabled, true);
    assert.equal(decrease.disabled, false);
    events.onmessage({ data: JSON.stringify({ items: rows }) });
    assert.equal(document.documentElement.style["--canvas-font-size"], "24px");
    assert.equal(elements["font-controls"].children[1], increase);
    assert.deepEqual(visibleNumbers(elements.items.children[0]), ["#1", "#2"]);
    for (let i = 0; i < 30; i++) decrease.handlers.click();
    assert.equal(document.documentElement.style["--canvas-font-size"], "10px");
    assert.equal(decrease.disabled, true);
    assert.equal(increase.disabled, false);
    events.onmessage({ data: JSON.stringify({ items: [] }) });
    assert.equal(elements.legend.hidden, true);
    increase.handlers.click();
    assert.equal(document.documentElement.style["--canvas-font-size"], "11px");
    assert.equal(decrease.disabled, false);
    assert.equal(requests.length, 1);
});

test("compact grouped rows preserve PR icons and abbreviate badges at the exact 50% task threshold", async () => {
    const item = issue("first").content;
    const rows = ["open", "draft", "closed", "merged"].map((state, index) => ({
        ...item, number: 597 + index, status: "Todo", labels: item.labels.nodes,
        pulls: [{
            number: 800 + index, title: `PR ${state}`, url: `https://github.com/a/b/pull/${800 + index}`,
            state: state === "draft" ? "OPEN" : state.toUpperCase(), isDraft: state === "draft",
        }],
    }));
    const { elements, events } = await mountPage(rows);
    assert.equal(elements.items.children.length, 1);
    const group = elements.items.children[0];
    assert.equal(group.tagName, "details");
    assert.equal(group.children[0].textContent, "#2 Epic");
    assert.equal(group.children[0].className, "epic-heading");
    assert.equal(group.children[1].className, "children");
    assert.equal(group.open, true);
    assert.equal(group.children[1].children.length, 4);
    for (const [index, row] of group.children[1].children.entries()) {
        assert.deepEqual(row.children.map(child => child.className), ["number", "item-content"]);
        assert.deepEqual(row.children[1].children.map(child => child.className), ["title", "metadata"]);
        const fields = rowFields(row);
        assert.deepEqual(fields.map(child => child.className), ["number", "title", `pull ${["open", "draft", "closed", "merged"][index]}`, "badge label compact"]);
        assert.equal(fields[0].textContent, `#${597 + index}`);
        assert.equal(fields[1].textContent, item.title);
        assert.equal(fields[2].children[0].tagName, "svg");
        assert.match(fields[2].attributes["aria-label"], /open|draft|closed|merged/);
        assert.equal(row.textContent.includes("a/b"), false);
        assert.equal(row.textContent.includes("Epic"), false);
        assert.equal(fields[3].textContent, "");
        assert.equal(fields[3].attributes["aria-label"], "Label: type:task");
        assert.equal(fields[3].tagName, "button");
        assert.equal(fields[3].attributes["aria-pressed"], "false");
        assert.equal(fields[3].tabIndex, 0);
    }
    assert.deepEqual(elements.legend.children.map(child => child.textContent), ["Legend", "type:task"]);
    group.open = false;
    group.handlers.toggle();
    const otherParent = { number: 3, title: "Other Epic", url: "https://github.com/a/b/issues/3" };
    events.onmessage({ data: JSON.stringify({ items: [
        rows[0], { ...rows[1], parent: otherParent }, rows[2], { ...rows[3], parent: null },
    ] }) });
    const refreshed = elements.items.children;
    assert.deepEqual(refreshed.map(group => group.children[0].textContent), ["No parent issue", "#2 Epic", "#3 Other Epic"]);
    assert.equal(refreshed[0].children[1].className, undefined);
    assert.equal(refreshed[1].open, false);
    assert.deepEqual(refreshed[1].children[1].children.map(row => row.children[0].textContent), ["#597", "#599"]);
    assert.equal(refreshed[2].open, true);
    const epic = { ...rows[0], parent: null, labels: [{ name: "type:epic", color: "123456" }] };
    events.onmessage({ data: JSON.stringify({ items: [epic, rows[1]] }) });
    assert.deepEqual(elements.items.children.map(group => group.children[0].textContent), ["#2 Epic"]);
    events.onmessage({ data: JSON.stringify({ items: [
        epic, { ...rows[2], parent: null }, { ...epic, parent: item.parent },
    ] }) });
    assert.deepEqual(elements.items.children.map(group => group.children[0].textContent), ["No parent issue", "#2 Epic"]);
    assert.deepEqual(elements.items.children[0].children[1].children.map(row => row.children[0].textContent), ["#599"]);
    assert.equal(elements.items.children[1].children[1].children.length, 1);
    assert.equal(elements.items.children[1].children[1].children[0].className, "item epic");

    const label = name => ({ name, color: "123456" });
    const thresholdRows = rows.map((row, index) => ({
        ...row, labels: [
            label("type:task"),
            ...(index < 2 ? [label("half")] : []),
            ...(index === 0 ? [label("rare"), label("duplicate"), label("duplicate")] : []),
        ],
    }));
    events.onmessage({ data: JSON.stringify({ items: [
        epic, ...thresholdRows, { ...epic, parent: item.parent },
    ] }) });
    assert.deepEqual(elements.legend.children.map(child => child.textContent), ["Legend", "type:task", "half", "rare"]);
    const first = elements.items.children[0].children[1].children[0];
    assert.equal(rowFields(first).find(child => child.attributes["aria-label"] === "Label: half").textContent, "");
    assert.equal(rowFields(first).find(child => child.attributes["aria-label"] === "Label: rare").className, "badge label compact large-dot");

    thresholdRows[1].labels = [label("type:task")];
    events.onmessage({ data: JSON.stringify({ items: thresholdRows }) });
    assert.deepEqual(elements.legend.children.map(child => child.textContent), ["Legend", "type:task", "half"]);
    assert.equal(rowFields(elements.items.children[0].children[1].children[0])
        .find(child => child.attributes["aria-label"] === "Label: half").className, "badge label compact large-dot");
    events.onmessage({ data: JSON.stringify({ items: [{ ...epic, parent: item.parent }] }) });
    assert.equal(elements.legend.hidden, true);
    assert.equal(elements.legend.children.length, 0);
    events.onmessage({ data: JSON.stringify({ items: [] }) });
    assert.equal(elements.legend.hidden, true);
    assert.equal(elements.items.children[0].textContent, "No open items.");
});

test("the next most frequent sub-50% label gets one larger dot, after text badges and in the legend", async () => {
    const item = { ...issue("first").content, pulls: [] };
    const label = name => ({ name, color: "123456" });
    const rows = Array.from({ length: 6 }, (_, index) => ({
        ...item, number: index + 1, status: index < 2 ? "In review" : "Todo",
        labels: [
            label("type:task"), ...(index < 3 ? [label("half")] : []),
            ...(index < 2 ? [label("next")] : []),
            ...(index === 0 ? [label("rare"), label("duplicate"), label("duplicate"), label("duplicate")] : []),
        ],
    }));
    const { elements } = await mountPage(rows);
    const first = elements.items.children[0].children[1].children[0];
    const badges = rowFields(first).filter(field => field.className.startsWith("badge"));
    const compactStart = badges.findIndex(field => field.className.includes("compact"));
    assert.ok(badges.slice(compactStart).every(field => field.className.includes("compact")));
    assert.deepEqual(badges.slice(compactStart).map(field => field.attributes["aria-label"]),
        ["Label: type:task", "Label: half", "Label: next"]);
    assert.equal(badgeNamed(first, "Status: In review").textContent, "In review");
    assert.equal(badgeNamed(first, "Label: duplicate").className, "badge label");
    assert.equal(badgeNamed(first, "Label: half").className, "badge label compact");
    const next = badgeNamed(first, "Label: next");
    assert.equal(next.className, "badge label compact large-dot");
    assert.equal(next.textContent, "");
    assert.deepEqual(elements.legend.children.map(child => child.textContent), ["Legend", "type:task", "half", "next"]);
    assert.equal(elements.legend.children.find(child => child.textContent === "next").className, "badge label large-dot");
    const legend = elements.legend.textContent;
    next.handlers.click();
    assert.deepEqual(visibleNumbers(elements.items.children[0]), ["#1", "#2"]);
    assert.equal(next.attributes["aria-pressed"], "true");
    assert.equal(elements.legend.textContent, legend);
});

test("ticket numbers show progress symbols, omit redundant status badges, and update with refreshed statuses", async () => {
    const item = { ...issue("first").content, labels: [], pulls: [] };
    const statuses = ["Todo", "Backlog", "Not started", "In progress", "In review", "Done", " in PROGRESS ", "", null, "Blocked", " tOdO "];
    const symbols = ["", "", "", "▶️", "▶️", "✅", "▶️", "", "", "", ""];
    const rows = statuses.map((status, index) => ({ ...item, number: index + 1, status }));
    const { elements, events } = await mountPage(rows);
    for (const [index, row] of elements.items.children[0].children[1].children.entries()) {
        const number = row.children[0];
        if (symbols[index]) {
            assert.equal(number.children[0].className, "status-icon");
            assert.equal(number.children[0].textContent, symbols[index]);
            assert.equal(number.children[0].attributes["aria-hidden"], "true");
            assert.equal(number.attributes["aria-label"], `#${index + 1}: ${statuses[index].trim()} (opens in browser)`);
        } else {
            assert.equal(number.children.length, 0);
            assert.equal(number.textContent, `#${index + 1}`);
        }
        const badges = rowFields(row).filter(field => field.className.startsWith("badge status"));
        assert.equal(badges.length, [0, 3, 6, 10].includes(index) ? 0 : 1);
    }
    events.onmessage({ data: JSON.stringify({ items: rows.map(row => ({ ...row, status: "Todo" })) }) });
    assert.ok(elements.items.children[0].children[1].children.every(row =>
        row.children[0].children.length === 0 && !rowFields(row).some(field => field.className.startsWith("badge status"))));
    assert.equal(elements.legend.hidden, true);
    events.onmessage({ data: JSON.stringify({ items: rows.map(row => ({ ...row, status: "In Progress" })) }) });
    assert.ok(elements.items.children[0].children[1].children.every(row =>
        row.children[0].children[0].textContent === "▶️" && !rowFields(row).some(field => field.className.startsWith("badge status"))));
    assert.equal(elements.legend.hidden, true);
});

test("refresh buttons fetch live data once, preserve groups, and retain rows on failure", async () => {
    const item = { ...issue("first").content, status: "Todo", labels: [], pulls: [] };
    const rows = [item, { ...item, parent: { ...item.parent, url: "https://github.com/a/b/issues/3" } }];
    const { elements, requests, setFetch } = await mountPage(rows);
    const buttons = () => elements.items.children.map(group => group.children[0].children.find(child => child.className === "refresh"));
    const group = elements.items.children[0];
    group.open = false;
    group.handlers.toggle();
    let complete;
    setFetch(() => new Promise(resolve => { complete = resolve; }));
    let prevented = 0;
    const event = { preventDefault() { prevented++; }, stopPropagation() { prevented++; } };
    const pending = buttons()[0].handlers.click(event);
    assert.equal(prevented, 2);
    assert.ok(buttons().every(button => button.disabled));
    assert.equal(elements.main.attributes["aria-busy"], "true");
    await buttons()[1].handlers.click(event);
    assert.equal(requests.length, 2);
    assert.equal(requests[1].url, "refresh");
    assert.equal(requests[1].options.method, "POST");
    assert.equal(requests[1].options.headers["X-Canvas-Request"], "1");
    complete({ ok: true, json: async () => ({ items: rows }) });
    await pending;
    assert.equal(elements.items.children[0].open, false);
    assert.ok(buttons().every(button => !button.disabled));
    assert.equal(elements.main.attributes["aria-busy"], "false");

    const previous = elements.items.children[0];
    setFetch(async () => ({ ok: false, json: async () => ({ error: "GitHub unavailable" }) }));
    await buttons()[0].handlers.click(event);
    assert.equal(elements.items.children[0], previous);
    assert.equal(elements.error.hidden, false);
    assert.match(elements.error.textContent, /GitHub unavailable.*\n.*stale/);
    assert.ok(buttons().every(button => !button.disabled));

    setFetch(async () => ({ ok: true, json: async () => ({ items: [] }) }));
    await buttons()[0].handlers.click(event);
    assert.equal(elements.error.hidden, true);
    assert.equal(elements.items.children[0].textContent, "No open items.");
    assert.equal(elements.items.children[1].className, "refresh");
    assert.equal(elements.items.children[1].disabled, false);
});

const groupControl = (group, className) => group.children[0].children.find(child => child.className.split(" ")[0] === className);
const visibleNumbers = group => group.children[1].children.filter(row => !row.hidden)
    .map(row => row.children[0].textContent.match(/#\d+/)[0]);
const badgeNamed = (row, name) => rowFields(row).find(field => field.attributes["aria-label"] === name);
const clickEvent = { preventDefault() {}, stopPropagation() {} };

function filterRows() {
    const item = { ...issue("first").content, status: "Todo", labels: [], pulls: [] };
    const label = name => ({ name, color: "123456" });
    return [
        { ...item, number: 1, title: "Alpha ticket", body: "Hidden phrase in the description", labels: [label("A"), label("B")] },
        { ...item, number: 2, title: "Hidden phrase in the title", body: "", labels: [label("A")] },
        { ...item, number: 3, title: "Charlie ticket", body: "Something else", labels: [label("B")] },
        { ...item, number: 4, title: "Another Epic's ticket", parent: { ...item.parent, url: "https://github.com/a/b/issues/3" }, labels: [label("A"), label("B")] },
    ];
}

test("Epic header summaries stay scoped to their parent, ignore local filters and update on refresh", async () => {
    const rows = filterRows().map(row => ({
        ...row,
        parent: { ...row.parent, summary: row.number === 4
            ? { total: 7, done: 2, inProgress: 1 }
            : { total: 45, done: 33, inProgress: 2 } },
    }));
    const { elements, events } = await mountPage(rows);
    const summary = group => groupControl(group, "group-title").children.find(child => child.className === "epic-summary");
    const [first, second] = elements.items.children;
    assert.equal(summary(first).textContent, "Σ 45 · ✅ 33 · ▶️ 2");
    assert.equal(summary(second).textContent, "Σ 7 · ✅ 2 · ▶️ 1");
    assert.equal(summary(first).attributes["aria-label"], "45 total tasks, 33 done, 2 in progress or review, 10 other open");
    badgeNamed(first.children[1].children[0], "Label: A").handlers.click();
    assert.deepEqual(visibleNumbers(first), ["#1", "#2"]);
    assert.equal(summary(first).textContent, "Σ 45 · ✅ 33 · ▶️ 2");
    const search = groupControl(first, "group-search");
    search.value = "no matching task";
    search.handlers.input();
    assert.deepEqual(visibleNumbers(first), []);
    assert.equal(summary(first).textContent, "Σ 45 · ✅ 33 · ▶️ 2");
    events.onmessage({ data: JSON.stringify({ items: [
        ...rows.map(row => ({ ...row, parent: { ...row.parent, summary: { total: 46, done: 34, inProgress: 1 } } })),
        { ...rows[0], parent: null },
    ] }) });
    assert.equal(summary(elements.items.children[0]), undefined);
    assert.equal(summary(elements.items.children[1]).textContent, "Σ 46 · ✅ 34 · ▶️ 1");
});

test("Epic progress partitions done, active and other open tasks, including full and empty states", async () => {
    const item = { ...issue("first").content, status: "Todo", labels: [], pulls: [] };
    const summaries = [
        { total: 10, done: 3, inProgress: 2 },
        { total: 4, done: 4, inProgress: 0 },
        { total: 4, done: 0, inProgress: 4 },
        { total: 4, done: 0, inProgress: 0 },
        { total: 0, done: 0, inProgress: 0 },
    ];
    const rows = summaries.map((summary, index) => ({
        ...item, parent: { ...item.parent, url: `https://github.com/a/b/issues/${index + 2}`, summary },
    }));
    const { elements } = await mountPage(rows);
    for (const [index, group] of elements.items.children.entries()) {
        const { total, done, inProgress } = summaries[index];
        const summary = groupControl(group, "group-title").children[0];
        const progress = summary.children.find(child => child.className === "epic-progress");
        assert.equal(summary.children[0].className, "epic-summary-text");
        assert.equal(progress.attributes["aria-hidden"], "true");
        const expected = [done, inProgress, total - done - inProgress].map(count => total ? count / total * 100 : 0);
        assert.deepEqual(progress.children.map(segment => segment.className), ["progress-done", "progress-active", "progress-open"]);
        progress.children.forEach((segment, i) => {
            assert.ok(Math.abs(parseFloat(segment.style.width) - expected[i]) < 0.000001);
            assert.equal(segment.textContent, "");
            assert.doesNotMatch(segment.title, /NaN|Infinity/);
        });
    }
});

test("badge filters use AND within one Epic, persist on refresh, and clear with the funnel", async () => {
    const rows = filterRows();
    const { elements, events, requests } = await mountPage(rows);
    let [first, second] = elements.items.children;
    const legend = elements.legend.textContent;
    assert.equal(groupControl(first, "clear-filters").disabled, true);
    badgeNamed(first.children[1].children[0], "Label: A").handlers.click();
    assert.deepEqual(visibleNumbers(first), ["#1", "#2"]);
    assert.deepEqual(visibleNumbers(second), ["#4"]);
    badgeNamed(first.children[1].children[0], "Label: B").handlers.click();
    assert.deepEqual(visibleNumbers(first), ["#1"]);
    badgeNamed(first.children[1].children[0], "Label: A").handlers.click();
    assert.deepEqual(visibleNumbers(first), ["#1"]);
    assert.equal(badgeNamed(first.children[1].children[0], "Label: A").attributes["aria-pressed"], "true");
    assert.equal(first.children[1].children[0].attributes["data-first-visible"], "true");
    assert.equal(first.children[1].children[0].attributes["data-last-visible"], "true");
    assert.equal(first.children[1].children[2].attributes["data-last-visible"], "false");
    assert.equal(elements.legend.textContent, legend);

    events.onmessage({ data: JSON.stringify({ items: rows }) });
    [first, second] = elements.items.children;
    assert.deepEqual(visibleNumbers(first), ["#1"]);
    assert.deepEqual(visibleNumbers(second), ["#4"]);
    assert.equal(groupControl(first, "clear-filters").disabled, false);
    groupControl(first, "clear-filters").handlers.click(clickEvent);
    assert.deepEqual(visibleNumbers(first), ["#1", "#2", "#3"]);
    assert.equal(groupControl(first, "clear-filters").disabled, true);
    assert.equal(badgeNamed(first.children[1].children[0], "Label: A").attributes["aria-pressed"], "false");
    assert.equal(requests.length, 1);
});

test("Epic search matches title OR description, combines with badges, and keeps editing focus", async () => {
    const rows = filterRows();
    const { elements, events, document } = await mountPage(rows);
    let [first, second] = elements.items.children;
    let search = groupControl(first, "group-search");
    search.focus();
    search.value = "  HIDDEN PHRASE  ";
    search.setSelectionRange(2, 8);
    search.handlers.input();
    assert.deepEqual(visibleNumbers(first), ["#1", "#2"]);
    assert.deepEqual(visibleNumbers(second), ["#4"]);
    assert.equal(document.activeElement, search);
    assert.equal(groupControl(first, "group-search"), search);
    assert.equal(search.className, "group-search has-query");
    badgeNamed(first.children[1].children[0], "Label: B").handlers.click();
    assert.deepEqual(visibleNumbers(first), ["#1"]);
    search.value = "no matching text";
    search.handlers.input();
    assert.deepEqual(visibleNumbers(first), []);
    assert.equal(first.children[2].hidden, false);
    assert.equal(groupControl(first, "clear-filters").disabled, false);
    groupControl(first, "clear-filters").handlers.click(clickEvent);
    assert.deepEqual(visibleNumbers(first), ["#1", "#2", "#3"]);
    assert.equal(search.value, "");
    assert.equal(first.children[2].hidden, true);

    search.value = "Hidden phrase";
    search.setSelectionRange(2, 8);
    search.handlers.input();
    events.onmessage({ data: JSON.stringify({ items: rows }) });
    [first, second] = elements.items.children;
    search = groupControl(first, "group-search");
    assert.deepEqual(visibleNumbers(first), ["#1", "#2"]);
    assert.deepEqual(visibleNumbers(second), ["#4"]);
    assert.equal(document.activeElement, search);
    assert.equal(search.selectionStart, 2);
    assert.equal(search.selectionEnd, 8);
    assert.equal(search.value, "Hidden phrase");
});
