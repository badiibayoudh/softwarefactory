
import { readFile } from "node:fs/promises";
import { createServer } from "node:http";

const planText = await readFile(process.argv[2], "utf8");
const manifest = {
  schemaVersion: 1, connectivity: "connected",
  clients: { multiClient: true, maxSessions: 2, sessionIsolation: "scoped", scopedAvailable: true, legacyAvailable: true },
  transport: {
    id: "planning-fixture",
    capabilities: { programmatic: true, interactive: false, unattended: false, simulated: true, streaming: true,
      toolCalls: true, cancellation: "drain", concurrency: 1, contextLimit: "gateway" },
    availability: { state: "simulated" }, requestReady: true, unattendedReady: false,
  },
};

function send(res, status, payload) {
  res.writeHead(status, { "Content-Type": "application/json" }).end(JSON.stringify(payload));
}

const server = createServer(async (req, res) => {
  if (req.url === "/v1/capabilities" && req.method === "GET") return send(res, 200, manifest);
  if (req.url !== "/v1/chat/completions" || req.method !== "POST") return send(res, 404, {});
  const buffers = [];
  let size = 0;
  for await (const chunk of req) {
    size += chunk.length;
    if (size > 32768) return send(res, 413, {});
    buffers.push(chunk);
  }
  try {
    const payload = JSON.parse(Buffer.concat(buffers));
    const input = JSON.parse(payload.messages[1].content);
    const plan = JSON.parse(planText.replace(/^\uFEFF/, ""));
    if (req.headers.authorization || payload.tools || payload.stream !== false || payload.model !== "auto" ||
      input.issue.number !== 7 || input.baseCommit !== plan.baseCommit) return send(res, 400, {});
    send(res, 200, { choices: [{ message: { content: JSON.stringify(plan) } }] });
  } catch {
    send(res, 400, {});
  }
});

server.listen(0, "127.0.0.1", () => console.log(server.address().port));
