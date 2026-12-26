using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SN2Trainer
{
    // Reads and writes the running game's memory, and understands its object system by name.
    class Memory
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, ulong addr, byte[] buf, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, ulong addr, byte[] buf, IntPtr size, out IntPtr written);
        [DllImport("kernel32.dll")] static extern ulong VirtualAllocEx(IntPtr h, ulong addr, IntPtr size, uint type, uint protect);

        IntPtr handle;
        public Process Game;
        public ulong Base;
        public int ImageSize;
        ulong names, objects;                       // name table, object table
        readonly Dictionary<uint, string> nameCache = new Dictionary<uint, string>();
        readonly Dictionary<ulong, Dictionary<string, int>> layouts = new Dictionary<ulong, Dictionary<string, int>>();

        public bool Open(Process p)
        {
            handle = OpenProcess(0x0438, false, p.Id);   // query, read, write, allocate
            if (handle == IntPtr.Zero) return false;
            Game = p;
            Base = (ulong)p.MainModule.BaseAddress.ToInt64();
            ImageSize = p.MainModule.ModuleMemorySize;
            return true;
        }
        public void Close() { if (handle != IntPtr.Zero) CloseHandle(handle); handle = IntPtr.Zero; }
        public bool Alive { get { try { return handle != IntPtr.Zero && !Game.HasExited; } catch { return false; } } }

        public byte[] Read(ulong a, int n)
        {
            if (a < 0x10000) return null;
            var b = new byte[n]; IntPtr r;
            return ReadProcessMemory(handle, a, b, (IntPtr)n, out r) && r.ToInt64() == n ? b : null;
        }
        public bool Write(ulong a, byte[] b)
        {
            IntPtr w;
            return a >= 0x10000 && WriteProcessMemory(handle, a, b, (IntPtr)b.Length, out w) && w.ToInt64() == b.Length;
        }
        public ulong Alloc(int size) { return VirtualAllocEx(handle, 0, (IntPtr)size, 0x3000, 0x40); }

        public ulong U64(ulong a) { var b = Read(a, 8); return b == null ? 0 : BitConverter.ToUInt64(b, 0); }
        public uint U32(ulong a) { var b = Read(a, 4); return b == null ? 0 : BitConverter.ToUInt32(b, 0); }
        public int I32(ulong a) { return (int)U32(a); }
        public float F32(ulong a) { var b = Read(a, 4); return b == null ? float.NaN : BitConverter.ToSingle(b, 0); }
        public int U8(ulong a) { var b = Read(a, 1); return b == null ? -1 : b[0]; }
        public bool WriteF(ulong a, float v) { return Write(a, BitConverter.GetBytes(v)); }
        public bool InImage(ulong a) { return a > Base && a < Base + (ulong)ImageSize; }

        // ---- locating the two engine tables by the code that uses them ----
        public bool FindTables()
        {
            ulong n = FindRef(new[] { 0x48, 0x8D, 0x0D, -1, -1, -1, -1, 0xE8, -1, -1, -1, -1, 0x4C, 0x8B, 0xC0, 0xC6, 0x05, -1, -1, -1, -1, 0x01 }, 3);
            ulong o = FindRef(new[] { 0x48, 0x8B, 0x05, -1, -1, -1, -1, 0x48, 0x8B, 0x0C, 0xC8, 0x48, 0x8D, 0x04, 0xD1 }, 5);
            if (n == 0 || o == 0) return false;
            names = n; objects = o;
            return Name(0) == "None" && Name(3) == "ByteProperty" && ObjectCount > 1000;
        }
        // Address referenced by the pattern's first instruction; needs the same answer `votes` times.
        ulong FindRef(int[] pat, int votes)
        {
            var tally = new Dictionary<ulong, int>();
            const int step = 0x400000;
            for (int off = 0x1000; off < ImageSize; off += step)
            {
                int len = Math.Min(step + 64, ImageSize - off);
                var d = Read(Base + (ulong)off, len);
                if (d == null) continue;
                int last = len - pat.Length;
                for (int i = 0; i < last; i++)
                {
                    if (d[i] != 0x48 || d[i + 1] != pat[1] || d[i + 2] != pat[2]) continue;
                    int k = 3;
                    while (k < pat.Length && (pat[k] < 0 || d[i + k] == pat[k])) k++;
                    if (k < pat.Length) continue;
                    ulong t = Base + (ulong)(off + i + 7 + BitConverter.ToInt32(d, i + 3));
                    int c; tally.TryGetValue(t, out c); tally[t] = c + 1;
                    if (c + 1 >= votes) return t;
                }
            }
            return 0;
        }

        // ---- names ----
        public string Name(uint id, uint number = 0)
        {
            string s;
            if (!nameCache.TryGetValue(id, out s))
            {
                ulong e = U64(names + 0x10 + 8 * (ulong)(id >> 16)) + (id & 0xFFFF) * 2;
                var h = Read(e, 2);
                if (h == null) return "?";
                int head = BitConverter.ToUInt16(h, 0), len = head >> 6;
                bool wide = (head & 1) != 0;
                var b = Read(e + 2, wide ? len * 2 : len);
                s = b == null ? "?" : (wide ? Encoding.Unicode : Encoding.ASCII).GetString(b);
                nameCache[id] = s;
            }
            return number == 0 ? s : s + "_" + (number - 1);
        }
        // Finds the ids of the wanted names by walking the whole table.
        public Dictionary<string, uint> FindNames(ICollection<string> wanted)
        {
            var r = new Dictionary<string, uint>();
            uint blocks = U32(names + 8), cur = U32(names + 12);
            for (uint b = 0; b <= blocks && r.Count < wanted.Count; b++)
            {
                var d = Read(U64(names + 0x10 + 8 * (ulong)b), b < blocks ? 0x20000 : (int)cur);
                if (d == null) continue;
                int q = 0;
                while (q + 2 <= d.Length)
                {
                    int head = BitConverter.ToUInt16(d, q), len = head >> 6;
                    if (len == 0) break;
                    bool wide = (head & 1) != 0;
                    int n = wide ? len * 2 : len;
                    if (!wide && q + 2 + n <= d.Length && len < 40)
                    {
                        var s = Encoding.ASCII.GetString(d, q + 2, n);
                        if (wanted.Contains(s)) r[s] = (b << 16) | (uint)(q >> 1);
                    }
                    q = (q + 2 + n + 1) & ~1;
                }
            }
            return r;
        }

        // ---- objects ----
        public int ObjectCount { get { return I32(objects + 0x14); } }
        public string ObjName(ulong o) { var b = Read(o + 0x18, 8); return b == null ? "?" : Name(BitConverter.ToUInt32(b, 0), BitConverter.ToUInt32(b, 4)); }
        public ulong ClassOf(ulong o) { return U64(o + 0x10); }
        public ulong OuterOf(ulong o) { return U64(o + 0x20); }
        public string ClassName(ulong o) { return ObjName(ClassOf(o)); }
        public ulong SlotOf(ulong o)      // where the object table points at this object
        {
            uint i = U32(o + 0xC);
            return i >= (uint)ObjectCount ? 0 : U64(U64(objects) + 8 * (ulong)(i >> 16)) + (i & 0xFFFF) * 24 + 8;
        }
        public bool IsLive(ulong o) { if (o == 0) return false; ulong s = SlotOf(o); return s != 0 && U64(s) == o; }

        public IEnumerable<ulong> Objects()
        {
            int n = ObjectCount; ulong table = U64(objects);
            for (int c = 0; c * 65536 < n; c++)
            {
                int cnt = Math.Min(65536, n - c * 65536);
                var b = Read(U64(table + 8 * (ulong)c), cnt * 24);
                if (b == null) continue;
                for (int i = 0; i < cnt; i++)
                {
                    ulong o = BitConverter.ToUInt64(b, i * 24 + 8);
                    if (o != 0) yield return o;
                }
            }
        }

        public void ForgetLayouts() { layouts.Clear(); }
        // Field name -> offset for a class or struct, including its parents.
        public Dictionary<string, int> Layout(ulong cls)
        {
            Dictionary<string, int> r;
            if (layouts.TryGetValue(cls, out r)) return r;
            r = new Dictionary<string, int>();
            int guard = 0;
            for (ulong c = cls; c != 0 && guard < 40; c = U64(c + 0x40), guard++)
            {
                int g = 0;
                for (ulong p = U64(c + 0x50); p != 0 && g < 2000; p = U64(p + 0x18), g++)
                {
                    var b = Read(p + 0x20, 0x28);
                    if (b == null) break;
                    var s = Name(BitConverter.ToUInt32(b, 0), BitConverter.ToUInt32(b, 4));
                    if (!r.ContainsKey(s)) r[s] = BitConverter.ToInt32(b, 0x24);
                }
            }
            if (r.Count > 0) layouts[cls] = r;
            return r;
        }
        public int Offset(ulong obj, string field)
        {
            int v; return Layout(ClassOf(obj)).TryGetValue(field, out v) ? v : -1;
        }
        // Address of a field, or 0 if the object has none by that name.
        public ulong Field(ulong obj, string field)
        {
            if (obj == 0) return 0;
            int o = Offset(obj, field); return o < 0 ? 0 : obj + (ulong)o;
        }
        public ulong Ref(ulong obj, string field) { ulong f = Field(obj, field); return f == 0 ? 0 : U64(f); }
    }
}
