import { createServer } from "node:http";

const server = createServer((req, res) => {
  const key = req.headers.authorization?.slice("Bearer ".length);
  const interactive = key === "fixture-interactive";
  const state = interactive ? "connected" : key === "fixture-live" ? "verified" : "unverified";
  const credential = ["fixture-live", "fixture-unverified", "fixture-interactive"].includes(key) ? "worker" : "none";
  const manifest = { schemaVersion: 1, connectivity: "connected",
    authentication: { configured: true, credential, required: true, sessionRegistration: true },
    clients: { multiClient: true, maxSessions: 2, sessionIsolation: "scoped", scopedAvailable: true, legacyAvailable: false },
    transport: { id: interactive ? "interactive-fixture" : "future-local-fixture",
      capabilities: { programmatic: true, interactive, unattended: !interactive, simulated: false, streaming: true,
        toolCalls: true, cancellation: "drain", concurrency: 1, contextLimit: "provider" },
      availability: { state }, requestReady: credential === "worker" && (interactive || state === "verified"), unattendedReady: state === "verified" },
  };
  if (req.url !== "/v1/capabilities") { res.writeHead(404).end(); return; }
  res.writeHead(200, { "Content-Type": "application/json" }).end(JSON.stringify(manifest));
});
server.listen(0, "127.0.0.1", () => console.log(server.address().port));
