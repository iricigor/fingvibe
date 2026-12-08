const $ = id => document.getElementById(id);
let snapshot;
let refreshing = false;
const refreshButtons = new Set();
const collapsed = new Set();
const filters = new Map();
const renderedGroups = new Map();
const text = (tag, value, className) => {
    const element = document.createElement(tag);
    element.textContent = value;
    if (className) element.className = className;
    return element;
};
function link(value, title) {
    const element = text("a", title);
    // GitHub text and URLs are untrusted; never insert API data as HTML.
    const url = new URL(value.url);
    if (url.protocol !== "https:" || url.hostname !== "github.com") return text("span", title);
    element.href = url.href;
    element.target = "_blank";
    element.rel = "noopener noreferrer";
    element.setAttribute("aria-label", `${title} (opens in browser)`);
    return element;
}
function pullLink(pull) {
    const state = pull.state === "OPEN" && pull.isDraft ? "draft" : pull.state.toLowerCase();
    const element = link(pull, `#${pull.number}`);
    element.className = `pull ${state}`;
    element.title = `${pull.title} (${state})`;
    element.setAttribute("aria-label", `Pull request #${pull.number}: ${pull.title}, ${state} (opens in browser)`);
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 16 16");
    svg.setAttribute("fill", "none");
    svg.setAttribute("stroke", "currentColor");
    svg.setAttribute("stroke-width", "1.5");
    svg.setAttribute("aria-hidden", "true");
    const path = document.createElementNS(svg.namespaceURI, "path");
    const shapes = {
        open: "M4 5v6m8-6v6M4 5a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm0 10a2 2 0 1 0 0-4 2 2 0 0 0 0 4ZM8 2h1a3 3 0 0 1 3 3M8 0v4m4 11a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z",
        merged: "M4 5v6m0-6a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm0 10a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm2-9c0 3 3 2 4 5m2 4a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z",
        closed: "M4 5v6m0-6a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm0 10a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm5-13 5 5m0-5-5 5",
        draft: "M4 5v6m0-6a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm0 10a2 2 0 1 0 0-4 2 2 0 0 0 0 4Zm8-12h.01M12 7h.01M12 11h.01",
    };
    path.setAttribute("d", shapes[state] ?? shapes.closed);
    path.setAttribute("stroke-linecap", "round");
    svg.append(path);
    element.prepend(svg);
    return element;
}
const isEpic = item => item.labels.some(label => label.name === "type:epic");
function itemBadges(item) {
    const status = (item.status || "No status").trim();
    const statusColors = {
        done: "var(--true-color-green, #1a7f37)",
        blocked: "var(--true-color-red, #cf222e)",
    };
    return [
        ...(["todo", "in progress"].includes(status.toLowerCase()) ? [] : [{
            key: `status:${status}`, name: status, kind: "status",
            color: statusColors[status.toLowerCase()] ?? "var(--text-color-muted, #59636e)",
        }]),
        ...item.labels.map(label => ({
            key: `label:${label.name}`, name: label.name, kind: "label",
            color: /^[0-9a-f]{6}$/i.test(label.color) ? `#${label.color}` : "var(--text-color-muted, #59636e)",
        })),
    ];
}
function badge(descriptor, compact = false, onSelect, largeDot = false) {
    const element = text(onSelect ? "button" : "span", "", `badge ${descriptor.kind}${compact ? " compact" : ""}${largeDot ? " large-dot" : ""}`);
    element.style.setProperty("--badge-color", descriptor.color);
    const dot = text("span", "", "badge-dot");
    dot.setAttribute("aria-hidden", "true");
    element.append(dot);
    const name = `${descriptor.kind === "status" ? "Status" : "Label"}: ${descriptor.name}`;
    element.title = name;
    if (onSelect) {
        element.type = "button";
        element.title = `Filter this group by ${name}`;
        element.setAttribute("aria-label", name);
        element.setAttribute("aria-pressed", "false");
        element.addEventListener("click", onSelect);
    }
    if (compact) {
        if (!onSelect) element.setAttribute("role", "img");
        element.setAttribute("aria-label", name);
        element.tabIndex = 0;
    } else {
        element.append(text("span", descriptor.name, "badge-text"));
    }
    return element;
}
function actionButton(label, pathData, className) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = className;
    button.title = label;
    button.setAttribute("aria-label", label);
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 16 16");
    svg.setAttribute("fill", "none");
    svg.setAttribute("stroke", "currentColor");
    svg.setAttribute("stroke-width", "1.5");
    svg.setAttribute("aria-hidden", "true");
    const path = document.createElementNS(svg.namespaceURI, "path");
    path.setAttribute("d", pathData);
    path.setAttribute("stroke-linecap", "round");
    path.setAttribute("stroke-linejoin", "round");
    svg.append(path);
    button.append(svg);
    return button;
}
function refreshButton() {
    const button = actionButton("Refresh backlog", "M13 5a5 5 0 1 0 1 5M13 1v4H9", "refresh");
    button.title = "Refresh all project items";
    button.setAttribute("aria-busy", String(refreshing));
    button.disabled = refreshing;
    button.addEventListener("click", event => {
        event.preventDefault();
        event.stopPropagation();
        return load(true);
    });
    refreshButtons.add(button);
    return button;
}
function filtersFor(key) {
    if (!filters.has(key)) filters.set(key, { badges: new Map(), query: "" });
    return filters.get(key);
}
function applyGroupFilters(key) {
    const group = renderedGroups.get(key);
    const state = filtersFor(key);
    const query = state.query.trim().toLowerCase();
    const selected = [...state.badges.keys()];
    const visible = [];
    for (const entry of group.entries) {
        const matches = selected.every(value => entry.keys.has(value)) &&
            (!query || entry.title.includes(query) || entry.body.includes(query));
        entry.row.hidden = !matches;
        entry.row.setAttribute("data-first-visible", "false");
        entry.row.setAttribute("data-last-visible", "false");
        if (matches) visible.push(entry.row);
        for (const { descriptor, element } of entry.badges) {
            element.setAttribute("aria-pressed", String(state.badges.has(descriptor.key)));
        }
    }
    visible[0]?.setAttribute("data-first-visible", "true");
    visible.at(-1)?.setAttribute("data-last-visible", "true");
    group.empty.hidden = visible.length > 0;
    group.search.className = `group-search${state.query ? " has-query" : ""}`;
    group.clear.disabled = !selected.length && !query;
    const terms = [...state.badges.values()].map(value => `${value.kind}: ${value.name}`);
    if (query) terms.push(`text: ${state.query.trim()}`);
    group.clear.title = terms.length ? `Clear filters: ${terms.join(" AND ")}` : "No filters to clear";
}
function setRefreshing(value) {
    refreshing = value;
    document.querySelector("main").setAttribute("aria-busy", String(value));
    for (const button of refreshButtons) {
        button.disabled = value;
        button.setAttribute("aria-busy", String(value));
    }
}
function render(value) {
    const focused = [...renderedGroups].find(([, group]) => group.search === document.activeElement);
    const selection = focused ? [focused[1].search.selectionStart, focused[1].search.selectionEnd] : null;
    snapshot = value;
    refreshButtons.clear();
    const visibleItems = snapshot.items.filter(item => item.parent || !isEpic(item));
    const tasks = visibleItems.filter(item => !isEpic(item));
    const occurrences = new Map();
    for (const item of tasks) {
        // A badge counts once per task, regardless of duplicate source labels.
        for (const descriptor of new Map(itemBadges(item).map(value => [value.key, value])).values()) {
            const entry = occurrences.get(descriptor.key) ?? { descriptor, count: 0 };
            entry.count++;
            occurrences.set(descriptor.key, entry);
        }
    }
    const common = new Map([...occurrences].filter(([, entry]) => entry.count * 2 >= tasks.length));
    const nextLabel = [...occurrences]
        .filter(([key, entry]) => entry.descriptor.kind === "label" && !common.has(key))
        .sort((a, b) => b[1].count - a[1].count)[0];
    if (nextLabel) common.set(...nextLabel);
    const compactOrder = new Map([...common.keys()].map((key, index) => [key, index]));
    const groups = renderedGroups;
    groups.clear();
    for (const item of visibleItems) {
        const key = item.parent?.url ?? "";
        if (!groups.has(key)) {
            const details = document.createElement("details");
            details.open = !collapsed.has(key);
            details.addEventListener("toggle", () => {
                if (details.open) collapsed.delete(key);
                else collapsed.add(key);
            });
            const heading = text("summary", "", item.parent ? "epic-heading" : "unparented-heading");
            const name = item.parent ? `#${item.parent.number} ${item.parent.title}` : "No parent issue";
            const state = filtersFor(key);
            const search = document.createElement("input");
            search.type = "search";
            search.className = "group-search";
            search.placeholder = "Search tickets...";
            search.setAttribute("aria-label", `Search ${name} by title or description`);
            search.value = state.query;
            search.addEventListener("click", event => event.stopPropagation());
            search.addEventListener("keydown", event => event.stopPropagation());
            search.addEventListener("input", () => {
                state.query = search.value;
                applyGroupFilters(key);
            });
            const clear = actionButton(`Clear filters for ${name}`, "M2 3h12L9.5 8.5V13l-3 1V8.5Z", "clear-filters");
            clear.addEventListener("click", event => {
                event.preventDefault();
                event.stopPropagation();
                state.badges.clear();
                state.query = "";
                search.value = "";
                applyGroupFilters(key);
            });
            const groupTitle = text("span", name, "group-title");
            if (item.parent?.summary) {
                const { total, done, inProgress } = item.parent.summary;
                const open = total - done - inProgress;
                const summary = text("span", "", "epic-summary");
                summary.append(text("span", `Σ ${total} · ✅ ${done} · ▶️ ${inProgress}`, "epic-summary-text"));
                summary.title = `${total} total tasks, ${done} done, ${inProgress} in progress or review, ${open} other open`;
                summary.setAttribute("role", "img");
                summary.setAttribute("aria-label", summary.title);
                const progress = text("span", "", "epic-progress");
                progress.setAttribute("aria-hidden", "true");
                for (const [kind, count, label] of [
                    ["done", done, "Done"], ["active", inProgress, "In progress or review"], ["open", open, "Other open"],
                ]) {
                    const percent = total ? count / total * 100 : 0;
                    const segment = text("span", "", `progress-${kind}`);
                    segment.style.setProperty("width", `${percent}%`);
                    segment.title = `${label}: ${count} (${percent.toFixed(1)}%)`;
                    progress.append(segment);
                }
                summary.append(progress);
                groupTitle.append(summary);
            }
            heading.append(groupTitle, search, clear, refreshButton());
            details.append(heading);
            const list = document.createElement("ul");
            if (item.parent) list.className = "children";
            const empty = text("p", "No tickets match these filters.", "empty no-matches");
            empty.setAttribute("role", "status");
            empty.hidden = true;
            details.append(list, empty);
            groups.set(key, { details, list, search, clear, empty, entries: [] });
        }
        const row = text("li", "", isEpic(item) ? "item epic" : "item");
        const number = link(item, `#${item.number}`);
        number.className = "number";
        const status = (item.status || "").trim().toLowerCase();
        const symbol = status === "done" ? "✅" : ["in progress", "in review"].includes(status) ? "▶️" : "";
        if (symbol) {
            const icon = text("span", symbol, "status-icon");
            icon.setAttribute("aria-hidden", "true");
            number.prepend(icon);
            number.title = item.status.trim();
            number.setAttribute("aria-label", `#${item.number}: ${item.status.trim()} (opens in browser)`);
        }
        const title = link(item, item.title);
        title.className = "title";
        const content = text("div", "", "item-content");
        const metadata = text("div", "", "metadata");
        for (const pull of item.pulls) metadata.append(pullLink(pull));
        const descriptors = itemBadges(item).sort((a, b) =>
            (compactOrder.get(a.key) ?? -1) - (compactOrder.get(b.key) ?? -1));
        const badges = descriptors.map(descriptor => {
            const element = badge(descriptor, common.has(descriptor.key), () => {
                filtersFor(key).badges.set(descriptor.key, descriptor);
                applyGroupFilters(key);
            }, descriptor.key === nextLabel?.[0]);
            metadata.append(element);
            return { descriptor, element };
        });
        content.append(title, metadata);
        row.append(number, content);
        groups.get(key).list.append(row);
        groups.get(key).entries.push({
            row, badges, keys: new Set(descriptors.map(value => value.key)),
            title: item.title.toLowerCase(), body: (item.body ?? "").toLowerCase(),
        });
    }
    const sections = [...groups].filter(([key]) => key !== "").map(([, group]) => group.details);
    if (groups.has("")) sections.unshift(groups.get("").details);
    $("items").replaceChildren(...sections);
    if (!groups.size) $("items").append(text("p", "No open items.", "empty"), refreshButton());
    for (const key of groups.keys()) applyGroupFilters(key);
    if (focused && groups.has(focused[0])) {
        const search = groups.get(focused[0]).search;
        search.focus({ preventScroll: true });
        if (selection.every(value => value !== null)) search.setSelectionRange(...selection);
    }
    $("legend").replaceChildren();
    $("legend").hidden = !common.size;
    if (common.size) {
        $("legend").append(text("span", "Legend", "legend-title"));
        for (const { descriptor } of common.values()) {
            $("legend").append(badge(descriptor, false, undefined, descriptor.key === nextLabel?.[0]));
        }
    }
    const warnings = [];
    if (snapshot.unavailable) warnings.push(`${snapshot.unavailable} inaccessible items could not be evaluated.`);
    if (snapshot.truncated) warnings.push("Some label, assignee or linked-PR lists are truncated.");
    $("warning").textContent = warnings.join(" ");
    $("warning").hidden = !warnings.length;
    $("loading").hidden = true;
    document.querySelector("main").setAttribute("aria-busy", String(refreshing));
}
async function load(refresh = false) {
    if (refreshing) return;
    setRefreshing(true);
    $("error").hidden = true;
    try {
        const response = await fetch(refresh ? "refresh" : "state", refresh ? {
            method: "POST",
            headers: { "X-Canvas-Request": "1" },
        } : {});
        const value = await response.json();
        if (!response.ok) throw new Error(value.error || `HTTP ${response.status}`);
        render(value);
    } catch (error) {
        $("error").textContent = `${error.message}${snapshot ? "\nShowing previously fetched data; it may be stale." : ""}`;
        $("error").hidden = false;
        $("loading").hidden = true;
        if (!snapshot) $("items").replaceChildren(refreshButton());
    } finally {
        setRefreshing(false);
    }
}
let fontSize = 13;
const decreaseFont = actionButton("Decrease font size", "M1 12 4.5 3 8 12M2.2 9h4.6M10 8h5", "font-size");
const increaseFont = actionButton("Increase font size", "M1 12 4.5 3 8 12M2.2 9h4.6M10 8h5M12.5 5.5v5", "font-size");
function changeFontSize(delta) {
    fontSize = Math.min(24, Math.max(10, fontSize + delta));
    document.documentElement.style.setProperty("--canvas-font-size", `${fontSize}px`);
    decreaseFont.disabled = fontSize === 10;
    increaseFont.disabled = fontSize === 24;
}
decreaseFont.addEventListener("click", () => changeFontSize(-1));
increaseFont.addEventListener("click", () => changeFontSize(1));
$("font-controls").append(decreaseFont, increaseFont);

const events = new EventSource("events");
events.onmessage = event => {
    $("error").hidden = true;
    render(JSON.parse(event.data));
};
events.onerror = () => {
    $("error").textContent = "Canvas connection interrupted. Updates may be stale; reconnecting...";
    $("error").hidden = false;
};
events.onopen = () => {
    if ($("error").textContent.startsWith("Canvas connection interrupted.")) $("error").hidden = true;
};
load();
