using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Rider2Q3
{
    /// <summary>A rack model: how many card slots it has and its input / output budget (an SD-Rack serves 56 in / 56 out whatever the cards add up to).</summary>
    public class RackModel
    {
        public string Name;
        public int Slots, MaxIn, MaxOut;
        /// <summary>Card slots per side: the first InSlots take input cards, the next OutSlots output cards (SD-Rack: 7 + 7). 0 = any card in any slot.</summary>
        public int InSlots, OutSlots;

        public bool Split { get { return InSlots > 0 && OutSlots > 0; } }

        /// <summary>1 = input slot, 2 = output slot, 0 = any card.</summary>
        public int Side(int slot)
        {
            if (!Split) return 0;
            return slot < InSlots ? 1 : slot < InSlots + OutSlots ? 2 : 0;
        }

        /// <summary>Whether a card can sit in a slot of this side (an I/O card fits both and serves only that side there).</summary>
        public static bool Fits(CardType c, int side)
        {
            return c == null || side == 0 || (side == 1 ? c.Ins > 0 : c.Outs > 0);
        }
    }

    /// <summary>An I/O card: what it adds on the input and output side. Kinds are Quantum3's socket names ("Mic", "Line out", "AES i/o", ...).</summary>
    public class CardType
    {
        public string Name;
        public string InKind = "", OutKind = "";
        public int Ins, Outs;
    }

    /// <summary>A stagebox the user built: a model and the card in each slot (null = empty slot).</summary>
    public class BuiltRack
    {
        public string Name = "";
        public string Model = "";
        public List<string> Cards = new List<string>();
    }

    /// <summary>The sockets a built rack gives, in slot order and cut at the model's budget.</summary>
    public class RackIo
    {
        public List<string> In = new List<string>(), Out = new List<string>();   // one kind per socket ("Mic", "Mic", ...)
        public int InWanted, OutWanted;                                           // before the budget cut
        public int InCount { get { return In.Count; } }
        public int OutCount { get { return Out.Count; } }

        /// <summary>"in:Mic" -> 32, "out:Line out" -> 16 ...</summary>
        public Dictionary<string, int> Counts()
        {
            var d = new Dictionary<string, int>();
            foreach (var k in In) { int c; d.TryGetValue("in:" + k, out c); d["in:" + k] = c + 1; }
            foreach (var k in Out) { int c; d.TryGetValue("out:" + k, out c); d["out:" + k] = c + 1; }
            return d;
        }
    }

    /// <summary>rackmodels.txt, cards.txt and racks.txt in the config folder.</summary>
    public class RackLibrary
    {
        public List<RackModel> Models = new List<RackModel>();
        public List<CardType> Cards = new List<CardType>();
        public List<BuiltRack> Racks = new List<BuiltRack>();
        public string Dir;

        const string ModelsFile = "rackmodels.txt", CardsFile = "cards.txt", RacksFile = "racks.txt";

        static readonly string[] DefaultModels =
        {
            "# RACK MODELS  -  name | card slots | input budget | output budget | input card slots | output card slots",
            "# The budget is what the rack serves to the console, whatever the cards add up to.",
            "# Input / output card slots: the first slots take input cards, the next ones output cards. Leave them out (or 0) when any card fits any slot.",
            "SD-Rack       | 14 | 56 | 56 | 7 | 7",
            "SD-MiNi Rack  | 6  | 32 | 16",
            "D2-Rack       | 8  | 48 | 16",
        };

        static readonly string[] DefaultCards =
        {
            "# I/O CARDS  -  name | input socket name | inputs | output socket name | outputs",
            "# Socket names are the ones Quantum3 shows (\"1:Mic 5\" -> Mic). Use - for a side the card does not have.",
            "Mic / line in     | Mic      | 8 | -        | 0",
            "Line in           | Line in  | 8 | -        | 0",
            "Line out          | -        | 0 | Line out | 8",
            "AES out           | -        | 0 | AES out  | 8",
            "AES in / out      | AES i/o  | 8 | AES i/o  | 8",
            "Aviom out         | -        | 0 | Aviom    | 8",
        };

        public static RackLibrary Load(string dir)
        {
            var lib = new RackLibrary { Dir = dir };
            foreach (var f in Lines(dir, ModelsFile, DefaultModels))
                if (f.Length >= 4)
                {
                    // hand-edited numbers are bounded: a typo like 2000000000 slots ran the app out of memory while loading
                    int slots = Bound(f[1], MaxSlots);
                    lib.Models.Add(new RackModel { Name = f[0], Slots = slots, MaxIn = Bound(f[2], MaxBudget), MaxOut = Bound(f[3], MaxBudget),
                        InSlots = f.Length > 4 ? Bound(f[4], slots) : 0, OutSlots = f.Length > 5 ? Bound(f[5], slots) : 0 });
                }
            foreach (var f in Lines(dir, CardsFile, DefaultCards))
                if (f.Length >= 5) lib.Cards.Add(new CardType { Name = f[0], InKind = f[1] == "-" ? "" : f[1], Ins = Bound(f[2], MaxCard), OutKind = f[3] == "-" ? "" : f[3], Outs = Bound(f[4], MaxCard) });
            foreach (var f in Lines(dir, RacksFile, null))
                if (f.Length >= 2)
                    lib.Racks.Add(new BuiltRack { Name = f[0], Model = f[1], Cards = (f.Length > 2 ? f[2] : "").Split(';').Select(c => c.Trim()).Select(c => c.Length == 0 || c == "-" ? null : c).ToList() });
            bool moved = false;
            foreach (var r in lib.Racks) moved |= lib.Arrange(r);
            if (moved) { try { lib.SaveRacks(); } catch { } }
            return lib;
        }

        /// <summary>On a model with input and output card slots, moves input cards to the input slots and output cards to the output slots,
        /// keeping their order. Returns true when anything moved. A card with no free slot on its side is dropped (it was over the budget anyway).</summary>
        public bool Arrange(BuiltRack r)
        {
            var m = Model(r.Model);
            if (m == null || !m.Split) return false;
            bool ok = r.Cards.Count == m.Slots;
            for (int i = 0; i < r.Cards.Count && ok; i++) ok = RackModel.Fits(Card(r.Cards[i]), m.Side(i));
            if (ok) return false;
            var ins = new List<string>();
            var outs = new List<string>();
            foreach (var c in r.Cards.Where(c => Card(c) != null))
            {
                var t = Card(c);
                if (t.Ins > 0 && (t.Outs == 0 || ins.Count < m.InSlots)) ins.Add(c); else outs.Add(c);
            }
            var res = new List<string>();
            for (int i = 0; i < m.InSlots; i++) res.Add(i < ins.Count ? ins[i] : null);
            for (int i = 0; i < m.OutSlots; i++) res.Add(i < outs.Count ? outs[i] : null);
            while (res.Count < m.Slots) res.Add(null);
            r.Cards = res;
            return true;
        }

        /// <summary>Writes racks.txt (models and cards files are the user's to edit).</summary>
        public void SaveRacks()
        {
            var lines = new List<string> { "# STAGEBOXES built in List2DiGiCo  -  name | model | card per slot (; separated, - = empty)" };
            lines.AddRange(Racks.Select(r => string.Join(" | ", Clean(r.Name), Clean(r.Model), string.Join("; ", r.Cards.Select(c => c == null ? "-" : Clean(c))))));
            File.WriteAllLines(Path.Combine(Dir, RacksFile), lines);
        }

        public RackModel Model(string name) { return Models.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)); }
        public CardType Card(string name) { return name == null ? null : Cards.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)); }
        public BuiltRack Rack(string name) { return Racks.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)); }

        /// <summary>The sockets a built rack gives: cards fill in slot order until the model's budget is used up.
        /// On a model with input / output card slots, an input slot serves only inputs and an output slot only outputs; a card on the wrong side gives nothing.</summary>
        public RackIo Io(BuiltRack r)
        {
            var io = new RackIo();
            var m = Model(r.Model);
            int maxIn = m != null ? m.MaxIn : int.MaxValue, maxOut = m != null ? m.MaxOut : int.MaxValue;
            for (int s = 0; s < r.Cards.Count; s++)
            {
                var c = Card(r.Cards[s]);
                int side = m != null ? m.Side(s) : 0;
                if (c == null || !RackModel.Fits(c, side)) continue;
                int ins = side == 2 ? 0 : c.Ins, outs = side == 1 ? 0 : c.Outs;
                io.InWanted += ins; io.OutWanted += outs;
                for (int i = 0; i < ins && io.In.Count < maxIn; i++) io.In.Add(c.InKind);
                for (int i = 0; i < outs && io.Out.Count < maxOut; i++) io.Out.Add(c.OutKind);
            }
            return io;
        }

        static string Clean(string s) { return (s ?? "").Replace("|", "/").Replace(";", ",").Trim(); }

        static int Int(string s) { int v; return int.TryParse((s ?? "").Trim(), out v) ? v : 0; }

        const int MaxSlots = 64, MaxBudget = 512, MaxCard = 128;
        static int Bound(string s, int max) { return Math.Max(0, Math.Min(max, Int(s))); }

        /// <summary>Rule lines split at '|'; a missing defaults file is written first so the user can edit it.</summary>
        static IEnumerable<string[]> Lines(string dir, string file, string[] defaults)
        {
            var path = Path.Combine(dir, file);
            if (!File.Exists(path) && defaults != null)
            {
                try { File.WriteAllLines(path, defaults); } catch { }
            }
            var src = File.Exists(path) ? File.ReadAllLines(path) : (defaults ?? new string[0]);
            foreach (var raw in src)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                yield return line.Split('|').Select(x => x.Trim()).ToArray();
            }
        }
    }
}
