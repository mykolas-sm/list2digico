# CLAUDE.md

## Ethical & Clean-Room Boundaries
* **Read to Understand, Never Copy:** Inspect host source code *only* to map hooks, APIs, events, and data structures. Never copy, paste, or port host logic/assets.
* **Original Implementation:** Write all workflow automation, UX shortcuts, and business logic from scratch.
* **Separation of Concerns:** Keep host integration/bridging logic strictly decoupled from your core business logic and UI.

## Token Efficiency Rules
* **Surgical Host Reads:** Use `grep`/`rg` on host source to find specific entry points, events, or types. Never dump entire host files into context.
* **Diffs Only:** Output minimal diffs or changed functions only. Never rewrite whole files unless creating them.
* **Zero Fluff:** No filler, recaps, or basic explanations. State non-obvious trade-offs in 1–2 bullets max.
* **Cache Discoveries:** Log verified host hooks, signatures, and schemas in a single reference markdown file so host code isn't re-read.
* **Reset Context:** Suggest `/compact` after mapping host interfaces before writing feature code.

## Code Quality Standards
* **Architecture:** Decide and scaffold the cleanest directory layout based on the host framework's conventions.
* **Defensive Bridging:** Type and runtime-validate all data crossing from the host app into your code. Fail gracefully if host internals shift.
* **Idempotent & Clean:** All hooks, listeners, and UI injections must be safe to re-run and expose a cleanup/teardown path.
* **Strict Namespacing:** Prefix all CSS classes, DOM IDs, and storage keys (`addon-*`). Never mutate host globals.