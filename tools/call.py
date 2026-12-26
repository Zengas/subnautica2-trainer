"""Runs one of the game's own functions, for experiments. THIS CHANGES THE RUNNING GAME: use a copy of a save.
Uses the same method as src/Link.cs. Close the trainer first.

    from call import *
    with Caller() as c:
        inv = value(player(), 'InventoryComponent')
        c('UWEInventoryComponent.SetMaxItems', inv, struct.pack('<i', 40))
        print(struct.unpack_from('<i', c('UWEInventoryComponent.NumItems', inv)))
        print(c.player_tags())
"""
import os, time
from sn2 import *


class Caller:
    def __enter__(self):
        src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'Link.cs'), encoding='utf-8').read()
        code = bytes.fromhex(''.join(re.findall('"([0-9A-F]{60,})"', src)))
        self.engine, self.table = engine(), u64(engine())
        if not in_image(self.table):
            raise SystemExit('Close the trainer first.')
        r = k.VirtualAllocEx(H, 0, 0x4000, 0x3000, 0x40)
        self.box = b = r + 0x2000
        wr(r, code[:50] + struct.pack('<Q', b) + code[58:])
        wr(r + 0x7F0, rd(self.table - 0x10, 0x1010))
        wr(r + 0x800 + 0x2F0, struct.pack('<Q', r))
        wr(b + 0x20, rd(self.table + 0x2F0, 8))
        wr(self.engine, struct.pack('<Q', r + 0x800))
        return self

    def __exit__(self, *_):
        wr(self.engine, struct.pack('<Q', self.table))

    def __call__(self, func, obj, args=b''):
        """Returns the 256-byte argument block; return values follow the arguments (see show(func))."""
        wr(self.box + 0x40, args.ljust(0x100, b'\0'))
        wr(self.box + 8, struct.pack('<QQQ', obj, FUNCS[func], u64(u64(obj) + 0x260)))
        wr(self.box + 0x28, struct.pack('<Q', slot(obj)))
        wr(self.box, struct.pack('<I', 1))
        for _ in range(300):
            if u32(self.box) != 1:
                break
            time.sleep(.01)
        if u32(self.box) != 2:
            raise RuntimeError('the game did not run ' + func)
        return rd(self.box + 0x40, 0x100)

    def player_tags(self):
        d, n = struct.unpack_from('<Qi', self('GameplayTagAssetInterface.BP_GetOwnedGameplayTags', value(player(), 'UWEAbilitySystemComponent')))
        return [name(u32(d + 8 * i)) for i in range(n)]


if __name__ == '__main__':
    with Caller() as c:
        print('Tags on the player:', [t for t in c.player_tags() if t.startswith(('Cheat', 'DamageImmunity'))])
        print('Items carried:', struct.unpack_from('<i', c('UWEInventoryComponent.NumItems', value(player(), 'InventoryComponent')))[0])
