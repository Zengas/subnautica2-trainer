# Subnautica 2 trainer (Steam version)

A standalone single player trainer for Subnautica 2 on Steam, with 19 options.
Made for and tested on game version **0.2.0.2-142521**. The game shows its version in the bottom-left corner of the main menu.

![The trainer window](docs/window.png)

## Use

1. Download the zip from Releases and extract it.
2. Open `Subnautica 2 trainer (Steam version).exe` before or after starting the game. It connects by itself.
3. Load a save and switch options on in the window or with the hotkeys. Hotkeys only work while the game or the trainer is in front. A short beep tells you an option went on (high) or off (low).

| Hotkey | Option |
|---|---|
| Num 1 | Unlimited health |
| Num 2 | Unlimited food |
| Num 3 | Unlimited water |
| Num 4 | Unlimited oxygen |
| Num 5 | No radiation |
| Num 6 | Stable body temperature |
| Num 7 | Unlimited tool energy |
| Num 8 | Unlimited facility power |
| Num 9 | Instant crafting (fabricator) |
| Num 0 | Instant building (hand tool) |
| Num . | Easy crafting & building (no cost) |
| Ctrl+Num 1 | Instant scan |
| Ctrl+Num 2 | Unlimited inventory (100 slots) |
| Ctrl+Num 3 | Unlock all blueprints |
| Ctrl+Num 4 | Unlock all databank entries |
| Ctrl+Num 5 | Freeze daytime at hour |
| Ctrl+Num 6 | Clear water (no fog) |
| Ctrl+Num 7 | Set player speed (0.1x to 16x, walking and swimming) |
| Ctrl+Num 8 | Set move speed (tadpole) (0.1x to 16x, any chassis) |
| Ctrl+Shift+Home | Hotkeys on or off |

## Good to know

- Back up your saves first. They are in `%LOCALAPPDATA%\Subnautica2\Saved\SaveGames`.
- Switch off **Unlock all blueprints** and **Freeze daytime** before you save and quit. The game stores both in the save. If you forget, load the save with the trainer open and those options off, and it clears them.
- The 100 slots can only be switched off once you carry no more than your normal number of items.
- All options go off when the game closes.
- Antivirus programs may flag the trainer, because it changes another program's memory and is not signed.
- A game update can stop some or all options working.

## Build

Run `build.ps1` in PowerShell on 64-bit Windows. It uses the C# compiler included with the .NET Framework, so nothing needs installing.

## How it works

- `src/Memory.cs` opens the game, finds the engine's name and object tables by pattern, and looks up fields by name.
- `src/Link.cs` gives the engine object a private copy of its function table, so the trainer can call the game's own functions on its main thread. No game code or file is changed.
- `src/background.jpg` is cut from the official Subnautica 2 artwork on Steam. It belongs to Unknown Worlds Entertainment.
- `src/Engine.cs` holds the 19 options and puts the original values back when they are switched off.
- `src/Program.cs` and `src/Window.xaml` are the window and the hotkeys.

## After a game update

[docs/UPDATING.md](docs/UPDATING.md) explains step by step how to find out what an update broke, fix it, test it and release it.
[docs/GAME-NOTES.md](docs/GAME-NOTES.md) holds what was learned about the game. The scripts for it are in `tools`, with a record of the
version the trainer was last tested on in `tools/baseline`.

This is an unofficial fan project, not connected to the makers of Subnautica 2.
