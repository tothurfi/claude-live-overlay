# live-overlay

Mindig felül lévő Windows-ablak a Claude Code-munkamenetekhez: mutatja, min dolgozik a Claude, jelzi, ha rád vár, és üzenhetsz belőle.

## Nézetek

| Nézet | Mire jó |
|---|---|
| Mini | név és állapot; kattintásra kinyílik |
| Kompakt | aktuális művelet, idő, becsült költség |
| Részletes | idővonal, feladatok, üzenetírás |
| Vezérlőközpont | több munkamenet egyszerre, nyitott üzenetíróval |

A fejléc ikonjaival válthatsz. Mindegyik nézet a saját méretét jegyzi meg. Az ablak bármelyik szélénél és sarkánál méretezhető, a fejlécénél húzható. Dupla kattintás a fejlécre: alapméret. Ctrl+görgő: betűméret.

## Használat

- Session indulásakor magától megjelenik. A bezárása nem állítja le a munkamenetet, a `/overlay` visszahozza, akkor is, ha elrejtetted vagy átkattinthatóra állítottad.
- Ha egy másik munkamenet engedélyre vagy válaszra vár, sárga sáv jelzi minden nézetben. A döntést az eredeti Claude-ablakban adod meg, az overlay soha nem hagy jóvá semmit.
- Az üzenet a kiírt címzetthez megy. Az overlay jelzi, ha a Claude átvette, és hiba esetén visszateszi a szöveget a szerkesztőbe. A piszkozat munkamenetenként megmarad, de az ablak bezárásakor elvész.
- A `⋯` menüben: válasz másolása, átnevezés, idővonal ürítése, a kör megszakítása.
- Ha nincs piszkozat és élő munkamenet, fél perc múlva bezáródik.

Gyorsbillentyűk: Ctrl+Alt+Shift és `O` (mutatás/elrejtés), `E` (kibontás), `M` (üzenet), `→`/`←` (következő/előző munkamenet), `P` (rögzítés), `T` (átkattintás). A beállításokban átírhatók. A Shift azért kell, mert magyar kiosztáson a Ctrl+Alt az AltGr.

## Adatok

Minden a `%LOCALAPPDATA%\live-overlay` mappában marad, a gépedről semmi nem megy ki. Ami oda `msg-…txt` vagy `stop-…txt` fájlt tud írni, az a nevedben tud üzenni a sessionnek, illetve le tudja állítani a kört. Az állapotfájlokban a beszélgetés utolsó eseményei is benne vannak. Az ablakot a mod PowerShellben indítja, `-ExecutionPolicy Bypass` kapcsolóval.

Az ablak alján az idő, a tokenek, a költség, az 5 órás és a heti keret, valamint a kontextus látszhat; a Beállítások › Alsó sor alatt egyenként kapcsolhatók.

A költség becsült API-érték, nem számla.

## Fejlesztés

`hooks/register.ts` írja az állapotfájlokat, az `overlay/*.cs` (WPF) olvassa őket, az `overlay.ps1` fordítja és indítja.

```
claude plugin test ./live-overlay
powershell -STA -ExecutionPolicy Bypass -File live-overlay\tests\window.test.ps1
```

## Telepítés

```
claude plugin marketplace add <ennek a mappának a szülőmappája>
claude plugin install live-overlay@levi-mods
```
