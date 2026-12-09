using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Scrapyard.UnitTests
{
    /// <summary>
    /// Scrapyard/Engine is pure logic: it must run without the game. These tests fail when a
    /// file there reaches for game code.
    /// </summary>
    public class EngineIsPureTests
    {
        // Engine code may only import these namespaces, or namespaces below them.
        private static readonly string[] Allowed = { "System", "VRageMath", "Scrapyard.Engine" };

        private static string[] EngineFiles()
        {
            if (!Directory.Exists(RepositoryPaths.EngineSource))
                return new string[0];
            return Directory.GetFiles(RepositoryPaths.EngineSource, "*.cs", SearchOption.AllDirectories);
        }

        // Without this, the tests below would pass on an empty or moved folder.
        [Fact]
        public void ThereAreEngineFilesToCheck()
        {
            Assert.NotEmpty(EngineFiles());
        }

        [Fact]
        public void EngineFilesImportOnlyAllowedNamespaces()
        {
            var bad = new List<string>();
            foreach (var file in EngineFiles())
            {
                foreach (var line in File.ReadAllLines(file))
                {
                    var match = Regex.Match(line, @"^\s*using\s+(?:static\s+)?([\w.]+)\s*;");
                    if (!match.Success)
                        continue;
                    var name = match.Groups[1].Value;
                    if (!Allowed.Any(a => name == a || name.StartsWith(a + ".")))
                        bad.Add(Path.GetFileName(file) + ": " + name);
                }
            }
            Assert.Empty(bad);
        }

        // Catches fully qualified names and aliases, which the using check can't see.
        // "VRage." doesn't match VRageMath, which is allowed.
        [Fact]
        public void EngineFilesNeverNameGameNamespaces()
        {
            var bad = EngineFiles()
                .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\b(MyAPIGateway|Sandbox\.|SpaceEngineers\.|VRage\.)"))
                .Select(Path.GetFileName);
            Assert.Empty(bad);
        }
    }
}
