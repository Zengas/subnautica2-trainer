using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SN2Trainer
{
    // Lets the trainer ask the game to run one of its own functions, on the game's main thread.
    // The engine object gets a private copy of its function table in which the once-per-frame entry
    // first checks a small mailbox. No game code is changed, and Remove() puts the original table back.
    class Link
    {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        const int TickSlot = 0x2F0, EventSlot = 0x260, TableBytes = 0x1000;
        const ulong Magic = 0x31524E5254324E53;          // "SN2TRNR1"
        const string Code =
            "534881EC8000000048894C242048895424284C894424304C894C24380F114424400F114C24500F115424600F115C2470" +
            "48BB000000000000000065488B04254800000089433CFF4338833B017529488B4B08488B43284839087516488B5310" +
            "4C8D4340488B4318FFD0C70302000000EB06C70303000000488B4C2420488B5424284C8B4424304C8B4C2438" +
            "0F104424400F104C24500F105424600F105C2470488B43204881C4800000005BFFE0";

        readonly Memory m;
        ulong engine, region;
        ulong Box { get { return region + 0x2000; } }
        public ulong Notes { get { return region + 0x2200; } }      // values to restore; survives a trainer crash
        public ulong Journal { get { return region + 0x4000; } }
        public const int JournalMax = 680;
        public ulong Text { get { return region + 0x3000; } }            // room for one text argument
        public ulong BaseJournal { get { return region + 0x7000; } }     // the same for base building times
        public const int BaseJournalMax = 500;
        public bool TookOver;

        public Link(Memory mem) { m = mem; }

        static byte[] Hex(string s)
        {
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }

        public bool Install(ulong engineObject)
        {
            engine = engineObject;
            ulong table = m.U64(engine);
            if (!m.InImage(table))
            {
                // Left over from a trainer that did not close normally: take it over.
                ulong r = table - 0x800;
                if (m.U64(r + 0x2200) == Magic) { region = r; TookOver = true; return Beats(); }
                return false;
            }
            ulong tick = m.U64(table + TickSlot);
            var copy = m.Read(table - 0x10, TableBytes + 0x10);
            if (copy == null || !m.InImage(tick)) return false;
            region = m.Alloc(0x9000);
            if (region == 0) return false;
            var code = Hex(Code);
            BitConverter.GetBytes(Box).CopyTo(code, 50);
            BitConverter.GetBytes(region).CopyTo(copy, 0x10 + TickSlot);
            if (!m.Write(Box + 0x20, BitConverter.GetBytes(tick)) || !m.Write(Box + 0x30, BitConverter.GetBytes(table)) ||
                !m.Write(Notes, BitConverter.GetBytes(Magic)) || !m.Write(region, code) || !m.Write(region + 0x7F0, copy)) return false;
            if (!m.Write(engine, BitConverter.GetBytes(region + 0x800))) return false;
            if (Beats()) return true;
            Remove();
            return false;
        }

        // The entry must run every frame, on the thread that owns the game window.
        bool Beats()
        {
            uint a = m.U32(Box + 0x38);
            for (int i = 0; i < 40; i++)
            {
                Thread.Sleep(100);
                if (m.U32(Box + 0x38) - a >= 3)
                {
                    uint pid; m.Game.Refresh();
                    return m.U32(Box + 0x3C) == GetWindowThreadProcessId(m.Game.MainWindowHandle, out pid);
                }
            }
            return false;
        }

        public void Remove()
        {
            if (region == 0 || !m.Alive) return;
            m.Write(engine, m.Read(Box + 0x30, 8));      // the small memory block stays, so a frame in progress is safe
            region = 0;
        }

        // Runs obj.func(args) in the game. Returns the argument block afterwards, or null if it did not run.
        public byte[] Call(ulong obj, ulong func, params byte[][] args)
        {
            if (region == 0 || func == 0 || !m.IsLive(obj)) return null;
            if (m.U32(Box) == 1) return null;            // an earlier request is still waiting
            ulong run = m.U64(m.U64(obj) + EventSlot);
            if (!m.InImage(run)) return null;
            var p = new byte[0x100]; int n = 0;
            foreach (var a in args) { a.CopyTo(p, n); n += a.Length; }
            var head = new byte[0x18];
            BitConverter.GetBytes(obj).CopyTo(head, 0); BitConverter.GetBytes(func).CopyTo(head, 8); BitConverter.GetBytes(run).CopyTo(head, 16);
            m.Write(Box + 0x40, p); m.Write(Box + 8, head); m.Write(Box + 0x28, BitConverter.GetBytes(m.SlotOf(obj)));
            m.Write(Box, BitConverter.GetBytes(1));
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 2500)
            {
                uint s = m.U32(Box);
                if (s == 2) return m.Read(Box + 0x40, 0x100);
                if (s != 1) return null;
                Thread.Sleep(2);
            }
            m.Write(Box, BitConverter.GetBytes(0));
            return null;
        }
    }
}
