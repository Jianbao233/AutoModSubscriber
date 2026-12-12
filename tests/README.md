# Offline regression tests

Run from the repository root:

```powershell
dotnet run --project tests/AutoModSubscriber.OfflineTests.csproj -c Release
```

The executable links the production mismatch classifier, subscription state machine,
localization catalog and dialog strings.
Small Godot/Steam substitutes provide deterministic callbacks, item states and progress;
no game process, Steam connection, subscription, deployment or save data is accessed.
No test packages or game SDK are required beyond .NET 9.

Coverage includes conservative identity parsing, version conflicts, active request
deduplication, terminal retries, subscription failures, verified item installation,
timeout cleanup and callbacks queued before a retry. Localization coverage checks all
17 embedded catalogs and 29 keys per language, format placeholders, language/culture
normalization, Chinese scripts and Spanish regions, game-language precedence, English
fallback, live string getters, subscription states and Arabic parameter isolation.
The suite currently contains 154 cases (25 behavior and 129 localization).
Tests report every failure and
exit nonzero if any assertion fails. UI layout/lifecycle and settings persistence
require separate tests against their respective production dependencies. Glyph coverage,
Arabic shaping/paragraph direction and translated control geometry require real Godot
rendering; the offline suite does not establish visual correctness or Steam downloads.
