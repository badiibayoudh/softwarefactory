# Phase 0 — Gateway and host baseline

## Checkouts

- Gateway source was clean on `codex/gateway-monitor` at `4d6cda4d576075ac5637b04da597316a3e3b0987`. It includes the monitor and is descended from `fix/chatgpt-dom-compatibility` at `d946d93`. Work starts on `codex/factory-gateway-foundation` from the monitor commit.
- Factory is on `main` at `6c276e5e38f1f434bf9710883966c98bb4e2f36c`, with the supplied specification in the untracked `docs/` directory. Preserve that file.

## Gateway audit

| Area | Established behavior |
|---|---|
| HTTP | Loopback IPv4 and IPv6, default port 18790, Host and Origin checks, optional shared bearer key. `/health`, protected `/metrics`, `POST /v1/chat/completions`, and `DELETE /v1/requests/:id`. Local read-only dashboard and monitoring APIs use the existing request tracker. |
| Multiplexing | The HTTP server accepts overlapping calls. A process-wide FIFO Map holds HTTP waiters. A single active browser request is keyed to the extension socket and generated request ID. Client cancellation removes its HTTP waiter while the active browser slot remains occupied until reply or socket termination. |
| Identity | The legacy shared key is not a per-client principal. The server searches a global history of up to 100 browser chats by transcript, model and verified tool anchor. There is no client/session owner check on history or cancellation. It cannot guarantee isolation for independent clients with identical transcripts. |
| Backpressure | Body ceiling is 32 MiB. The browser path has a request deadline and stalled browser watchdog, but no count or byte limit on pending completions and no client queue limit. |
| Tools and context | `chat-tools.mjs` validates browser tool envelopes with Ajv and emits OpenAI-shaped results. `chat-history.mjs` hashes history and tool signatures. `chat-input.mjs` normalizes image inputs for the consumer composer. `context.mjs` calculates separate logical metrics. |
| Browser transport | `background.js` selects/reopens the tracked chat and relays observations. `content.js` drives the composer and observes generation. Chrome MV3 and Firefox manifests load the existing scripts. This path stays interactive-only. |
| Reusable pieces | HTTP guardrails and completion contract, logical context estimator, tool schema validators, monitor facade/events/routes/dashboard, test fixtures, and separation of HTTP waiter from occupied execution slot. Avoid browser-specific prompt rendering for native API tools. |

Dependencies: Ajv, gpt-tokenizer, ws. `node --test --test-reporter=spec` passed **55/55** with loopback socket permission in about 9.3 seconds. Existing tests verify overlapping requests on one browser socket, no wrong-request routing, cancellation while a slot is active, transcript continuation, ambiguous matches, restart, SSE, image/tool round trips, auth, and monitor retention. They do not establish principal-scoped isolation.

## Tools and live eligibility

| Tool | Local observation |
|---|---|
| Node.js | 24.22.3 |
| npm | 11.19.1 |
| .NET SDK | 10.0.404 and 11.0.100 |
| Git | 2.56.1.windows.1 |
| GitHub CLI, Dagu, Cline CLI | Not resolved on PATH. Installed version, headless behavior, controlled cancellation and profile isolation remain unverified. |

Official [Cline CLI documentation](https://github.com/cline/cline/blob/main/apps/cli/README.md) shows NDJSON, piped input and `--data-dir` on its main branch. The factory must verify these features against a pinned local release and may bind one local bearer credential to one worker session without needing custom headers. CLI behavior on this PC is still to be tested. [Dagu Windows installation](https://docs.dagu.sh/getting-started/installation/windows) and [CLI reference](https://docs.dagu.sh/getting-started/cli) document a standalone binary and workflow validation. Prefer on-demand operation for the pilot.

No authorized upstream credential/configuration was discovered in the process environment. The OpenAI Chat Completions API is a candidate backend subject to owner approval, project credentials and verification of model tool support and account limits. A consumer login is insufficient. Local acceptance uses a deterministic mock and does not contact the consumer UI or make paid API requests. [OpenAI Chat Completions API](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create)

