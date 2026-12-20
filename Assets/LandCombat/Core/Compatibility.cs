using Newtonsoft.Json;
namespace System.Runtime.CompilerServices { internal static class IsExternalInit {} }
namespace LandCombat.Core
{
    public static class DocumentStore
    {
        public static string Serialize<T>(T value) => JsonConvert.SerializeObject(value);
        public static T Clone<T>(T value) => Read<T>(Serialize(value));
        public static T Read<T>(string json) => JsonConvert.DeserializeObject<T>(json, new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace }) ?? throw new InvalidDataException();
        public static bool IsFileName(string s) => !string.IsNullOrWhiteSpace(s) && s == Path.GetFileName(s) && !s.Contains("..");
    }
    internal static class Compatibility
    {
        internal static IOrderedEnumerable<T> Order<T>(this IEnumerable<T> items, IComparer<T>? comparer = null) => items.OrderBy(item => item, comparer);
    }
    internal sealed class PriorityQueue<T,P>
    {
        readonly List<(T Item,P Priority)> heap = new();
        readonly IComparer<P> order = Comparer<P>.Default;
        public void Enqueue(T item, P priority)
        {
            int i = heap.Count;
            heap.Add((item,priority));
            while (i > 0)
            {
                int parent = (i-1)/4;
                if (order.Compare(priority,heap[parent].Priority) >= 0) break;
                heap[i] = heap[parent]; i = parent;
            }
            heap[i] = (item,priority);
        }
        public bool TryDequeue(out T item,out P priority)
        {
            if (heap.Count == 0) { item = default!; priority = default!; return false; }
            (item,priority) = heap[0];
            var last = heap[heap.Count-1];
            heap.RemoveAt(heap.Count-1);
            if (heap.Count == 0) return true;
            int i = 0;
            while (4*i+1 < heap.Count)
            {
                int first = 4*i+1, best = first;
                for (int child = first+1; child < Math.Min(heap.Count,first+4); child++)
                    if (order.Compare(heap[child].Priority,heap[best].Priority)<0) best = child;
                if (order.Compare(last.Priority,heap[best].Priority)<=0) break;
                heap[i] = heap[best]; i = best;
            }
            heap[i] = last;
            return true;
        }
    }
}