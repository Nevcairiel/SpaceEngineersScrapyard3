using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Scrapyard.UnitTests
{
    /// <summary>
    /// The game compiles every .cs file under a mod's Data\Scripts folder. A file outside the
    /// folders our projects compile would reach the game without the whitelist check or tests.
    /// </summary>
    public class ModScriptsAreCheckedTests
    {
        // Folders, relative to the repository root, whose scripts a project compiles.
        private static readonly string[] CompiledFolders =
        {
            // ScrapyardCore.csproj and ScrapyardTests.csproj
            @"mods\ScrapyardCore\Data\Scripts\Scrapyard\",
            // ScrapyardSignalProbe.csproj
            @"tests\probes\ScrapyardSignalProbe\Data\Scripts\ScrapyardSignalProbe\",
            // ScrapyardAuthoringProbe.csproj
            @"tests\probes\ScrapyardAuthoringProbe\Data\Scripts\ScrapyardAuthoringProbe\",
            // ScrapyardInputProbe.csproj
            @"tests\probes\ScrapyardInputProbe\Data\Scripts\ScrapyardInputProbe\",
            // ScrapyardTests.csproj
            @"mods\ScrapyardTests\Data\Scripts\ScrapyardTests\Tests\",
            // The link to the core's scripts made by tools\Link-Mods.ps1: the same files again.
            @"mods\ScrapyardTests\Data\Scripts\ScrapyardTests\Core\",
        };

        // The Ground probe is generated outside the checkout. Its stage.py
        // copies only direct *.cs inputs to ProbeBuild and the test projects.
        // A nested file (including a stray Data\Scripts tree) is still an error.
        private static bool StagedGroundInput(string file)
        {
            string directory = Path.GetDirectoryName(file);
            return directory == @"tests\probes\ScrapyardGroundProbe\Source" ||
                   directory == @"tests\probes\ScrapyardGroundProbe\Tests";
        }

        [Fact]
        public void EveryScriptInAModIsCompiledByAProject()
        {
            string root = RepositoryPaths.Root + Path.DirectorySeparatorChar;
            var unchecked_ = new[] { "mods", @"tests\probes" }
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
                .Select(file => file.Substring(root.Length))
                .Where(file => !StagedGroundInput(file))
                .Where(file => !CompiledFolders.Any(folder => file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            Assert.Empty(unchecked_);
        }
    }
}
