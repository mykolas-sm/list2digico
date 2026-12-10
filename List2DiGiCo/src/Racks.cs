using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace List2DiGiCo
{
    /// <summary>A rack model: how many card slots it has and its input / output budget (an SD-Rack serves 56 in / 56 out whatever the cards add up to).</summary>
    public class RackModel
    {
        public string Name;
        public int Slots, MaxIn, MaxOut;
        /// <summary>Card slots per side: the first InSlots take input cards, the next OutSlots output cards (SD-Rack: 7 + 7). 0 = any card in any slot.</summary>
        public int InSlots, OutSlots;

        /// <summary>Built-in I/O drawn as locked cards, slot by slot (D-Rack: 4 x 8 mic + 8 line out); null = a slot the user fills.</summary>
        public List<string> Fixed = new List<string>();

        public bool Split { get { return InSlots > 0 && OutSlots > 0; } }

        /// <summary>The built-in card in a slot, or null when the slot takes any card.</summary>
        public string FixedCard(int slot) { return slot >= 0 && slot < Fixed.Count ? Fixed[slot] : null; }
        public bool Locked(int slot) { return FixedCard(slot) != null; }
        public bool HasFixed { get { return Fixed.Any(f => f != null); } }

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
            "# RACK MODELS  -  name | card slots | input budget | output budget | input card slots | output card slots | built-in cards",
            "# The budget is what the rack serves to the console, whatever the cards add up to.",
            "# Input / output card slots: the first slots take input cards, the next ones output cards. Leave them out (or 0) when any card fits any slot.",
            "# Built-in cards: the rack's fixed I/O, one card name per slot (; separated, - = a slot you fill). Those slots are locked in the editor.",
            "# Specs from DiGiCo's data sheets (digico.biz/racks). Mic / line in = 8 sockets per slot, so fixed I/O is drawn in banks of 8.",
            "SD-Rack       | 14 | 56 | 56 | 7 | 7",
            "SD-MiNi Rack  | 4  | 32 | 32",
            "SD-Nano Rack  | 2  | 16 | 16",
            "D-Rack        | 6  | 32 | 16 | 4 | 2 | Mic / line in; Mic / line in; Mic / line in; Mic / line in; Line out; -",
            "D2-Rack       | 10 | 48 | 32 | 6 | 4 | Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Line out; Line out; -; -",
            "MQ-Rack       | 9  | 48 | 24 | 6 | 3 | Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Line out; Line out; Line out",
            "DQ-Rack       | 9  | 48 | 24 | 6 | 3 | Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Mic / line in; Line out; Line out; Line out",
        };

        static readonly string[] DefaultCards =
        {
            "# I/O CARDS  -  name | input socket name | inputs | output socket name | outputs",
            "# Socket names are the ones Quantum3 shows (\"1:Mic 5\" -> Mic). Use - for a side the card does not have.",
            "# Only socket names Quantum3 has a card code for work here: Mic, Line in, Line out, AES i/o, AES out, Aviom.",
            "# (Dante, ADAT, HD-SDI and AES-42 cards are left out: their Quantum3 card codes are not known yet.)",
            "Mic / line in     | Mic      | 8 | -        | 0",
            "32-bit mic pre    | Mic      | 8 | -        | 0",
            "Line in           | Line in  | 8 | -        | 0",
            "AES in            | AES i/o  | 8 | -        | 0",
            "AES in / out      | AES i/o  | 8 | AES i/o  | 8",
            "Line out          | -        | 0 | Line out | 8",
            "32-bit DAC out    | -        | 0 | Line out | 8",
            "AES out           | -        | 0 | AES out  | 8",
            "Aviom out         | -        | 0 | Aviom    | 8",
        };

        public static RackLibrary Load(string dir)
        {
            var lib = new RackLibrary { Dir = dir };
            foreach (var f in Lines(dir, ModelsFile, DefaultModels))
                if (f.Length >= 4)
                {
                    // hand-edited numbers are bounded: a typo like 2000000000 slots ran the app out of memory while loading
                    int slots = Bound(f[1], MaxSlots), inSlots = f.Length > 4 ? Bound(f[4], slots) : 0;
                    lib.Models.Add(new RackModel { Name = f[0], Slots = slots, MaxIn = Bound(f[2], MaxBudget), MaxOut = Bound(f[3], MaxBudget),
                        InSlots = inSlots, OutSlots = f.Length > 5 ? Bound(f[5], slots - inSlots) : 0,   // the two sides never add up past the slot count
                        Fixed = f.Length > 6 ? SlotList(f[6]).Take(slots).ToList() : new List<string>() });
                }
            foreach (var f in Lines(dir, CardsFile, DefaultCards))
                if (f.Length >= 5) lib.Cards.Add(new CardType { Name = f[0], InKind = f[1] == "-" ? "" : f[1], Ins = Bound(f[2], MaxCard), OutKind = f[3] == "-" ? "" : f[3], Outs = Bound(f[4], MaxCard) });
            foreach (var f in Lines(dir, RacksFile, null))
                if (f.Length >= 2)
                    lib.Racks.Add(new BuiltRack { Name = f[0], Model = f[1], Cards = SlotList(f.Length > 2 ? f[2] : "") });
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
            if (m == null) return false;
            if (m.HasFixed) return Lock(r, m);
            if (!m.Split) return false;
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

        /// <summary>A model with built-in I/O: exactly its slot count, the built-in cards in their slots, and a free slot keeps its card only when the card fits that side.</summary>
        bool Lock(BuiltRack r, RackModel m)
        {
            var res = new List<string>();
            for (int i = 0; i < m.Slots; i++)
            {
                var f = m.FixedCard(i);
                var c = i < r.Cards.Count ? r.Cards[i] : null;
                res.Add(f ?? (c != null && Card(c) != null && RackModel.Fits(Card(c), m.Side(i)) ? c : null));
            }
            if (res.SequenceEqual(r.Cards)) return false;
            r.Cards = res;
            return true;
        }

        static List<string> SlotList(string s)
        {
            return (s ?? "").Split(';').Select(c => c.Trim()).Select(c => c.Length == 0 || c == "-" ? null : c).ToList();
        }

        /// <summary>Writes racks.txt (models and cards files are the user's to edit).</summary>
        public void SaveRacks()
        {
            var lines = new List<string> { "# STAGEBOXES built in List2DiGiCo  -  name | model | card per slot (; separated, - = empty)" };
            lines.AddRange(Racks.Select(r => string.Join(" | ", Clean(r.Name), Clean(r.Model), string.Join("; ", r.Cards.Select(c => c == null ? "-" : Clean(c))))));
            TableReader.WriteLinesSafe(Path.Combine(Dir, RacksFile), lines);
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
            int slots = m != null ? Math.Max(r.Cards.Count, m.Fixed.Count) : r.Cards.Count;
            for (int s = 0; s < slots; s++)
            {
                var c = Card((m != null ? m.FixedCard(s) : null) ?? (s < r.Cards.Count ? r.Cards[s] : null));
                int side = m != null ? m.Side(s) : 0;
                if (c == null || !RackModel.Fits(c, side)) continue;
                int ins = side == 2 ? 0 : c.Ins, outs = side == 1 ? 0 : c.Outs;
                io.InWanted += ins; io.OutWanted += outs;
                for (int i = 0; i < ins && io.In.Count < maxIn; i++) io.In.Add(c.InKind);
                for (int i = 0; i < outs && io.Out.Count < maxOut; i++) io.Out.Add(c.OutKind);
            }
            return io;
        }

        /// <summary>The socket kinds a built rack gives the console, one per socket object in order. A model whose slots take any card
        /// (SD-MiNi, SD-Nano) keeps each card at its own slot: slot n is sockets 8(n-1)+1..8n on each side, null where that slot has nothing
        /// for the side (as Quantum3 stores it, checked 2026-12-03). Models with input / output slots list their cards in order (SD-Rack).</summary>
        public RackIo Placed(BuiltRack r)
        {
            var io = Io(r);
            var m = Model(r.Model);
            if (m == null || m.Split || m.HasFixed) return io;
            var placed = new RackIo { InWanted = io.InWanted, OutWanted = io.OutWanted };
            int inLeft = io.InCount, outLeft = io.OutCount;
            for (int s = 0; s < m.Slots; s++)
            {
                var c = Card(s < r.Cards.Count ? r.Cards[s] : null);
                foreach (var side in new[] { false, true })
                {
                    var list = side ? placed.Out : placed.In;
                    int n = c == null ? 0 : Math.Min(side ? c.Outs : c.Ins, side ? outLeft : inLeft);
                    for (int i = 0; i < n; i++) list.Add(side ? c.OutKind : c.InKind);
                    if (side) outLeft -= n; else inLeft -= n;
                    while (list.Count % 8 != 0 || list.Count < 8 * (s + 1)) list.Add(null);
                }
            }
            return placed;
        }

        static string Clean(string s) { return (s ?? "").Replace("|", "/").Replace(";", ",").Trim(); }

        static int Int(string s) { int v; return int.TryParse((s ?? "").Trim(), out v) ? v : 0; }

        const int MaxSlots = 64, MaxBudget = 512, MaxCard = 8;   // every DiGiCo stagebox card is 8 channels; a slot is 8 sockets per side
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
