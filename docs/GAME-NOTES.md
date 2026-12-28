# What was learned about the game

Measured on version 0.2.0.2-142521 (Unreal Engine 5, no anti-cheat found). Offsets are here to help recognise things after an update.
The trainer looks fields up by name and does not use them, except for the layouts in the next section.

## Engine layouts the trainer relies on

| Thing | Layout |
|---|---|
| Object | function table 0x0, index 0xC, class 0x10, name 0x18, owner 0x20 |
| Class, struct, function | parent 0x40, first field 0x50 |
| Field | next 0x18, name 0x20, offset 0x44 |
| Object table | chunk list 0x0, count 0x14; 65536 objects per chunk, 24 bytes each, object pointer at +8 |
| Name table | last block 0x8, position in it 0xC, blocks from 0x10; id = block << 16 or offset / 2; entry header: length << 6, bit 0 = wide text |
| Attribute | base value +8, current value +0xC |
| Function table | ProcessEvent 0x260, engine Tick 0x2F0 |

These places in the code: `src/Memory.cs`, `src/Link.cs`, `Val` and `Hold` in `src/Engine.cs`.

## From the engine to the player

    GameEngine.GameViewport > World > GameState                      GameConfigComponent, TimeOfDayComponent, GlobalGameplayTags
                                    > OwningGameInstance > LocalPlayers[0] > PlayerController > AcknowledgedPawn
    player (BP_Character_01_C)      UWEAbilitySystemComponent.SpawnedAttributes = the attribute sets
                                    InventoryComponent, MechanicalSetComponent, MovementSetComponent, SurvivalSetComponent

In a vehicle the controlled object is the vehicle, and its `Pilot` is the character.

## How each option works

| Option | Method |
|---|---|
| Health, food, water, oxygen | Tags `Cheat.GodMode`, `Cheat.NoStarve`, `Cheat.NoDehydrate`, `Cheat.NoSuffocate`, and the value is filled to its maximum |
| Radiation | Tag `DamageImmunity.Radiation`; `Radiation` and `RadiationAbsorbed` held at 0 |
| Body temperature | Tags `DamageImmunity.Heat` and `DamageImmunity.Cold`; `InternalTemperature` held at 20 |
| Tool energy | Tag `Cheat.UnlimitedBattery` |
| Facility power, easy crafting, databank | One byte each in `GameSettings`, which the game reads directly |
| Instant crafting and building | `CraftingTime` of the recipes set to 0.01. Base pieces are the recipes that `SN2BuilderConstructActionData.Recipe` points to. A fabricator never takes less than 0.1 s |
| Instant building, base structure | Rooms, hatches, ladders and docks have no recipe time (their recipes are menu duplicates). `BrushTypeSettings` in the default `UWESculpturalBaseModuleSettings` has a `TimePerCell` for each kind. `ConstructFinishDuration` in the default `AutoSN2Settings` is the last step of every build. A piece copies its time when it is placed |
| Instant scan | `SetScanSpeedScalar(100)`, normal is 1 |
| 100 slots | `SetMaxItems(100)`, normal depends on the player's equipment |
| Blueprints | Tag `Cheat.UnlockRecipes` on the game state with `AddGlobalTag` |
| Freeze daytime | `SetTimeOfDay(hour / 24)`, then `FreezeTime(true)` |
| Player speed | `SetBaseWalkSpeed` and `SetBaseSwimSpeed`. Fins add a fixed bonus to the current value, so calculate from the base value |
| Clear water | Console variable `r.Fog` 0 with `ExecuteConsoleCommand`, normal 1. The game's own `r.UWEFog` makes hardly any difference |
| Tadpole speed (Set move speed) | `MaxSwimSpeed`, `MaxWalkSpeed` and `MaxClimbSpeed` in its `CharacterMovement`, held at factor x the Tadpole's own attributes (climbing: x the class default). Changing the base attribute is not enough: the ScoutRay chassis adds 200, but the Seafrog replaces the values |

## Traps

- **Never set `bUnlockAllRecipes`.** It unlocks the recipes in the save for good.
- **Never call `OnRep_GameSettings` with the survival settings on.** The protections it adds cannot be removed until a reload.
- Tags on the player add up. Set them with `BP_SetLooseGameplayTagCount` (1 or 0), not with the add and remove functions.
- `Cheat.UnlimitedHealth` does not stop damage. `Cheat.GodMode` does.
- The game stores the blueprint tag and the frozen time in the save. The trainer clears them after loading if their options are off.
  Nothing else was found to stay after a reload.
- Items above the normal limit survive a reload (43 items with a limit of 29).
- The attribute, tag and power effects can look fine in memory and still not work. Test them in play.

## How the trainer runs game functions

Tags, slots, time and speed go through the game's own functions, which must run on its main thread. `src/Link.cs` copies the engine
object's function table into new memory, replaces the Tick entry in the copy, and points the object at the copy. The replacement looks
at a small mailbox every frame, runs the requested function if there is one, and continues with the original Tick. The game's code is
never changed, and closing the trainer points the object back.

The original recipe times and speeds are kept in that same memory. If the trainer is killed, the next one finds them there and restores
everything. It works together with mod loaders that hook Tick, such as UE4SS.
