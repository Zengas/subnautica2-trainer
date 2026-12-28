"""Reads the running game by name. Python 3 on Windows, no packages needed. Reading never changes the game.

    python -i sn2.py                 explore by hand, for example:
    >>> show('UWEHealthAttributeSet')            fields and offsets of a class
    >>> find('SetMaxItems')                      functions and classes containing a text
    >>> value(player(), 'InventoryComponent')
"""
import ctypes as C, re, struct, subprocess, sys
from ctypes import wintypes as W

GAME = 'Subnautica2-Win64-Shipping.exe'
# Code that uses the two engine tables. The same patterns are in src/Memory.cs.
NAMES = rb'\x48\x8D\x0D(....)\xE8....\x4C\x8B\xC0\xC6\x05....\x01'
OBJECTS = rb'\x48\x8B\x05(....)\x48\x8B\x0C\xC8\x48\x8D\x04\xD1'

k = C.WinDLL('kernel32', use_last_error=True)
k.OpenProcess.restype = W.HANDLE
k.ReadProcessMemory.argtypes = [W.HANDLE, C.c_uint64, C.c_void_p, C.c_size_t, C.c_void_p]
k.WriteProcessMemory.argtypes = [W.HANDLE, C.c_uint64, C.c_void_p, C.c_size_t, C.c_void_p]
k.VirtualAllocEx.argtypes = [W.HANDLE, C.c_uint64, C.c_size_t, W.DWORD, W.DWORD]
k.VirtualAllocEx.restype = C.c_uint64


def _pid():
    out = subprocess.check_output(['tasklist', '/FI', 'IMAGENAME eq ' + GAME, '/FO', 'CSV', '/NH']).decode('latin1')
    if '","' not in out:
        sys.exit('Start the game first.')
    return int(out.split('","')[1])


PID = _pid()
H = k.OpenProcess(0x0438, False, PID)
if not H:
    sys.exit('Windows blocked access to the game.')


def rd(a, n):
    b = C.create_string_buffer(n)
    return b.raw if a and k.ReadProcessMemory(H, a, b, n, None) else None


def wr(a, b):
    if not k.WriteProcessMemory(H, a, b, len(b), None):
        raise OSError('write failed at %x' % a)


def _num(fmt, bad):
    n = struct.calcsize(fmt)

    def f(a):
        b = rd(a, n)
        return struct.unpack(fmt, b)[0] if b else bad
    return f


u8, u32, i32, u64, f32, f64 = (_num('<' + c, b) for c, b in (('B', None), ('I', 0), ('i', 0), ('Q', 0), ('f', None), ('d', None)))

_ps = C.WinDLL('psapi')
_ps.EnumProcessModules.argtypes = [W.HANDLE, C.c_void_p, W.DWORD, C.c_void_p]
_m = (C.c_uint64 * 1)()
_ps.EnumProcessModules(H, _m, 8, C.byref(W.DWORD()))
BASE = _m[0]
SIZE = u32(BASE + u32(BASE + 0x3C) + 0x50)


def in_image(a):
    return BASE < a < BASE + SIZE


def scan(patterns):
    """Addresses each pattern's first instruction points at, most common first."""
    hits = [{} for _ in patterns]
    for off in range(0x1000, SIZE, 0x400000):
        d = rd(BASE + off, min(0x400040, SIZE - off))
        for h, p in zip(hits, patterns):
            for m in re.finditer(p, d or b'', re.S):
                t = BASE + off + m.start() + 7 + struct.unpack('<i', m.group(1))[0]
                h[t] = h.get(t, 0) + 1
    return [sorted(h.items(), key=lambda x: -x[1]) for h in hits]


_n, _o = scan([NAMES, OBJECTS])
NP, GO = (_n[0][0] if _n else 0), (_o[0][0] if _o else 0)
_cache = {}


def name(i, num=0):
    if i not in _cache:
        e = u64(NP + 0x10 + 8 * (i >> 16)) + (i & 0xFFFF) * 2
        h = u32(e) & 0xFFFF
        b = rd(e + 2, (h >> 6) * (2 if h & 1 else 1)) or b''
        _cache[i] = b.decode('utf-16le' if h & 1 else 'latin1', 'replace')
    return _cache[i] + ('_%d' % (num - 1) if num else '')


def all_names():
    """The whole name table: text -> id."""
    last, cur, r = u32(NP + 8), u32(NP + 12), {}
    for b in range(last + 1):
        d, q = rd(u64(NP + 0x10 + 8 * b), 0x20000 if b < last else cur) or b'', 0
        while q + 2 <= len(d):
            h = struct.unpack_from('<H', d, q)[0]
            n = (h >> 6) * (2 if h & 1 else 1)
            if not n:
                break
            if not h & 1:
                r[d[q + 2:q + 2 + n].decode('latin1')] = (b << 16) | (q >> 1)
            q = (q + 3 + n) & ~1
    return r


if not GO or name(0) != 'None' or name(3) != 'ByteProperty':
    sys.exit('The engine tables were not found: the two patterns need updating (docs/UPDATING.md, step 2).')


def oname(o):
    b = rd(o + 0x18, 8)
    return name(*struct.unpack('<II', b)) if b else '?'


def cls(o): return u64(o + 0x10)
def outer(o): return u64(o + 0x20)


def full(o):
    r = []
    while o:
        r.append(oname(o))
        o = outer(o)
    return '.'.join(reversed(r))


def slot(o):
    i = u32(o + 0xC)
    return u64(u64(GO) + 8 * (i >> 16)) + (i & 0xFFFF) * 24 + 8


def objects():
    n, t = u32(GO + 0x14), u64(GO)
    for c in range((n + 65535) // 65536):
        cnt = min(65536, n - c * 65536)
        b = rd(u64(t + 8 * c), cnt * 24) or b''
        for i in range(len(b) // 24):
            o = struct.unpack_from('<Q', b, i * 24 + 8)[0]
            if o:
                yield o


def props(c, parents=True):
    """[(declaring class, field, offset)] of a class, struct or function."""
    r = []
    while c:
        p, g = u64(c + 0x50), 0
        while p and g < 2000:
            r.append((oname(c), name(u32(p + 0x20), u32(p + 0x24)), i32(p + 0x44)))
            p, g = u64(p + 0x18), g + 1
        c = u64(c + 0x40) if parents else 0
    return r


_layout = {}


def value(o, field, read=u64):
    """Reads a field of an object by name."""
    a = addr(o, field)
    return read(a) if a else 0


def addr(o, field):
    if not o:
        return 0
    c = cls(o)
    if c not in _layout:
        d = {}
        for _, n, off in props(c):
            d.setdefault(n, off)
        _layout[c] = d
    return o + _layout[c][field] if field in _layout[c] else 0


INDEX, TYPES = {}, {}          # class name -> objects;  type name -> its class or struct object
for _x in objects():
    INDEX.setdefault(oname(cls(_x)), []).append(_x)
for _x in INDEX.get('Class', []) + INDEX.get('ScriptStruct', []) + INDEX.get('BlueprintGeneratedClass', []):
    TYPES[oname(_x)] = _x
FUNCS = {oname(outer(_x)) + '.' + oname(_x): _x for _x in INDEX.get('Function', [])}


def live(n): return [o for o in INDEX.get(n, []) if not oname(o).startswith('Default__')]
def engine(): return live('GameEngine')[0]
def world(): return value(value(engine(), 'GameViewport'), 'World')
def game_state(): return value(world(), 'GameState')


def player():
    """The player's character, or 0 at the main menu."""
    a = addr(value(world(), 'OwningGameInstance'), 'LocalPlayers')
    p = u64(u64(a)) if a and i32(a + 8) > 0 else 0
    pawn = value(value(p, 'PlayerController'), 'AcknowledgedPawn')
    pawn = value(pawn, 'Pilot') or pawn          # in a vehicle
    return pawn if addr(pawn, 'SurvivalSetComponent') else 0


def attribute_sets():
    a = addr(value(player(), 'UWEAbilitySystemComponent'), 'SpawnedAttributes')
    sets = [u64(u64(a) + 8 * i) for i in range(min(i32(a + 8), 64))] if a else []
    return {oname(cls(s)): s for s in sets if s}


def show(type_name):
    for d, n, off in props(TYPES.get(type_name) or FUNCS[type_name]):
        print('%-40s +0x%-5x %s' % (n, off, d))


def find(text):
    for n in sorted(set(TYPES) | set(FUNCS)):
        if text.lower() in n.lower():
            print(n)
