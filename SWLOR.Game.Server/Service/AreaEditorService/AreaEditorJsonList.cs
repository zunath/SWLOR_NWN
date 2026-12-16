using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A JSON array written as text, one entry at a time. It is the value of a bind that a drawing item
    /// reads entry by entry.
    /// </summary>
    public sealed class AreaEditorJsonList
    {
        private readonly StringBuilder _json = new StringBuilder("[");

        /// <summary>The number of entries.</summary>
        public int Count { get; private set; }

        /// <summary>Adds an entry that is already JSON.</summary>
        public void Add(string json)
        {
            if (Count > 0)
                _json.Append(',');

            _json.Append(json);
            Count++;
        }

        /// <summary>The array as JSON text.</summary>
        public override string ToString()
        {
            return _json + "]";
        }
    }
}
