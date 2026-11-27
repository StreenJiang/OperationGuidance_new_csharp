using System.Collections;

namespace OperationGuidance_new.Utils {
    /// <summary>
    /// 线程安全、保持插入顺序的字符串集合。
    /// 枚举返回快照，避免“枚举中修改集合”异常。
    /// </summary>
    public sealed class ThreadSafeStringList : IEnumerable<string> {
        private readonly List<string> _items = new();
        private readonly object _lock = new();

        public int Count {
            get { lock (_lock) return _items.Count; }
        }

        public bool Contains(string? item) {
            if (string.IsNullOrEmpty(item)) return false;
            lock (_lock) return _items.Contains(item);
        }

        public void Add(string? item) {
            if (string.IsNullOrEmpty(item)) return;
            lock (_lock) {
                if (!_items.Contains(item)) {
                    _items.Add(item);
                }
            }
        }

        public void Remove(string? item) {
            if (string.IsNullOrEmpty(item)) return;
            lock (_lock) _items.Remove(item);
        }

        public void Clear() {
            lock (_lock) _items.Clear();
        }

        public IEnumerator<string> GetEnumerator() {
            List<string> snapshot;
            lock (_lock) {
                snapshot = new List<string>(_items);
            }
            return snapshot.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
