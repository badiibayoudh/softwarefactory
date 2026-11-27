import { createServer } from "node:http";

const server = createServer((req, res) => {
  const scenario = /^\/sessions\/00000000-0000-0000-0000-00000000000([1234])\/v1\/capabilities$/.exec(req.url)?.[1];
  if (!scenario) { res.writeHead(404).end(); return; }
  const interactive = scenario === "1" || scenario === "4";
  const state = scenario === "1" ? "connected" : scenario === "2" ? "verified" : scenario === "4" ? "disconnected" : "unverified";
  const manifest = { schemaVersion: 1, connectivity: "connected",
    clients: { multiClient: true, maxSessions: 2, sessionIsolation: "scoped", scopedAvailable: true, legacyAvailable: true },
    transport: { id: interactive ? "interactive-fixture" : "future-local-fixture",
      capabilities: { programmatic: true, interactive, unattended: !interactive, simulated: false, streaming: true,
        toolCalls: true, cancellation: "drain", concurrency: 1, contextLimit: "provider" },
      availability: { state }, requestReady: ["connected", "verified"].includes(state), unattendedReady: state === "verified" },
  };
  res.writeHead(200, { "Content-Type": "application/json" }).end(JSON.stringify(manifest));
});
server.listen(0, "127.0.0.1", () => console.log(server.address().port));
