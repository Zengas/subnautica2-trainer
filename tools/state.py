"""Shows what the options have changed in the loaded save. Read-only: run it before and after switching options."""
from collections import Counter
from sn2 import *

ch, gs = player(), game_state()
if not ch:
    sys.exit('Load a save first.')
for t, s in sorted(attribute_sets().items()):
    for f in {'UWESurvivalAttributeSet': ('Oxygen', 'Food', 'Water'), 'UWEHealthAttributeSet': ('Health', 'Radiation', 'InternalTemperature'),
              'UWEMechanicalAttributeSet': ('Energy', 'ScanSpeedScalar'), 'UWEMovementAttributeSet': ('MaxWalkSpeed', 'MaxSwimSpeed')}.get(t, ()):
        a = addr(s, f)
        print('%-22s base %-9.6g current %.6g' % (f, f32(a + 8), f32(a + 12)))


def offset(t, f): return next(o for _, n, o in props(TYPES[t]) if n == f)


cfg = addr(value(gs, 'GameConfigComponent'), 'GameSettings')
for label, g, f in (('Facility power', 'PowerConfigSettings', 'bEnableUnlimitedPower'), ('No materials', 'CraftingSettings', 'bEnableNoCost'),
                    ('Databank', 'StorySettings', 'bUnlockAllDatabankEntries'), ('PERMANENT recipe unlock', 'CraftingSettings', 'bUnlockAllRecipes')):
    print('%-22s %s' % (label, u8(cfg + offset('UWEGameConfigSettings', g) + offset('UWE' + g, f))))
print('%-22s %d' % ('Inventory slots', value(value(ch, 'InventoryComponent'), 'MaxItems', i32)))
t = addr(gs, 'GlobalGameplayTags')
print('%-22s %s' % ('Global tags', [name(u32(u64(t) + 8 * i)) for i in range(i32(t + 8))]))
print('%-22s %s' % ('Time frozen', value(value(gs, 'TimeOfDayComponent'), 'WorldTimeAtTimeFrozen', f64) >= 0))
build = {value(o, 'Recipe') for o in live('SN2BuilderConstructActionData')}
for label, inside in (('Crafting times', False), ('Building times', True)):
    print('%-22s %s' % (label, Counter(round(value(r, 'CraftingTime', f32), 2) for r in live('UWECraftingRecipe') if (r in build) == inside).most_common(4)))
