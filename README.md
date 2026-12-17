# VmsTerm

Ein schlankes VT420-Terminal für OpenVMS unter Windows. Es verbindet sich per SSH oder Telnet und bringt die VMS-Tastaturbelegung mit. Es gibt nur eine Einstellungsdatei und wenige Optionen.

## Start

`VmsTerm.exe` ist ein einzelnes Programm ohne Installation. Die .NET-Laufzeit steckt darin. Beim Start erscheint der Verbindungsdialog. Für Verknüpfungen auf dem Desktop kann man die Verbindung auch direkt angeben:

```
VmsTerm.exe benutzer@vmshost
VmsTerm.exe vmshost -telnet
VmsTerm.exe vmshost -port 2222 -term vt400
```

Das Passwort wird nie gespeichert. Bei der ersten SSH-Verbindung zu einem Host fragt VmsTerm, ob es dem Host-Schlüssel vertrauen soll. Ändert sich der Schlüssel später, kommt eine Warnung.

## VMS-Tasten (Standardbelegung)

| VMS-Taste | PC-Taste |
|---|---|
| F6–F12 | F6–F12 |
| F13, F14 | Alt+F3, Alt+F4 |
| Help, Do | Alt+F5, Alt+F6 |
| F17–F20 | Alt+F7 … Alt+F10 |
| Find, Insert Here, Remove | Pos1, Einfg, Entf |
| Select, Prev Screen, Next Screen | Ende, Bild↑, Bild↓ |
| PF1–PF4 | Num, Num /, Num *, Num - (alternativ F1–F4) |
| Keypad , und - | Num + bzw. Strg+Num + |
| Keypad 0–9, Punkt, Enter | Ziffernblock |

Die Shift-Varianten (Umschalt+F3 … F10) aus Tera Term funktionieren zusätzlich. Unter *Einstellungen → Tastenbelegung* lässt sich jede Taste umlegen. Eine VMS-Taste darf mehrere PC-Tasten haben. Doppelklick oder Einfg weist eine PC-Taste zu, Entf oder Rechtsklick entfernt eine Zuweisung, und „Standard für diese Taste“ stellt die Grundbelegung einer einzelnen Taste wieder her. Die Änderungen gelten nach „Speichern“. Wer den Dialog mit Änderungen über das X schließt, wird gefragt. Die Rücktaste sendet DEL, so wie es VMS erwartet.

Alt+F4 schließt in VmsTerm nicht das Fenster, sondern sendet F14 an VMS.

## Markieren, Kopieren, Einfügen

Mit der linken Maustaste ziehen markiert Text, Alt+Ziehen markiert ein Rechteck. Doppelklick markiert ein Wort, Dreifachklick die Zeile. Markierter Text liegt sofort in der Zwischenablage.

Einfügen geht per Rechtsklick, mittlerer Maustaste, Strg+Umschalt+V oder Umschalt+Einfg. Längerer Text wird in kleinen Blöcken gesendet, damit der Typeahead-Puffer von VMS nicht überläuft. Die Pause dazwischen lässt sich unter *Darstellung* einstellen.

Zurückblättern geht mit dem Mausrad, mit Umschalt+Bild↑/↓ oder mit Strg+Umschalt+↑/↓.

## Was die Emulation kann

VT420 mit 80 und 132 Spalten (DECCOLM), Scrollbereiche, Origin-Modus, Einfüge-Modus, doppelt breite und hohe Zeilen, DEC-Liniengrafik, DEC Multinational (8 Bit) und 7- und 8-Bit-Steuerzeichen. Dazu kommen selektives Löschen (DECSCA) sowie die Antworten auf DA, DSR, DECRQM und DECRQSS, die `SET TERMINAL/INQUIRE` braucht. Die Zeilenzahl ist einstellbar (Standard 24). Die Schrift passt sich der Fenstergröße an.

Nicht enthalten sind der VT52-Modus, Sixel-Grafik, ladbare Zeichensätze (DECDLD), linke und rechte Ränder (DECSLRM) sowie mehrere Sitzungen in einem Fenster.

## Farben

Unter *Einstellungen → Darstellung* stehen 14 Farbschemata zur Auswahl, mit Vorschau: Weiß, Grün oder Bernstein auf Schwarz, Schwarz auf Weiß, Weiß auf Blau sowie Campbell (Standard von Windows Terminal), Solarized Dunkel und Hell, Dracula, Nord, Gruvbox Dunkel, One Dark, Monokai und Tomorrow Night. Jedes Schema bringt seine eigenen 16 ANSI-Farben mit.

### Hervorhebungen

Viele VMS-Anwendungen gestalten ihre Masken mit den VT-Attributen fett, unterstrichen, blinkend und invers. Unter *Darstellung → Hervorhebungen* bekommt jedes Attribut auf Wunsch eine eigene Farbe: fett und unterstrichen eine Schriftfarbe, invers und „fett und invers“ eine Feldfarbe. Dazu kommt eine eigene Cursorfarbe. Die Vorgabe „Gelb, Grün, helle Felder“ entspricht der üblichen Darstellung solcher Masken: fett gelb, unterstrichen grün, Eingabefelder hell, fett-inverse Felder gelb, Cursor blau. Bekommt Blinken eine Farbe, blinkt der Text nicht mehr. Text, den der Host ausdrücklich färbt, bleibt unverändert.

## Einstellungen

Alle Einstellungen liegen in `%APPDATA%\VmsTerm\settings.json`: Tastenbelegung, letzte Verbindungen, bekannte Host-Schlüssel und Darstellung. Zum Übertragen auf einen anderen PC reicht es, die Datei zu kopieren.

## Selbst bauen

Voraussetzung ist das .NET 8 SDK.

```
dotnet publish src/VmsTerm -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

Die Tests für den Terminal-Kern laufen mit `dotnet run --project tests/VmsTerm.Tests`.

### Release erstellen

Ein Release baut GitHub selbst (`.github/workflows/release.yml`). Dazu die Versionsnummer in `src/VmsTerm/VmsTerm.csproj` anheben, committen und ein Tag mit derselben Nummer hochladen:

```
git tag -a v1.2.0 -m "VmsTerm 1.2.0"
git push --follow-tags
```

Der Workflow lässt die Tests laufen, baut `VmsTerm.exe` auf Windows mit der Versionsnummer aus dem Tag und legt das Release mit der Exe, ihrer SHA-256-Prüfsumme und einer Liste der Änderungen an.

Aufbau:

- `src/VmsTerm.Core`: VT420-Parser und Bildschirmpuffer, Tastaturcodes, Tastenbelegung, Telnet, Einstellungen. Keine Abhängigkeit von Windows.
- `src/VmsTerm`: Windows-Oberfläche (WinForms) und SSH über die Bibliothek SSH.NET.
- `tests/VmsTerm.Tests`: Tests ohne externe Pakete.

Das Programmsymbol liegt in `src/VmsTerm/Resources/VmsTerm.ico` (16 bis 256 Pixel). Die Vorlagen dazu sind `icon.svg` (ab 40 Pixel) und `icon-small.svg` (16 bis 32 Pixel, ohne Textzeilen und mit größerem Prompt).

## Hinweise zu SSH

VmsTerm verbindet sich auch mit dem alten SSH-Server von OpenVMS V7.3-2. Der bietet nur noch alte Verfahren an: Schlüsselaustausch `diffie-hellman-group1-sha1`, Host-Schlüssel `ssh-dss`, Verschlüsselung `aes128-cbc` und MAC `hmac-sha1`. Die ersten drei bringt SSH.NET selbst mit. DSA-Host-Schlüssel (`ssh-dss`) hat die Bibliothek entfernt, VmsTerm rüstet sie nach (`SshDss.cs`, Prüfung in `VmsTerm.Core/Net/DssSignature.cs`). Neuere Server handeln weiterhin moderne Verfahren aus, `ssh-dss` steht in der Liste ganz hinten.

Alle 30 Sekunden schickt VmsTerm ein Keepalive-Paket, damit Firewalls die ruhende Verbindung nicht kappen.

Findet VmsTerm mit einem Server gar kein gemeinsames Verfahren, nennt die Fehlermeldung die Listen beider Seiten. Dann bleibt Telnet als Ausweg.

Anmeldungen mit zusätzlichen Abfragen, etwa „Passwort abgelaufen, neues Passwort", werden nicht unterstützt. In dem Fall einmal per Telnet anmelden und das Passwort dort ändern.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
