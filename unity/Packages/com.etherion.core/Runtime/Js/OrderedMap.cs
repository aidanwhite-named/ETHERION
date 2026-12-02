using System.Collections;
using System.Collections.Generic;

namespace Etherion.Core.Js
{
    // OrderedMap을 형을 모르고 볼 때(canon · 복사 시험). 열쇠 · 값을 삽입 차례로.
    public interface IOrderedMap
    {
        int Count { get; }
        IEnumerable<KeyValuePair<object, object>> BoxedEntries();
    }

    // 삽입 순서를 지키는 사전. 지운 뒤 다시 넣으면 맨 뒤(JS 객체와 같음). 덮어쓰기는 자리 그대로.
    public sealed class OrderedMap<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>, IOrderedMap
    {
        readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> _index = new Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>>();
        readonly LinkedList<KeyValuePair<TKey, TValue>> _list = new LinkedList<KeyValuePair<TKey, TValue>>();

        public int Count { get { return _index.Count; } }

        public TValue this[TKey key]
        {
            get { return _index[key].Value.Value; }
            set
            {
                LinkedListNode<KeyValuePair<TKey, TValue>> node;
                if (_index.TryGetValue(key, out node)) node.Value = new KeyValuePair<TKey, TValue>(key, value);
                else _index[key] = _list.AddLast(new KeyValuePair<TKey, TValue>(key, value));
            }
        }

        public bool ContainsKey(TKey key) { return _index.ContainsKey(key); }

        public bool TryGetValue(TKey key, out TValue value)
        {
            LinkedListNode<KeyValuePair<TKey, TValue>> node;
            if (_index.TryGetValue(key, out node)) { value = node.Value.Value; return true; }
            value = default(TValue);
            return false;
        }

        public bool Remove(TKey key)
        {
            LinkedListNode<KeyValuePair<TKey, TValue>> node;
            if (!_index.TryGetValue(key, out node)) return false;
            _list.Remove(node);
            _index.Remove(key);
            return true;
        }

        public void Clear() { _index.Clear(); _list.Clear(); }

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { return _list.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }

        IEnumerable<KeyValuePair<object, object>> IOrderedMap.BoxedEntries()
        {
            foreach (var kv in _list) yield return new KeyValuePair<object, object>(kv.Key, kv.Value);
        }
    }
}
