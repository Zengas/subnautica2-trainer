"""Shows the game's machine code: python disasm.py <address in the exe, hex> [instructions]    (needs: pip install capstone)"""
import capstone
from sn2 import *
a, n = int(sys.argv[1], 16), int(sys.argv[2]) if len(sys.argv) > 2 else 60
for i in list(capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64).disasm(rd(BASE + a, n * 15), a))[:n]:
    print('%x  %s %s' % (i.address, i.mnemonic, i.op_str))
