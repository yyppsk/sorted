using System.Text.RegularExpressions;

namespace Sorted.Tests {
    public static class VersionTests {
        public static void TheAppKnowsItsVersion() {
            Check.True(Regex.IsMatch(App.Version, @"^\d+\.\d+\.\d+(-beta\.\d+)?(\+[0-9A-Za-z.-]+)?$"), "unexpected version " + App.Version);
        }
    }
}
