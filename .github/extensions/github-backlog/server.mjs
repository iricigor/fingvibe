import { createServer } from "node:http";
import { randomBytes } from "node:crypto";
import { readFile } from "node:fs/promises";

const assets = new Map([
    ["", ["page.html", "text/html; charset=utf-8"]],
    ["page.js", ["page.js", "text/javascript; charset=utf-8"]],
    ["page.css", ["page.css", "text/css; charset=utf-8"]],
]);

export async function startServer(loadProject) {
    const base = `/${randomBytes(24).toString("hex")}/`;
    let snapshot;
    let pending;
    let origin;
    const listeners = new Set();
    const refresh = () => {
        pending ??= loadProject().then(value => {
            snapshot = value;
            for (const listener of listeners) listener.write(`data: ${JSON.stringify(value)}\n\n`);
            return value;
        }).finally(() => { pending = undefined; });
        return pending;
    };
    const server = createServer(async (req, res) => {
        res.setHeader("Cache-Control", "no-store");
        res.setHeader("X-Content-Type-Options", "nosniff");
        res.setHeader("Referrer-Policy", "no-referrer");
        res.setHeader("Content-Security-Policy", "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; base-uri 'none'; form-action 'none'");
        const json = (status, data) => {
            res.writeHead(status, { "Content-Type": "application/json; charset=utf-8" });
            res.end(JSON.stringify(data));
        };
        if (req.headers.host !== new URL(origin).host || !req.url?.startsWith(base)) {
            json(404, { error: "Not found" });
            return;
        }
        const path = req.url.slice(base.length);
        try {
            if (path === "events" && req.method === "GET") {
                res.writeHead(200, { "Content-Type": "text/event-stream", "Connection": "keep-alive" });
                res.write(": connected\n\n");
                listeners.add(res);
                res.on("close", () => listeners.delete(res));
            } else if (path === "state" && req.method === "GET") {
                json(200, snapshot ?? await refresh());
            } else if (path === "refresh" && req.method === "POST") {
                if (req.headers.origin !== origin || req.headers["x-canvas-request"] !== "1") {
                    json(403, { error: "Only this canvas may request a refresh." });
                    return;
                }
                json(200, await refresh());
            } else if (assets.has(path) && req.method === "GET") {
                const [file, type] = assets.get(path);
                const content = await readFile(new URL(file, import.meta.url));
                res.writeHead(200, { "Content-Type": type });
                res.end(content);
            } else {
                json(404, { error: "Not found" });
            }
        } catch (error) {
            json(502, { error: error.message });
        }
    });
    await new Promise((resolve, reject) => {
        server.once("error", reject);
        server.listen(0, "127.0.0.1", resolve);
    });
    origin = `http://127.0.0.1:${server.address().port}`;
    return {
        url: origin + base,
        refresh,
        close: () => new Promise((resolve, reject) => {
            for (const listener of listeners) listener.end();
            server.close(error => error ? reject(error) : resolve());
            server.closeIdleConnections();
        }),
    };
}
