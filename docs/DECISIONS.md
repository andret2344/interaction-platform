# Decisions

* **One service domain and two process lifetimes.** Short HTTP requests and a persistent WebSocket/flow worker share PHP services. This avoids separate authorization implementations in a message broker. A single worker is the initial scaling target.
* **Revocable opaque sessions.** SQL-backed digest lookup permits immediate cancellation. Socket tickets are short-lived and consumable once. Links are secrets shown at creation. Use the URL fragment to keep tokens out of ordinary request logs.
* **Explicit local consent every time.** A grant permits requesting. The owner still accepts a request before its content can run. This adds a click and limits abuse.
* **Generations over retries.** Interruptions favor cancellation over trying to resume sensitive work. A lost interaction is preferable to a surprise on reconnect.
* **Portability.** Target Windows first. Use native Avalonia tray support and isolate OS features. Use .NET 10 LTS, PHP 8.4, Symfony 7.4 LTS, Vue 3, MySQL 8.4 LTS and Redis 7. Test on Debian and Windows where available.
* **No final license or billing.** Branding is provisional. No entitlements participate in consent, safety or account deletion.
