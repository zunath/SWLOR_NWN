using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.DBService
{
    /// <summary>
    /// The JSON last stored for one record and the read-only views built from it.
    /// </summary>
    internal sealed class SavedRecord
    {
        private Dictionary<Type, object> _views;

        public string Json { get; }

        public SavedRecord(string json)
        {
            Json = json;
        }

        public bool TryGetView<TView>(out TView view)
            where TView : class
        {
            view = _views != null && _views.TryGetValue(typeof(TView), out var kept) ? (TView)kept : null;
            return view != null;
        }

        public void KeepView<TView>(TView view)
            where TView : class
        {
            _views ??= new Dictionary<Type, object>();
            _views[typeof(TView)] = view;
        }
    }
}
