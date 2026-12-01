using System.ComponentModel;

namespace Rider2Q3.Mac
{
    // Grid rows. Plain editable view models; MainWindow converts them to/from the core InputRow/OutputRow.

    public class InRow
    {
        public int Ch { get; set; }
        public string Name { get; set; }
        public string Mic { get; set; }
        public string Notes { get; set; }
        public string Role { get; set; }
        public double Gain { get; set; }
        public bool Phantom { get; set; }
        public double Hpf { get; set; }
        public string Eq { get; set; }
        public string Check { get; set; }
    }

    public class OutRow
    {
        public int Aux { get; set; }
        public string Name { get; set; }
        public string Outs { get; set; }
        public string Kind { get; set; }
    }

    /// <summary>One input's sends; columns bind to the indexer ("[0]", "[1]"…).</summary>
    public class MixRow : INotifyPropertyChanged
    {
        readonly string[] _cells;
        public MixRow(int ch, string name, string[] cells) { Ch = ch; Name = name; _cells = cells; }
        public int Ch { get; private set; }
        public string Name { get; private set; }
        public int Count { get { return _cells.Length; } }

        public string this[int i]
        {
            get { return i >= 0 && i < _cells.Length ? _cells[i] : ""; }
            set
            {
                if (i < 0 || i >= _cells.Length || _cells[i] == value) return;
                _cells[i] = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Item[]"));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public class PatchRow
    {
        public string Signal { get; set; }
        public int Rack { get; set; }
        public int Socket { get; set; }
        public string Note { get; set; }
    }
}
