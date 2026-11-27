using OperationGuidance_new.Utils;
using Xunit;

namespace OperationGuidance_new.Tests.Utils {
    public class ThreadSafeStringListTests {
        [Fact]
        public void ConcurrentAddRemove_DoesNotThrow_AndSnapshotIsStable() {
            ThreadSafeStringList list = new();

            Parallel.For(0, 2000, i => {
                list.Add("m" + (i % 10));
                if (i % 3 == 0) list.Remove("m" + (i % 10));
                if (i % 50 == 0) _ = list.ToList();
            });

            Assert.InRange(list.Count, 0, 10);
        }

        [Fact]
        public void Enumeration_PreservesInsertionOrder() {
            ThreadSafeStringList list = new();
            list.Add("a");
            list.Add("b");
            list.Add("c");

            Assert.Equal(new[] { "a", "b", "c" }, list.ToList());
        }

        [Fact]
        public void Add_Deduplicates() {
            ThreadSafeStringList list = new();
            list.Add("a");
            list.Add("a");

            Assert.Equal(1, list.Count);
        }

        [Fact]
        public void NullOrEmpty_IsIgnored() {
            ThreadSafeStringList list = new();
            list.Add(null);
            list.Add("");
            list.Remove(null);

            Assert.Equal(0, list.Count);
            Assert.False(list.Contains(null));
        }
    }
}
