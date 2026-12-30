# FlatOut 2 Controller

[Deutsche Fassung](README.md) · **English**

<table>
  <tr>
    <td><img src="Screenshots/hell.png" alt="Settings, light"></td>
    <td><img src="Screenshots/dunkel.png" alt="Settings, dark"></td>
  </tr>
  <tr>
    <td align="center">Light</td>
    <td align="center">Dark</td>
  </tr>
</table>

Author: Günther Schoder · [www.westmc002.de](https://www.westmc002.de)

The menus of FlatOut 2 cannot be used with a controller. This program starts the game, translates controller buttons into key presses and exits together with the game.

## Features

- **Menus with the controller:** Confirm, Back, Delete and Pause, plus the D-pad and, if enabled, the left stick
- **Xbox and other controllers:** Xbox via XInput, all others (e.g. PlayStation) via the Windows joystick interface
- **Freely assignable buttons:** click “Change” and press the button; the settings show the symbols of the detected controller (Xbox, PlayStation, Nintendo, Logitech)
- **Only Pause while driving:** as soon as you press throttle or brake, no other button triggers Enter or Esc by accident; driving works as set up in the game
- **Keys only for the game:** they are sent only while FlatOut 2 is in the foreground; the game files stay unchanged
- **Changed game file:** if the selected file has changed, the program asks before starting it
- **Updates:** checks GitHub after the start and never updates during the game, with one click or automatically if you like (valid signature required)
- **German and English**, light/dark and the Windows accent color
- **No installation:** extract and start – the settings are stored in `%APPDATA%\FlatOut 2 Controller\Einstellungen.ini`

The full manual is in [Manual.txt](Manual.txt) (German: [Anleitung.txt](Anleitung.txt)).

## Installation

1. Download `FlatOut-2-Controller-<version>.zip` from the [releases](https://github.com/WestMc002/FlatOut-2-Controller/releases).
2. Extract it into a folder of its own with write access (e.g. `C:\Tools\FlatOut 2 Controller`) and start `FlatOut 2 Controller.exe`.
3. Choose `FlatOut2.exe`, check the buttons and click “Save and play”. From then on, the program starts the game directly.

To open the settings again, hold Ctrl while starting, or click the icon next to the clock while the game is running.

Requirements: Windows 10 or 11 with .NET Framework 4.x (included in Windows) and the game FlatOut 2.

## Known limits

- For controllers without XInput, throttle and brake must be buttons; axes and sticks are not detected for this.
- If FlatOut 2 runs as administrator, Windows does not accept keys from this program.

## Building it yourself

Start `Erstellen.bat` in the project folder. It

- compiles with the C# compiler of .NET Framework 4 (no other software needed),
- sets the version number automatically (major.minor.year.monthday),
- keeps the previous EXE and backs up the project to `Backup`.

## Screenshots

<table>
  <tr>
    <td><img src="Screenshots/menue-hell.png" alt="Tray menu, light"></td>
    <td><img src="Screenshots/menue-dunkel.png" alt="Tray menu, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Tray menu</td></tr>
  <tr>
    <td><img src="Screenshots/info-hell.png" alt="About window, light"></td>
    <td><img src="Screenshots/info-dunkel.png" alt="About window, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">About window</td></tr>
</table>

## Project structure

| Folder / file | Content |
|---|---|
| `Quellcode` | C# source code and manifest |
| `Resources` | embedded resources (icon, logo) |
| `Screenshots` | images for this page |
| `Release` | signed release package (ZIP and manifest) |
| `Erstellen.bat` | build script |
| `Anleitung.txt` | manual (German) |
| `Manual.txt` | manual (English) |

## License

GNU General Public License v3.0 or later – [LICENSE](LICENSE).

© 2026 Günther Schoder

**Exception:** The GS logo (`Resources/GS-Logo.png`) is excluded from the GPL. All rights reserved; it may only be redistributed unchanged together with this program.

This project is not affiliated with or endorsed by the makers of FlatOut 2, Microsoft, Sony, Nintendo or Logitech. FlatOut, Windows, Xbox, PlayStation, Nintendo Switch and Logitech are trademarks of their owners.