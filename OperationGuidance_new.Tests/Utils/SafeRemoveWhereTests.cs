using OperationGuidance_service.Utils;
using Xunit;

namespace OperationGuidance_new.Tests.Utils {
    public class SafeRemoveWhereTests {
        [Fact]
        public void RemovesMatchingKeysWithoutInvalidOperation() {
            var dict = new Dictionary<int, string> { { 1, "a" }, { 2, "b" }, { 3, "c" } };

            CommonUtils.SafeRemoveWhere(dict, k => k != 2);

            Assert.Equal(new[] { 2 }, dict.Keys);
        }

        [Fact]
        public void KeepsAllWhenNothingMatches() {
            var dict = new Dictionary<int, string> { { 1, "a" }, { 2, "b" } };

            CommonUtils.SafeRemoveWhere(dict, _ => false);

            Assert.Equal(2, dict.Count);
        }

        [Fact]
        public void EmptyDictionary_IsNoOp() {
            var dict = new Dictionary<string, int>();
            CommonUtils.SafeRemoveWhere(dict, _ => true);
            Assert.Empty(dict);
        }
    }
}
