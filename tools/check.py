"""Compares the running game with the version the trainer was made for, and says which options are affected.
Read-only. Load a save first, with the trainer closed, for the full check.

    python check.py                    compare with the newest baseline
    python check.py --save 0.2.0.3-1   record the running game as a new baseline
"""
import glob, json, os, re, sys
import sn2
from sn2 import *

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'baseline')
EVENT_SLOT, TICK_SLOT = 0x260, 0x2F0          # same numbers as in src/Link.cs
ALL = 'everything'
# What the trainer looks up by name, and what stops working without it.
FIELDS = [
    ('GameEngine', 'GameViewport', ALL), ('GameViewportClient', 'World', ALL), ('World', 'GameState', ALL),
    ('World', 'OwningGameInstance', ALL), ('GameInstance', 'LocalPlayers', ALL), ('Player', 'PlayerController', ALL),
    ('PlayerController', 'AcknowledgedPawn', ALL), ('AbilitySystemComponent', 'SpawnedAttributes', ALL),
    ('UWESurvivalAttributeSet', 'Oxygen', 'oxygen'), ('UWESurvivalAttributeSet', 'MaxOxygen', 'oxygen'),
    ('UWESurvivalAttributeSet', 'Food', 'food'), ('UWESurvivalAttributeSet', 'MaxFood', 'food'),
    ('UWESurvivalAttributeSet', 'Water', 'water'), ('UWESurvivalAttributeSet', 'MaxWater', 'water'),
    ('UWEHealthAttributeSet', 'Health', 'health'), ('UWEHealthAttributeSet', 'MaxHealth', 'health'),
    ('UWEHealthAttributeSet', 'Radiation', 'radiation'), ('UWEHealthAttributeSet', 'RadiationAbsorbed', 'radiation'),
    ('UWEHealthAttributeSet', 'InternalTemperature', 'body temperature'),
    ('UWEMechanicalAttributeSet', 'ScanSpeedScalar', 'instant scan'),
    ('UWEMovementAttributeSet', 'MaxWalkSpeed', 'player speed'), ('UWEMovementAttributeSet', 'MaxSwimSpeed', 'player speed'),
    ('SN2PossessableVehicle', 'Pilot', 'everything while in a vehicle'), ('SN2Tadpole', 'CurrentChassis', 'Tadpole speed'),
    ('SN2BaseCharacter', 'UWEAbilitySystemComponent', 'Tadpole speed'), ('Character', 'CharacterMovement', 'Tadpole speed'),
    ('CharacterMovementComponent', 'MaxSwimSpeed', 'Tadpole speed'), ('CharacterMovementComponent', 'MaxWalkSpeed', 'Tadpole speed'),
    ('UWESubmersibleMovementComponent', 'MaxClimbSpeed', 'Tadpole speed'),
    ('GameplayAttributeData', 'BaseValue', 'all values'), ('GameplayAttributeData', 'CurrentValue', 'all values'),
    ('UWEGameConfigSettings', 'PowerConfigSettings', 'facility power'), ('UWEPowerConfigSettings', 'bEnableUnlimitedPower', 'facility power'),
    ('UWEGameConfigSettings', 'CraftingSettings', 'easy crafting'), ('UWECraftingSettings', 'bEnableNoCost', 'easy crafting'),
    ('UWEGameConfigSettings', 'StorySettings', 'databank'), ('UWEStorySettings', 'bUnlockAllDatabankEntries', 'databank'),
    ('UWECraftingRecipe', 'CraftingTime', 'instant crafting, instant building'), ('SN2BuilderConstructActionData', 'Recipe', 'instant building'),
    ('UWESculpturalBaseModuleSettings', 'BrushTypeSettings', 'instant building'), ('UWEBrushTypeSettings', 'TimePerCell', 'instant building'),
    ('AutoSN2Settings', 'ConstructSettings', 'instant building'), ('ConstructSettings', 'ConstructFinishDuration', 'instant building'),
    ('UWEInventoryComponent', 'MaxItems', '100 slots'), ('UWETimeOfDayComponent', 'WorldTimeAtTimeFrozen', 'freeze daytime'),
]
FUNCTIONS = [
    ('UWEAbilitySystemComponent.BP_SetLooseGameplayTagCount', 'health, food, water, oxygen, radiation, temperature, tool energy'),
    ('UWEGameStateBase.AddGlobalTag', 'blueprints'), ('UWEGameStateBase.RemoveGlobalTag', 'blueprints'),
    ('UWEInventoryComponent.SetMaxItems', '100 slots'), ('UWEInventoryComponent.NumItems', '100 slots'),
    ('UWETimeOfDayComponent.SetTimeOfDay', 'freeze daytime'), ('UWETimeOfDayComponent.FreezeTime', 'freeze daytime'),
    ('UWEMechanicalSetComponent.SetScanSpeedScalar', 'instant scan'),
    ('KismetSystemLibrary.ExecuteConsoleCommand', 'clear water'), ('KismetSystemLibrary.GetConsoleVariableIntValue', 'clear water'),
    ('UWEMovementSetComponent.SetBaseSwimSpeed', 'player speed'), ('UWEMovementSetComponent.SetBaseWalkSpeed', 'player speed'),
]
TAGS = [('Cheat.GodMode', 'health'), ('Cheat.NoStarve', 'food'), ('Cheat.NoDehydrate', 'water'), ('Cheat.NoSuffocate', 'oxygen'),
        ('DamageImmunity.Radiation', 'radiation'), ('DamageImmunity.Heat', 'body temperature'), ('DamageImmunity.Cold', 'body temperature'),
        ('Cheat.UnlimitedBattery', 'tool energy'), ('Cheat.UnlockRecipes', 'blueprints')]
IN_SAVE = [('player', 'UWEAbilitySystemComponent', ALL), ('player', 'InventoryComponent', '100 slots'), ('player', 'MechanicalSetComponent', 'instant scan'),
           ('player', 'MovementSetComponent', 'player speed'), ('player', 'SurvivalSetComponent', ALL),
           ('game state', 'GameConfigComponent', ALL), ('game state', 'TimeOfDayComponent', 'freeze daytime'), ('game state', 'GlobalGameplayTags', 'blueprints')]

saving = sys.argv[2] if len(sys.argv) > 2 and sys.argv[1] == '--save' else None
files = sorted(glob.glob(os.path.join(HERE, '*.json')), key=lambda f: [int(x) for x in re.findall(r'\d+', os.path.basename(f))])
old = json.load(open(files[-1])) if files and not saving else {}
now, bad = {}, 0


def report(key, val, need):
    global bad
    now[key] = val
    was = old.get(key)
    if val is None:
        bad += 1
        print('MISSING  %-62s affects: %s' % (key, need))
    elif old and was != val:
        print('changed  %-62s %s -> %s (%s)' % (key, was, val, need))


def code_at(vt, slot):
    a = u64(vt + slot)
    return (rd(a + 16, 32) or b'').hex() if in_image(a) else None      # mod loaders replace the first bytes, so skip them


print('Game: %s\nBaseline: %s\n' % (sn2.PID, os.path.basename(files[-1])[:-5] if old else 'none'))
ch, gs = player(), game_state()
for c, f, need in FIELDS:
    d = {n: o for _, n, o in reversed(props(TYPES[c]))} if c in TYPES else {}
    report('field %s.%s' % (c, f), d.get(f), need)
for f, need in FUNCTIONS:
    report('function ' + f, ', '.join('%s@%d' % (n, o) for _, n, o in props(FUNCS[f], False)) if f in FUNCS else None, need)
N = all_names()
for t, need in TAGS:
    report('tag ' + t, 'present' if t in N else None, need)

# The two places in the function tables that src/Link.cs uses. If a slot moved, look for the old code elsewhere in the table.
ev, vt = u64(cls(engine())), u64(engine())
if not in_image(vt):
    print('The trainer is attached. Close it for the function table check.')
else:
    for key, table, slot_ in (('code ProcessEvent', ev, EVENT_SLOT), ('code Tick', vt, TICK_SLOT)):
        code = code_at(table, slot_)
        was = old.get(key)
        report(key, code, ALL)
        if was and was != code:
            same = [hex(s) for s in range(0, 0x800, 8) if code_at(table, s) == was]
            print('         the old code is now at slot: %s' % (', '.join(same) or 'not found, see docs/UPDATING.md step 3'))
if ch:
    for who, f, need in IN_SAVE:
        o = ch if who == 'player' else gs
        report('%s %s' % (who, f), addr(o, f) - o if addr(o, f) else None, need)
    for s in ('UWESurvivalAttributeSet', 'UWEHealthAttributeSet', 'UWEMovementAttributeSet', 'UWEMechanicalAttributeSet'):
        report('player has ' + s, 'yes' if s in attribute_sets() else None, ALL)
    print('Recipes: %d, base pieces: %d' % (len(live('UWECraftingRecipe')), len(live('SN2BuilderConstructActionData'))))
else:
    print('No save loaded: the player checks were skipped.')

if saving:
    if not ch or bad or 'code Tick' not in now:
        sys.exit('\nNot saved: load a save, close the trainer and fix what is missing first.')
    json.dump(now, open(os.path.join(HERE, saving + '.json'), 'w'), indent=1)
    print('\nBaseline saved: ' + saving)
else:
    print('\n%s' % ('%d things are missing.' % bad if bad else 'Everything the trainer needs was found.'))
