using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace SN2Trainer
{
    enum Opt
    {
        Health, Food, Water, Oxygen, Radiation, Temperature, ToolEnergy, FacilityPower,
        InstantCraft, InstantBuild, FreeCraft, InstantScan, Inventory, Blueprints, Databank, FreezeTime, Speed
    }
    enum Phase { NoGame, Connecting, Menu, Playing, Unsupported }

    // What the window shows; replaced as a whole on every pass.
    class Status
    {
        public Phase Phase; public int Pid; public string Detail = "";
        public float Oxygen, MaxOxygen, Health, MaxHealth, Food, MaxFood, Water, MaxWater;
        public bool[] Active = new bool[17];
        public bool[] Failed = new bool[17];
    }

    class Engine
    {
        const string GameName = "Subnautica2-Win64-Shipping";
        const float Fast = 0.01f;           // seconds per craft or base piece while the instant options are on
        const float ScanFast = 100f;
        const int Slots = 100;

        static readonly string[] TagNames = { "Cheat.GodMode", "Cheat.NoStarve", "Cheat.NoDehydrate", "Cheat.NoSuffocate",
            "DamageImmunity.Radiation", "DamageImmunity.Heat", "DamageImmunity.Cold", "Cheat.UnlimitedBattery", "Cheat.UnlockRecipes" };
        static readonly string[] FuncNames = {
            "UWEAbilitySystemComponent.BP_SetLooseGameplayTagCount", "UWEGameStateBase.AddGlobalTag", "UWEGameStateBase.RemoveGlobalTag",
            "UWEInventoryComponent.SetMaxItems", "UWEInventoryComponent.NumItems", "UWETimeOfDayComponent.SetTimeOfDay",
            "UWETimeOfDayComponent.FreezeTime", "UWEMechanicalSetComponent.SetScanSpeedScalar",
            "UWEMovementSetComponent.SetBaseSwimSpeed", "UWEMovementSetComponent.SetBaseWalkSpeed" };

        // Set by the window, read by the worker.
        public readonly bool[] Want = new bool[17];
        public volatile int Hour = 12;
        public volatile float SpeedFactor = 2f;
        public volatile Status Status = new Status();
        public event Action<string> Notice;

        Thread worker; volatile bool stop;
        Memory m; Link link;
        ulong engineObj;
        Dictionary<string, uint> tags; Dictionary<string, ulong> funcs;
        readonly List<ulong> crafts = new List<ulong>(), builds = new List<ulong>();

        ulong state, pawn, asc, inv, mech, move, survivalSet, healthSet, movementSet, mechSet, config, clock;
        readonly bool[] on = new bool[17];
        int frozenHour; bool fresh; int pass; DateTime lastScan;

        public void Start() { worker = new Thread(Run) { IsBackground = true }; worker.Start(); }
        // Switches everything off in the game, then lets go of it.
        public void Stop() { stop = true; if (worker != null) worker.Join(8000); }
        void Say(string s) { var n = Notice; if (n != null) n(s); }

        void Run()
        {
            while (!stop)
            {
                try
                {
                    if (m == null || !m.Alive) { if (m != null) AllOff(); Drop(); Connect(); }
                    else Pass();
                }
                catch (Exception e) { Status = new Status { Phase = Phase.Connecting, Detail = e.Message }; Thread.Sleep(500); }
                for (int i = 0; i < (m == null ? 10 : 1) && !stop; i++) Thread.Sleep(100);
            }
            try { if (m != null && m.Alive && link != null) { ReleaseAll(); link.Remove(); } } catch { }
            Drop();
        }
        // The game has closed: the next session starts with every option off.
        void AllOff() { Array.Clear(Want, 0, Want.Length); }
        void Drop()
        {
            if (m != null) m.Close();
            m = null; link = null; state = pawn = 0; Array.Clear(on, 0, on.Length);
        }

        // ---------------------------------------------------------------- connecting
        void Connect()
        {
            var p = Process.GetProcessesByName(GameName).FirstOrDefault();
            if (p == null) { AllOff(); Status = new Status { Phase = Phase.NoGame }; return; }
            if ((DateTime.Now - p.StartTime).TotalSeconds < 15 || p.MainWindowHandle == IntPtr.Zero)
            { Status = new Status { Phase = Phase.Connecting, Pid = p.Id, Detail = "Game is starting" }; return; }
            Status = new Status { Phase = Phase.Connecting, Pid = p.Id, Detail = "Reading the game" };
            var mem = new Memory();
            if (!mem.Open(p)) { Status = new Status { Phase = Phase.Connecting, Pid = p.Id, Detail = "Windows blocked access. Run the trainer as administrator." }; return; }
            if (!mem.FindTables()) { mem.Close(); Unsupported(p.Id); return; }
            m = mem;
            Scan();
            if (engineObj == 0) { Drop(); return; }      // too early, try again
            tags = m.FindNames(new HashSet<string>(TagNames));
            link = new Link(m);
            if (!link.Install(engineObj)) { link = null; Drop(); Unsupported(p.Id); return; }
            RestoreJournal();
        }
        void Unsupported(int pid)
        {
            Status = new Status { Phase = Phase.Unsupported, Pid = pid, Detail = "This game version is not supported yet. Nothing was changed." };
            for (int i = 0; i < 100 && !stop; i++) Thread.Sleep(100);
        }

        // One walk over all game objects, picking out what the options need.
        void Scan()
        {
            var fn = new HashSet<string>(FuncNames.Select(f => f.Split('.')[1]));
            var f2 = new Dictionary<string, ulong>(); var recipes = new List<ulong>(); var forBuilding = new HashSet<ulong>();
            var kinds = new Dictionary<ulong, string>(); ulong eng = 0; int recipeOff = -1;
            foreach (ulong o in m.Objects())
            {
                ulong c = m.ClassOf(o); string k;
                if (!kinds.TryGetValue(c, out k)) kinds[c] = k = m.ObjName(c);
                if (k == "Function")
                {
                    var n = m.ObjName(o);
                    if (fn.Contains(n)) f2[m.ObjName(m.OuterOf(o)) + "." + n] = o;
                }
                else if (k == "GameEngine") { if (!m.ObjName(o).StartsWith("Default__")) eng = o; }
                else if (k == "UWECraftingRecipe") recipes.Add(o);
                else if (k == "SN2BuilderConstructActionData")
                {
                    if (recipeOff < 0) recipeOff = m.Offset(o, "Recipe");
                    if (recipeOff > 0) forBuilding.Add(m.U64(o + (ulong)recipeOff));
                }
            }
            engineObj = eng; funcs = f2;
            crafts.Clear(); builds.Clear();
            foreach (var r in recipes) (forBuilding.Contains(r) ? builds : crafts).Add(r);
            lastScan = DateTime.Now;
        }

        // ---------------------------------------------------------------- one pass, about ten times a second
        void Pass()
        {
            pass++;
            var s = new Status { Pid = m.Game.Id, Phase = Phase.Menu, Detail = "Load a save to start" };
            ulong world = m.Ref(m.Ref(engineObj, "GameViewport"), "World");
            ulong gs = m.Ref(world, "GameState");
            ulong cfg = gs == 0 ? 0 : m.Ref(gs, "GameConfigComponent");
            ulong p = PlayerPawn(world);
            if (gs != state) { state = gs; pawn = 0; fresh = true; m.ForgetLayouts(); on[(int)Opt.Blueprints] = on[(int)Opt.Databank] = on[(int)Opt.FreezeTime] = on[(int)Opt.FacilityPower] = on[(int)Opt.FreeCraft] = false; }
            if (p != 0 && m.Offset(p, "SurvivalSetComponent") >= 0 && p != pawn) NewPawn(p);
            if (cfg == 0 || pawn == 0 || !m.IsLive(pawn)) { pawn = 0; Status = s; return; }
            config = m.Field(cfg, "GameSettings"); clock = m.Ref(gs, "TimeOfDayComponent");

            if (fresh)
            {
                // The game stores these two in the save. Treat a leftover as switched on, so it is
                // cleared below unless the option is wanted.
                fresh = false; frozenHour = -1;
                on[(int)Opt.Blueprints] = HasGlobalTag("Cheat.UnlockRecipes");
                on[(int)Opt.FreezeTime] = Frozen();
            }
            s.Phase = Phase.Playing; s.Detail = "";
            if ((on[(int)Opt.InstantCraft] || on[(int)Opt.InstantBuild]) && (DateTime.Now - lastScan).TotalSeconds > 60) Scan();
            foreach (Opt o in Enum.GetValues(typeof(Opt)))
            {
                int i = (int)o; bool ok;
                if (Want[i]) { ok = Apply(o, !on[i]); on[i] = ok; s.Failed[i] = !ok; }
                else if (on[i]) { if (Release(o)) on[i] = false; }
                s.Active[i] = on[i];
            }
            s.Oxygen = Val(survivalSet, "Oxygen"); s.MaxOxygen = Val(survivalSet, "MaxOxygen");
            s.Food = Val(survivalSet, "Food"); s.MaxFood = Val(survivalSet, "MaxFood");
            s.Water = Val(survivalSet, "Water"); s.MaxWater = Val(survivalSet, "MaxWater");
            s.Health = Val(healthSet, "Health"); s.MaxHealth = Val(healthSet, "MaxHealth");
            Status = s;
        }
        ulong PlayerPawn(ulong world)
        {
            ulong list = m.Field(m.Ref(world, "OwningGameInstance"), "LocalPlayers");
            if (list == 0 || m.I32(list + 8) < 1) return 0;
            return m.Ref(m.Ref(m.U64(m.U64(list)), "PlayerController"), "AcknowledgedPawn");
        }
        void NewPawn(ulong p)
        {
            asc = m.Ref(p, "UWEAbilitySystemComponent"); inv = m.Ref(p, "InventoryComponent");
            mech = m.Ref(p, "MechanicalSetComponent"); move = m.Ref(p, "MovementSetComponent");
            survivalSet = healthSet = movementSet = mechSet = 0;
            ulong list = m.Field(asc, "SpawnedAttributes");
            int n = list == 0 ? 0 : Math.Min(m.I32(list + 8), 64);
            for (int i = 0; i < n; i++)
            {
                ulong a = m.U64(m.U64(list) + 8 * (ulong)i);
                switch (a == 0 ? "" : m.ClassName(a))
                {
                    case "UWESurvivalAttributeSet": survivalSet = a; break;
                    case "UWEHealthAttributeSet": healthSet = a; break;
                    case "UWEMovementAttributeSet": movementSet = a; break;
                    case "UWEMechanicalAttributeSet": mechSet = a; break;
                }
            }
            if (inv == 0 || survivalSet == 0 || healthSet == 0 || movementSet == 0 || mechSet == 0) return;   // still being set up
            pawn = p;
            foreach (var o in new[] { Opt.Health, Opt.Food, Opt.Water, Opt.Oxygen, Opt.Radiation, Opt.Temperature, Opt.ToolEnergy, Opt.InstantScan, Opt.Inventory, Opt.Speed })
                on[(int)o] = false;
            if (link.TookOver) { link.TookOver = false; for (int i = 0; i < on.Length; i++) on[i] = true; }   // clear what a killed trainer left on
            Scan();
        }

        // ---------------------------------------------------------------- options
        bool Apply(Opt o, bool first)
        {
            bool again = first || pass % 50 == 0;        // tags are cheap to confirm every few seconds
            switch (o)
            {
                case Opt.Health: return Tag("Cheat.GodMode", 1, again) & Fill(healthSet, "Health", "MaxHealth");
                case Opt.Food: return Tag("Cheat.NoStarve", 1, again) & Fill(survivalSet, "Food", "MaxFood");
                case Opt.Water: return Tag("Cheat.NoDehydrate", 1, again) & Fill(survivalSet, "Water", "MaxWater");
                case Opt.Oxygen: return Tag("Cheat.NoSuffocate", 1, again) & Fill(survivalSet, "Oxygen", "MaxOxygen");
                case Opt.Radiation: return Tag("DamageImmunity.Radiation", 1, again) & Hold(healthSet, "Radiation", 0) & Hold(healthSet, "RadiationAbsorbed", 0);
                case Opt.Temperature: return Tag("DamageImmunity.Heat", 1, again) & Tag("DamageImmunity.Cold", 1, again) & Hold(healthSet, "InternalTemperature", 20);
                case Opt.ToolEnergy: return Tag("Cheat.UnlimitedBattery", 1, again);
                case Opt.FacilityPower: return Flag("PowerConfigSettings", "bEnableUnlimitedPower", 1);
                case Opt.FreeCraft: return Flag("CraftingSettings", "bEnableNoCost", 1);
                case Opt.Databank: return Flag("StorySettings", "bUnlockAllDatabankEntries", 1);
                case Opt.InstantCraft: return !again || Hurry(crafts);
                case Opt.InstantBuild: return !again || Hurry(builds);
                case Opt.InstantScan:
                    if (Val(mechSet, "ScanSpeedScalar") == ScanFast) return true;
                    return Call(mech, "UWEMechanicalSetComponent.SetScanSpeedScalar", F(ScanFast));
                case Opt.Inventory:
                    {
                        int max = m.I32(m.Field(inv, "MaxItems"));
                        if (max == Slots) return true;
                        m.Write(link.Notes + 0x18, BitConverter.GetBytes(max));      // the game's own size, for later
                        return Call(inv, "UWEInventoryComponent.SetMaxItems", BitConverter.GetBytes(Slots));
                    }
                case Opt.Blueprints:
                    if (HasGlobalTag("Cheat.UnlockRecipes")) return true;
                    return tags.ContainsKey("Cheat.UnlockRecipes") && Call(state, "UWEGameStateBase.AddGlobalTag", TagArg("Cheat.UnlockRecipes"));
                case Opt.FreezeTime:
                    if (!first && frozenHour == Hour) return true;
                    frozenHour = Hour;
                    return Call(clock, "UWETimeOfDayComponent.FreezeTime", new byte[] { 0 }) &
                           Call(clock, "UWETimeOfDayComponent.SetTimeOfDay", F(frozenHour / 24f)) &
                           Call(clock, "UWETimeOfDayComponent.FreezeTime", new byte[] { 1 });
                case Opt.Speed: return Speed(SpeedFactor, false);
            }
            return false;
        }
        bool Release(Opt o)
        {
            switch (o)
            {
                case Opt.Health: return Tag("Cheat.GodMode", 0, true);
                case Opt.Food: return Tag("Cheat.NoStarve", 0, true);
                case Opt.Water: return Tag("Cheat.NoDehydrate", 0, true);
                case Opt.Oxygen: return Tag("Cheat.NoSuffocate", 0, true);
                case Opt.Radiation: return Tag("DamageImmunity.Radiation", 0, true);
                case Opt.Temperature: return Tag("DamageImmunity.Heat", 0, true) & Tag("DamageImmunity.Cold", 0, true);
                case Opt.ToolEnergy: return Tag("Cheat.UnlimitedBattery", 0, true);
                case Opt.FacilityPower: return Flag("PowerConfigSettings", "bEnableUnlimitedPower", 0);
                case Opt.FreeCraft: return Flag("CraftingSettings", "bEnableNoCost", 0);
                case Opt.Databank: return Flag("StorySettings", "bUnlockAllDatabankEntries", 0);
                case Opt.InstantCraft: Unhurry(crafts); return true;
                case Opt.InstantBuild: Unhurry(builds); return true;
                case Opt.InstantScan: return Call(mech, "UWEMechanicalSetComponent.SetScanSpeedScalar", F(1));
                case Opt.Inventory:
                    {
                        int own = m.I32(link.Notes + 0x18);
                        var r = Run("UWEInventoryComponent.NumItems", inv);
                        if (own <= 0) return true;
                        if (r == null) return false;
                        int have = BitConverter.ToInt32(r, 0);
                        if (have > own)
                        {
                            Want[(int)o] = true;
                            Say("You carry " + have + " items and your normal size is " + own + ". Store " + (have - own) + " first, then switch this off.");
                            return false;
                        }
                        return Call(inv, "UWEInventoryComponent.SetMaxItems", BitConverter.GetBytes(own));
                    }
                case Opt.Blueprints: return !HasGlobalTag("Cheat.UnlockRecipes") || Call(state, "UWEGameStateBase.RemoveGlobalTag", TagArg("Cheat.UnlockRecipes"));
                case Opt.FreezeTime: return Call(clock, "UWETimeOfDayComponent.FreezeTime", new byte[] { 0 });
                case Opt.Speed: return Speed(1, true);
            }
            return true;
        }
        void ReleaseAll()
        {
            if (pawn != 0 && m.IsLive(pawn) && m.IsLive(state))
                foreach (Opt o in Enum.GetValues(typeof(Opt))) if (on[(int)o]) { Release(o); on[(int)o] = false; }
            RestoreJournal();
        }

        // ---------------------------------------------------------------- building blocks
        static byte[] F(float v) { return BitConverter.GetBytes(v); }
        byte[] TagArg(string t) { return BitConverter.GetBytes((ulong)tags[t]); }
        byte[] Run(string f, ulong obj, params byte[][] a) { ulong fn; return funcs.TryGetValue(f, out fn) ? link.Call(obj, fn, a) : null; }
        bool Call(ulong obj, string f, params byte[][] a) { return Run(f, obj, a) != null; }

        bool Tag(string t, int count, bool now)
        {
            if (!now) return true;
            return tags.ContainsKey(t) && Call(asc, "UWEAbilitySystemComponent.BP_SetLooseGameplayTagCount", TagArg(t), BitConverter.GetBytes(count));
        }
        // The clock keeps the moment it was frozen, or -1 while it runs.
        bool Frozen()
        {
            ulong f = m.Field(clock, "WorldTimeAtTimeFrozen");
            return f != 0 && BitConverter.Int64BitsToDouble((long)m.U64(f)) >= 0;
        }
        bool HasGlobalTag(string t)
        {
            ulong c = m.Field(state, "GlobalGameplayTags"); int n = c == 0 ? 0 : Math.Min(m.I32(c + 8), 512); uint id;
            if (!tags.TryGetValue(t, out id)) return false;
            for (int i = 0; i < n; i++) if (m.U64(m.U64(c) + 8 * (ulong)i) == id) return true;
            return false;
        }
        // Attributes hold a base value (+8) and a current value (+12).
        float Val(ulong set, string a) { ulong f = m.Field(set, a); return f == 0 ? 0 : m.F32(f + 12); }
        bool Hold(ulong set, string a, float v)
        {
            ulong f = m.Field(set, a); if (f == 0) return false;
            return m.F32(f + 12) == v || (m.WriteF(f + 8, v) & m.WriteF(f + 12, v));
        }
        bool Fill(ulong set, string a, string max)
        {
            float top = Val(set, max);
            return top > 0 && (Val(set, a) >= top || Hold(set, a, top));
        }
        // GameSettings is a block of small groups; find group and field by name.
        bool Flag(string group, string field, byte v)
        {
            int g = StructOffset("UWEGameConfigSettings", group), f = StructOffset("UWE" + group, field);
            if (config == 0 || g < 0 || f < 0) return false;
            ulong a = config + (ulong)(g + f); int now = m.U8(a);
            if (now != 0 && now != 1) return false;
            return now == v || m.Write(a, new[] { v });
        }
        readonly Dictionary<string, ulong> structs = new Dictionary<string, ulong>();
        int StructOffset(string type, string field)
        {
            ulong t;
            if (!structs.TryGetValue(type, out t) || !m.IsLive(t))
            {
                t = 0;
                foreach (ulong o in m.Objects()) if (m.ObjName(o) == type && m.ClassName(o) == "ScriptStruct") { t = o; break; }
                structs[type] = t;
            }
            int v; return t != 0 && m.Layout(t).TryGetValue(field, out v) ? v : -1;
        }

        bool Speed(float factor, bool restore)
        {
            ulong w = m.Field(movementSet, "MaxWalkSpeed"), s = m.Field(movementSet, "MaxSwimSpeed");
            if (w == 0 || s == 0) return false;
            ulong n = link.Notes;
            if (m.U64(n + 0x10) != movementSet)
            {
                m.Write(n + 8, F(m.F32(w + 8))); m.Write(n + 12, F(m.F32(s + 8)));
                m.Write(n + 0x10, BitConverter.GetBytes(movementSet));
            }
            float walk = m.F32(n + 8), swim = m.F32(n + 12);
            if (restore)
            {
                bool ok = Call(move, "UWEMovementSetComponent.SetBaseWalkSpeed", F(walk)) & Call(move, "UWEMovementSetComponent.SetBaseSwimSpeed", F(swim));
                if (ok) m.Write(n + 0x10, new byte[8]);
                return ok;
            }
            return Scale(w, walk, factor, "UWEMovementSetComponent.SetBaseWalkSpeed") & Scale(s, swim, factor, "UWEMovementSetComponent.SetBaseSwimSpeed");
        }
        // Fins and similar add a fixed bonus on top of the base; aim for factor x (base + bonus).
        bool Scale(ulong attr, float own, float factor, string setter)
        {
            float b = m.F32(attr + 8), bonus = Math.Max(-own, Math.Min(own, m.F32(attr + 12) - b));
            float target = Math.Max(1, factor * (own + bonus) - bonus);
            return Math.Abs(b - target) < 0.5f || Call(move, setter, F(target));
        }

        // Recipe times are shared data in memory, never saved. Originals go into a journal inside the
        // game process, so even a trainer that was killed can put them back next time.
        bool Hurry(List<ulong> list)
        {
            int n = m.I32(link.Journal);
            var known = new HashSet<ulong>(JournalEntries().Select(e => e.Item1));
            foreach (ulong r in list)
            {
                ulong f = m.Field(r, "CraftingTime"); if (f == 0) return false;
                float t = m.F32(f);
                if (t <= Fast || known.Contains(r)) continue;
                if (n >= Link.JournalMax) break;
                ulong e = link.Journal + 16 + (ulong)n * 16;
                m.Write(e, BitConverter.GetBytes(r)); m.WriteF(e + 8, t);
                m.Write(link.Journal, BitConverter.GetBytes(++n));
                m.WriteF(f, Fast);
            }
            return list.Count > 0;
        }
        List<Tuple<ulong, float>> JournalEntries()
        {
            var l = new List<Tuple<ulong, float>>(); int n = Math.Min(Link.JournalMax, Math.Max(0, m.I32(link.Journal)));
            var b = n == 0 ? null : m.Read(link.Journal + 16, n * 16);
            for (int i = 0; b != null && i < n; i++) l.Add(Tuple.Create(BitConverter.ToUInt64(b, i * 16), BitConverter.ToSingle(b, i * 16 + 8)));
            return l;
        }
        void Unhurry(List<ulong> only)
        {
            var keep = new List<Tuple<ulong, float>>(); var set = only == null ? null : new HashSet<ulong>(only);
            foreach (var e in JournalEntries())
            {
                if (set != null && !set.Contains(e.Item1) && m.IsLive(e.Item1)) { keep.Add(e); continue; }
                if (m.IsLive(e.Item1) && m.ClassName(e.Item1) == "UWECraftingRecipe") m.WriteF(m.Field(e.Item1, "CraftingTime"), e.Item2);
            }
            for (int i = 0; i < keep.Count; i++) { ulong a = link.Journal + 16 + (ulong)i * 16; m.Write(a, BitConverter.GetBytes(keep[i].Item1)); m.WriteF(a + 8, keep[i].Item2); }
            m.Write(link.Journal, BitConverter.GetBytes(keep.Count));
        }
        void RestoreJournal() { Unhurry(null); }
    }
}
