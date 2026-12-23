# Interaction Platform engineering guide

Read docs/PROGRESS.md on resumption. Inspect git status and recent history before editing. Work on a dedicated branch and preserve unrelated changes. Record meaningful changes, tests actually run and outstanding risks in the progress log. Keep source, comments, commits and technical docs in English. Ship UI copy in English and Polish.

## Boundaries

* Treat server data, flows, guest input and desktop payloads as untrusted. Keep capabilities narrow and deny by default. Review docs/THREAT_MODEL.md before changing authentication or interaction delivery.
* Local pause, stop, dismissal and exit must work offline. No input capture outside our windows, arbitrary commands, external media, hidden execution, intrusive overlays or subscription gates on safety.
* Keep tokens, link fragments, passwords, PINs and interaction contents out of logs, fixtures and telemetry. Use synthetic data for tests. Keep local secrets outside Git.
* Preserve versioned wire contracts. Update the server, shared fixtures, clients, API and protocol docs and negative tests together. Keep platform-specific code isolated.
* Commit lockfiles, never build outputs. Do not select a final license, sign, publish, merge to main or deploy without the owner's authorization.

Use README.md for setup and docs/TESTING.md for repeatable checks. Report unavailable platforms explicitly.
