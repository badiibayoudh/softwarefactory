# Gateway Architecture Revision — Unified Multi-Agent Infrastructure

This revision supersedes the Gateway transport and readiness sections of the original factory specification. GitHub, Dagu and Cline retain their existing responsibilities.

- The Gateway exposes one loopback completion endpoint and one scoped session contract. The default backend is the existing interactive browser extension. Interactive clients can use separate local Gateway keys and share one ordered execution slot. They can run without an upstream API credential.
- The Gateway core owns authentication, session lifecycle, queue, cancellation, timeouts, message sizing, tool-call correlation, and monitoring. The browser, deterministic mock, and optional OpenAI adapters each implement the same execution contract. The OpenAI adapter is one possible authorized backend. An independently authorized local inference adapter can implement the contract as well.
- Dagu and the Factory CLI discover readiness through `GET /v1/capabilities`. The CLI reports connectivity, whether the provided key was recognized, client isolation, capabilities and observed availability. A live preflight requires a verified local credential and a recently verified backend with programmatic support. An interactive browser connection and a simulated backend are distinct states. The explicit simulation flag is for tests.
- Legacy IDE clients can continue using the browser with the prior shared identity. Use separate worker keys for independent tasks. The browser adapter verifies the assigned conversation and returns an error if it cannot establish ownership. It uses the existing signed-in session under its applicable usage restrictions.
- Live task execution and actual provider tests continue to require authorization for the chosen backend. GitHub issue and PR mutations remain subject to project authorization and human approval.

The Gateway repository contains the adapter contract, configuration and interactive session setup in `doc/Unified_Gateway_Architecture.md` and `README.md`. The factory verification entry points are `Test-Factory.ps1` and `Test-GatewayReadiness.ps1`.

## Interactive HTTP experiments

Browser transport advertises `programmatic: true` because an operator-started script can call the public HTTP API through the signed-in browser. `transport.requestReady` reflects the supplied credential and current connection. Use `factory gateway check --interactive` or `factory doctor --interactive` to check an authenticated scoped browser session explicitly. It reports HTTP readiness separately from unattended execution readiness. Default Factory and Dagu readiness checks keep the unattended gate.
