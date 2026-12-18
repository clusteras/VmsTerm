# VmsTerm

VmsTerm ist ein schlankes VT420-Terminal für OpenVMS unter Windows. Es verbindet sich per SSH oder Telnet, bringt die VMS-Tastaturbelegung mit und kommt mit einer einzigen Einstellungsdatei aus.

## Download und Start

Die fertige `VmsTerm.exe` liegt unter [Releases](https://github.com/clusteras/VmsTerm/releases), daneben ihre SHA-256-Prüfsumme. Das Programm braucht keine Installation, die .NET-Laufzeit ist eingebaut.

Beim Start erscheint der Verbindungsdialog. Für Verknüpfungen auf dem Desktop lässt sich die Verbindung auch direkt angeben:

```
VmsTerm.exe benutzer@vmshost
VmsTerm.exe vmshost -telnet
VmsTerm.exe vmshost -port 2222 -term vt400
```

## Verbindung

Das Passwort wird nie gespeichert. Bei der ersten SSH-Verbindung zu einem Host fragt VmsTerm, ob es dem Host-Schlüssel vertrauen soll. Ändert sich der Schlüssel später, kommt eine Warnung.

VmsTerm verbindet sich auch mit dem alten SSH-Server von OpenVMS V7.3-2. Dieser bietet nur noch ältere Verfahren an: Schlüsselaustausch `diffie-hellman-group1-sha1`, Host-Schlüssel `ssh-dss`, Verschlüsselung `aes128-cbc` und MAC `hmac-sha1`. Neuere Server handeln weiterhin moderne Verfahren aus. Findet VmsTerm mit einem Server gar kein gemeinsames Verfahren, nennt die Fehlermeldung die Listen beider Seiten, und Telnet bleibt als Ausweg.

Alle 30 Sekunden schickt VmsTerm ein Keepalive-Paket, damit Firewalls und VPN-Gateways eine ruhende Verbindung nicht trennen.

Anmeldungen mit zusätzlichen Abfragen, etwa „Passwort abgelaufen, neues Passwort“, werden über SSH nicht unterstützt. In dem Fall einmal per Telnet anmelden und das Passwort dort ändern.

## Tastatur

Standardbelegung der VMS-Tasten:

| VMS-Taste | PC-Taste |
|---|---|
| F6–F12 | F6–F12 |
| F13, F14 | Alt+F3, Alt+F4 |
| Help, Do | Alt+F5, Alt+F6 |
| F17–F20 | Alt+F7 bis Alt+F10 |
| Find, Insert Here, Remove | Pos1, Einfg, Entf |
| Select, Prev Screen, Next Screen | Ende, Bild↑, Bild↓ |
| PF1–PF4 | Num, Num /, Num *, Num - (alternativ F1–F4) |
| Keypad , und - | Num + bzw. Strg+Num + |
| Keypad 0–9, Punkt, Enter | Ziffernblock |

F13 bis F20, Help und Do liegen zusätzlich auf Umschalt+F3 bis Umschalt+F10. Die Rücktaste sendet DEL, wie VMS es erwartet. Alt+F4 schließt in VmsTerm nicht das Fenster, sondern sendet F14 an VMS.

Unter *Einstellungen → Tastenbelegung* lässt sich jede Taste umlegen, und eine VMS-Taste darf mehrere PC-Tasten haben. Doppelklick oder Einfg weist eine PC-Taste zu, Entf oder Rechtsklick entfernt eine Zuweisung. „Standard für diese Taste“ stellt die Grundbelegung einer einzelnen Taste wieder her. Die Änderungen gelten nach „Speichern“; wer den Dialog mit offenen Änderungen über das X schließt, wird gefragt.

## Markieren, Kopieren, Einfügen

Ziehen mit der linken Maustaste markiert Text, Alt+Ziehen ein Rechteck. Doppelklick markiert ein Wort, Dreifachklick die Zeile. Markierter Text liegt sofort in der Zwischenablage.

Eingefügt wird per Rechtsklick, mittlerer Maustaste, Strg+Umschalt+V oder Umschalt+Einfg. Das Kontextmenü öffnet Strg+Rechtsklick. Längerer Text geht in kleinen Blöcken hinaus, damit der Typeahead-Puffer von VMS nicht überläuft. Die Pause zwischen den Blöcken ist unter *Einstellungen → Darstellung* einstellbar. Esc, Strg+C oder Strg+Y brechen ein laufendes Einfügen ab. Esc geht dabei nicht an VMS.

## Zurückblättern und Zurücksetzen

Zurückgeblättert wird mit dem Mausrad, mit Umschalt+Bild↑/↓ oder mit Strg+Umschalt+↑/↓. Im Scrollback landen Zeilen, die oben aus dem Bild laufen, und Bildschirme, die gelöscht werden. VMS-Masken bauen sich meist per Löschen neu auf statt zu scrollen. So bleiben frühere Masken und der Inhalt vor einem Reset erreichbar. Wer das nicht möchte, schaltet „Gelöschte Bildschirme im Scrollback behalten“ unter *Darstellung* ab.

*Bearbeiten → Terminal zurücksetzen* setzt nur VmsTerm zurück. VMS merkt davon nichts und zeigt den Prompt erst nach der nächsten Eingabe, etwa Return. VmsTerm sendet dabei absichtlich nichts, weil Return in einer Maske eine Aktion auslösen kann.

## Darstellung

Unter *Einstellungen → Darstellung* stehen Schriftart, Zeilenzahl (Standard 24), Länge des Scrollbacks, Blinken des Cursors und das Verhalten der Maus zur Wahl. Die Schriftgröße passt sich der Fenstergröße an.

Es gibt 14 Farbschemata mit Vorschau: Weiß, Grün oder Bernstein auf Schwarz, Schwarz auf Weiß, Weiß auf Blau, Campbell (der Standard von Windows Terminal), Solarized Dunkel und Hell, Dracula, Nord, Gruvbox Dunkel, One Dark, Monokai und Tomorrow Night. Jedes Schema hat seine eigenen 16 ANSI-Farben.

Manche Anwendungen lassen beim Verlassen einer Maske die inverse Darstellung eingeschaltet. VmsTerm erkennt den folgenden Prompt und zeigt ihn normal an, sofern er ohne Leerzeichen auskommt und auf `>` oder `$` endet. Abschalten lässt sich das mit „Prompt nach Masken normal darstellen“.

### Hervorhebungen

Viele VMS-Anwendungen gestalten ihre Masken mit den VT-Attributen fett, unterstrichen, blinkend und invers. Im Bereich *Hervorhebungen* bekommt jedes Attribut auf Wunsch eine eigene Farbe: fett, unterstrichen und blinkend eine Schriftfarbe, invers sowie fett und invers eine Feldfarbe. Dazu kommt eine eigene Cursorfarbe.

Die Vorgabe „Gelb, Grün, helle Felder“ entspricht der verbreiteten Darstellung solcher Masken: fett gelb, unterstrichen grün, Eingabefelder hell, fett-inverse Felder gelb, Cursor blau. Hat ein Zeichen mehrere Attribute, gilt blinkend vor unterstrichen vor fett. Bekommt Blinken eine Farbe, blinkt der Text nicht mehr. Text, den der Host selbst einfärbt, bleibt unverändert.

## Was die Emulation kann

VT420 mit 80 und 132 Spalten (DECCOLM), Scrollbereiche, Origin-Modus, Einfüge-Modus, doppelt breite und hohe Zeilen, vom Host beschreibbare Statuszeile (DECSSDT, DECSASD), DEC-Liniengrafik, DEC Multinational (8 Bit) sowie 7- und 8-Bit-Steuerzeichen. Dazu kommen selektives Löschen (DECSCA) und die Antworten auf DA, DSR, DECRQM und DECRQSS, die `SET TERMINAL/INQUIRE` braucht.

Nicht enthalten sind der VT52-Modus, Sixel-Grafik, ladbare Zeichensätze (DECDLD), linke und rechte Ränder (DECSLRM) und mehrere Sitzungen in einem Fenster.

## Einstellungsdatei

Alle Einstellungen liegen in `%APPDATA%\VmsTerm\settings.json`: Tastenbelegung, letzte Verbindungen, bekannte Host-Schlüssel und Darstellung. Für einen anderen PC reicht es, diese Datei zu kopieren.

Mehrere VmsTerm-Fenster können die Datei gemeinsam nutzen: Jedes Fenster speichert nur, was dort geändert wurde. Ein bereits offenes Fenster übernimmt eine neue Tastenbelegung oder Darstellung aus einem anderen Fenster erst nach einem Neustart.

## Entwicklung

Aufbau des Quellcodes:

- `src/VmsTerm.Core`: VT420-Parser und Bildschirmpuffer, Tastaturcodes, Tastenbelegung, Hervorhebungen, Telnet, DSA-Signaturprüfung und Einstellungen. Ohne Abhängigkeit von Windows.
- `src/VmsTerm`: Windows-Oberfläche (WinForms) und SSH über die Bibliothek SSH.NET. SSH.NET kennt keine DSA-Host-Schlüssel mehr; `SshDss.cs` rüstet `ssh-dss` nach.
- `tests/VmsTerm.Tests`: Tests ohne externe Pakete.

Das Programmsymbol liegt in `src/VmsTerm/Resources/VmsTerm.ico` (16 bis 256 Pixel). Die Vorlagen sind `icon.svg` für 40 Pixel und mehr und `icon-small.svg` für 16 bis 32 Pixel, ohne Textzeilen und mit größerem Prompt.

### Bauen und testen

Voraussetzung ist das .NET 8 SDK.

```
dotnet publish src/VmsTerm -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

Die Tests laufen mit `dotnet run --project tests/VmsTerm.Tests`.

### Release erstellen

Releases baut GitHub Actions (`.github/workflows/release.yml`). Dazu die Versionsnummer in `src/VmsTerm/VmsTerm.csproj` anheben, committen und ein Tag mit derselben Nummer hochladen:

```
git tag -a v1.2.0 -m "VmsTerm 1.2.0"
git push --follow-tags
```

Der Workflow lässt die Tests laufen, baut `VmsTerm.exe` unter Windows mit der Versionsnummer aus dem Tag und legt das Release mit der Exe, ihrer SHA-256-Prüfsumme und einer Liste der Änderungen an.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
