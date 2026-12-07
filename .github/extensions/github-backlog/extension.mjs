import { joinSession, createCanvas, CanvasError } from "@microsoft/copilot-sdk/extension";
import manifest from "./extension.json" with { type: "json" };
import { loadProject } from "./github.mjs";
import { startServer } from "./server.mjs";

const servers = new Map();
const [declaration] = manifest.canvases;

const session = await joinSession({
    interaction: { commands: manifest.commands.map(command => ({
        ...command,
        handler: async ({ args }) => {
            if (args.trim()) throw new Error("Usage: /backlog");
            await session.rpc.canvas.open({
                canvasId: declaration.id,
                instanceId: "fingvibe-open-backlog",
                input: {},
            });
        },
    })) },
    canvases: { definitions: [createCanvas({
        ...declaration,
        actions: declaration.actions.map(action => ({
            ...action,
            handler: async ({ instanceId }) => {
                const entry = servers.get(instanceId);
                if (!entry) throw new CanvasError("not_open", "Open the backlog canvas first.");
                return entry.refresh();
            },
        })),
        open: async ({ instanceId }) => {
            let entry = servers.get(instanceId);
            if (!entry) {
                entry = await startServer(loadProject);
                servers.set(instanceId, entry);
            }
            return { title: "FingVibe backlog - Open", url: entry.url };
        },
        onClose: async ({ instanceId }) => {
            const entry = servers.get(instanceId);
            if (entry) {
                servers.delete(instanceId);
                await entry.close();
            }
        },
    })] },
});
