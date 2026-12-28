# Updating the trainer after a game update

Everything needed is in this repository. On any 64-bit Windows PC you need the game from Steam, Git, and Python 3 for the tools
(no packages, except `pip install capstone` for `disasm.py`). The trainer itself builds with `build.ps1` and nothing else.

Read [GAME-NOTES.md](GAME-NOTES.md) too. It records what was learned about the game, including methods that looked right and damage saves.

## Before you start

- Copy `%LOCALAPPDATA%\Subnautica2\Saved\SaveGames` somewhere safe.
- Test on a copy of a save, never on the one you play. The game saves by itself every 10 minutes. A copied `savegame_N.sav` also holds
  its own slot name once, near the start: change it to the new number (same length) or the game mixes the two up.

## 1. See what broke

Most updates only move things around, and the trainer finds almost everything by name, so try it first. Then load the test save,
close the trainer and run:

    python tools\check.py

It compares the game with the newest file in `tools/baseline` and prints:

- `MISSING`: the trainer cannot find something. The line says which options need it.
- `changed`: it moved or its code differs. Fields that moved are fine, because the trainer looks them up. Functions whose parameters
  changed need a matching change in `src/Engine.cs`.

## 2. The trainer says the version is not supported, or the tools say the tables were not found

The two patterns in `FindTables` in `src/Memory.cs` (and at the top of `tools/sn2.py`) no longer match.

- Name table: code that loads the table's address (`lea rcx, [table]`), calls its constructor, and then sets a "ready" byte to 1.
  Entry 0 must read `None` and entry 3 `ByteProperty`.
- Object table: code that loads the chunk list (`mov rax, [table]`), picks a chunk (`mov rcx, [rax+rcx*8]`) and then an item of
  24 bytes (`lea rax, [rcx+rdx*8]` after multiplying by 3).

If both match but names are nonsense, the engine version changed and so did the object layout. See the layout table in GAME-NOTES.md.

## 3. `code ProcessEvent` or `code Tick` changed

Different code in the same place is normal after an engine change. What matters is whether the slot numbers `EventSlot` and `TickSlot`
in `src/Link.cs` are still right. If `check.py` prints "the old code is now at slot", use that number in `src/Link.cs`,
`tools/check.py` and `tools/call.py`. Otherwise find it by hand with `tools/disasm.py`:

- `ProcessEvent` is the same function for nearly every object (a class, a component, a function object), but actors such as the player
  have their own version, which calls the common one.
- `Tick` belongs to the engine object and runs once per frame on the thread that owns the game window. `Link.Beats` checks exactly
  that, so with a wrong slot the trainer normally refuses to connect and restores the original table.

The small piece of machine code in `src/Link.cs` is listed with explanations in [link-code.asm](link-code.asm).

## 4. A field, function or tag is missing

It was probably renamed. Search for it with `python -i tools\sn2.py`:

    >>> find('ScanSpeed')
    >>> show('UWEMechanicalAttributeSet')
    >>> [n for n in all_names() if n.startswith('Cheat.')]

Change the name in `src/Engine.cs` and in the lists at the top of `tools/check.py`. Try a function by itself with `tools/call.py`
before putting it in the trainer.

## 5. Test every option

`tools/state.py` prints what the options change. Run it before, with everything on, and with everything off again: only oxygen, food,
water and health may differ at the end. `tools/window.ps1` works the trainer from a script (`-start`, `-flip all`, `-shot`, `-close`).

- [ ] All 19 switch on, and off again.
- [ ] Each beeps once when switched on (high) and once when switched off (low), by hotkey and by click. No beeps when the game closes.
- [ ] Hotkeys run in order from the top of the window to the bottom, whatever the group. A new option in the middle moves the later ones up by one (`Program.cs` and the README table).
- [ ] Each does its job in play: take damage, wait for hunger, use a tool, craft, build, scan, open the inventory and the databank.
- [ ] Reload a save made with everything on. Nothing may stay on, except blueprints and frozen time, which clear when the trainer is open.
- [ ] After that, `PERMANENT recipe unlock` in `state.py` is still 0 and the locked blueprints are locked again.
- [ ] Close the trainer with everything on. Everything is restored.
- [ ] End the trainer with Task Manager with everything on, and open it again. Everything is restored.
- [ ] Close the game with options on. All switches go off.

## 6. Release

1. Set `GameVersion` in `src/Program.cs` and the version in `README.md`. The game shows it in the bottom-left corner of the main menu.
2. Raise `Version` in `src/Program.cs`.
3. With a save loaded and the trainer closed: `python tools\check.py --save <game version>`.
4. Run `build.ps1`, commit, push, and publish the exe in a zip as a new GitHub release.
