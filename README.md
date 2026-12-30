# FlatOut 2 Controller

**Deutsch** · [English version](README.en.md)

<table>
  <tr>
    <td><img src="Screenshots/hell.png" alt="Einstellungen, hell"></td>
    <td><img src="Screenshots/dunkel.png" alt="Einstellungen, dunkel"></td>
  </tr>
  <tr>
    <td align="center">Hell</td>
    <td align="center">Dunkel</td>
  </tr>
</table>

Autor: Günther Schoder · [www.westmc002.de](https://www.westmc002.de)

FlatOut 2 lässt sich in den Menüs nicht mit dem Controller bedienen. Dieses Programm startet das Spiel, übersetzt die Knöpfe des Controllers in Tasten und beendet sich mit dem Spiel.

## Funktionen

- **Menüs mit dem Controller:** Bestätigen, Zurück, Löschen und Pause, dazu Steuerkreuz und auf Wunsch der linke Stick
- **Xbox- und andere Controller:** Xbox über XInput, alle anderen (z. B. PlayStation) über die Joystick-Schnittstelle von Windows
- **Knöpfe frei belegbar:** „Ändern“ anklicken und den Knopf drücken; die Einstellungen zeigen die Symbole des erkannten Controllers (Xbox, PlayStation, Nintendo, Logitech)
- **Beim Fahren nur Pause:** Sobald du Gas oder Bremse drückst, löst kein anderer Knopf mehr versehentlich Enter oder Esc aus; gefahren wird wie im Spiel eingestellt
- **Tasten nur ans Spiel:** gesendet wird nur, wenn FlatOut 2 im Vordergrund ist; die Spieldateien bleiben unverändert
- **Geänderte Spieldatei:** Hat sich die gewählte Datei geändert, fragt das Programm vor dem Start nach
- **Updates:** sieht nach dem Start auf GitHub nach einer neuen Version und aktualisiert sich nie während des Spiels, auf Klick oder auf Wunsch automatisch (nur mit gültiger Signatur)
- **Deutsch und Englisch**, Hell/Dunkel und Windows-Akzentfarbe
- **Ohne Installation:** entpacken und starten – die Einstellungen liegen in `%APPDATA%\FlatOut 2 Controller\Einstellungen.ini`

Die ausführliche Anleitung steht in [Anleitung.txt](Anleitung.txt) (englisch: [Manual.txt](Manual.txt)).

## Installation

1. Das ZIP `FlatOut-2-Controller-<Version>.zip` aus den [Releases](https://github.com/WestMc002/FlatOut-2-Controller/releases) herunterladen.
2. In einen eigenen Ordner mit Schreibrechten entpacken (z. B. `C:\Tools\FlatOut 2 Controller`) und `FlatOut 2 Controller.exe` starten.
3. `FlatOut2.exe` auswählen, Knöpfe prüfen und „Speichern und spielen“ anklicken. Ab dann startet das Programm direkt das Spiel.

Einstellungen wieder öffnen: beim Start Strg gedrückt halten oder bei laufendem Spiel auf das Symbol neben der Uhr klicken.

Voraussetzungen: Windows 10 oder 11 mit .NET Framework 4.x (in Windows enthalten) und das Spiel FlatOut 2.

## Bekannte Grenzen

- Bei Controllern ohne XInput müssen Gas und Bremse Knöpfe sein; Achsen und Sticks werden dafür nicht erkannt.
- Läuft FlatOut 2 als Administrator, nimmt Windows keine Tasten von diesem Programm an.

## Selbst kompilieren

`Erstellen.bat` im Projektordner starten. Sie

- kompiliert mit dem C#-Compiler des .NET Framework 4 (keine weitere Software nötig),
- vergibt die Versionsnummer automatisch (Haupt.Neben.Jahr.MonatTag),
- bewahrt die bisherige EXE auf und sichert das Projekt unter `Backup`.

## Screenshots

<table>
  <tr>
    <td><img src="Screenshots/menue-hell.png" alt="Tray-Menü, hell"></td>
    <td><img src="Screenshots/menue-dunkel.png" alt="Tray-Menü, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Tray-Menü</td></tr>
  <tr>
    <td><img src="Screenshots/info-hell.png" alt="Info-Fenster, hell"></td>
    <td><img src="Screenshots/info-dunkel.png" alt="Info-Fenster, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Info-Fenster</td></tr>
</table>

## Projektaufbau

| Ordner / Datei | Inhalt |
|---|---|
| `Quellcode` | C#-Quellcode und Manifest |
| `Resources` | eingebettete Ressourcen (Icon, Logo) |
| `Screenshots` | Bilder für diese Seite |
| `Release` | signiertes Release-Paket (ZIP und Manifest) |
| `Erstellen.bat` | Build-Skript |
| `Anleitung.txt` | Anleitung (Deutsch) |
| `Manual.txt` | Anleitung (Englisch) |

## Lizenz

GNU General Public License v3.0 oder später – [LICENSE](LICENSE).

© 2026 Günther Schoder

**Ausnahme:** Das GS-Logo (`Resources/GS-Logo.png`) ist von der GPL ausgenommen. Alle Rechte vorbehalten; es darf nur zusammen mit diesem Programm in unveränderter Form weitergegeben werden.

Dieses Projekt ist nicht mit den Herstellern von FlatOut 2, mit Microsoft, Sony, Nintendo oder Logitech verbunden und wird nicht von ihnen unterstützt. FlatOut, Windows, Xbox, PlayStation, Nintendo Switch und Logitech sind Marken ihrer Inhaber.