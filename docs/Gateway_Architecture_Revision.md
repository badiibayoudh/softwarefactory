# Gateway Architecture Revision — Unified Multi-Agent Infrastructure

This revision supersedes the Gateway transport and readiness sections of the original factory specification. GitHub, Dagu and Cline retain their existing responsibilities.

- The Gateway exposes a shared loopback API at `/v1` and independent session URLs from `POST /v1/sessions`. The default backend is the existing interactive browser extension. Clients share one ordered execution slot and can connect without a local Gateway key.
- The Gateway core owns the session lifecycle, queue, cancellation, timeouts, message sizing, tool-call correlation and monitoring. The browser, deterministic mock and optional OpenAI adapters implement the same execution contract. An independently authorized local inference adapter can implement the contract as well.
- Dagu and the Factory CLI discover readiness through the selected API base's `/capabilities` route. The CLI reports connectivity, client isolation, capabilities and observed availability. An unattended preflight requires a recently verified backend with unattended support. The explicit simulation flag is for tests.
- IDE clients can use `/v1` or select separate session URLs for independent tasks. Session URLs are visible to local processes. The browser adapter verifies the assigned conversation and uses the existing signed-in session under its applicable usage restrictions.
- Live task execution and provider tests require authorization for the chosen backend. GitHub issue and PR mutations remain subject to project authorization and human approval.

The Gateway repository contains the adapter contract, configuration and interactive session setup in `doc/Unified_Gateway_Architecture.md` and `README.md`. The factory verification entry points are `Test-Factory.ps1` and `Test-GatewayReadiness.ps1`.

## Interactive HTTP access

Browser transport advertises `programmatic: true` because an operator-started script can call the public HTTP API through the signed-in browser. `transport.requestReady` reports readiness for the selected API base. Use `factory gateway check --interactive` or `factory doctor --interactive` to check the browser connection. Default Factory and Dagu readiness checks require unattended support.
