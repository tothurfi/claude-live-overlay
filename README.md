# live-overlay

Mindig felül lévő Windows-ablak a Claude Code-munkamenetekhez: mutatja, min dolgozik a Claude, jelzi, ha rád vár, és üzenhetsz belőle.

*Always-on-top Windows overlay for Claude Code sessions. The UI is in Hungarian.*

## Követelmények

- Windows (a fejlesztés Windows 10-en történt)
- Claude Code (2.1.358-as verzión fut; régebbivel nincs kipróbálva)

## Telepítés / Install

```
claude plugin marketplace add tothurfi/claude-live-overlay
claude plugin install live-overlay@levi-mods
```

Utána indítsd újra a Claude Code-ot. Az ablak a session indulásakor magától megjelenik, a `/overlay` paranccsal is előhozható.

A plugin a gépeden futtat kódot: PowerShellt indít `-ExecutionPolicy Bypass` kapcsolóval, és lefordítja az `overlay` mappa C#-forrását.

A nézetek, a gyorsbillentyűk és az adatkezelés leírása: [live-overlay/README.md](live-overlay/README.md).

## Licenc

[MIT](LICENSE)
