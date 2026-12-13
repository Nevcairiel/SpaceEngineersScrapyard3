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
        // Folders, relative to "mods", whose scripts a project compiles.
        private static readonly string[] CompiledFolders =
        {
            // ScrapyardCore.csproj and ScrapyardTests.csproj
            @"ScrapyardCore\Data\Scripts\Scrapyard\",
            // ScrapyardSignalProbe.csproj
            @"ScrapyardSignalProbe\Data\Scripts\ScrapyardSignalProbe\",
            // ScrapyardTests.csproj
            @"ScrapyardTests\Data\Scripts\ScrapyardTests\Tests\",
            // The link to the core's scripts made by tools\Link-Mods.ps1: the same files again.
            @"ScrapyardTests\Data\Scripts\ScrapyardTests\Core\",
        };

        [Fact]
        public void EveryScriptInAModIsCompiledByAProject()
        {
            string mods = Path.Combine(RepositoryPaths.Root, "mods") + Path.DirectorySeparatorChar;
            var unchecked_ = Directory.GetFiles(mods, "*.cs", SearchOption.AllDirectories)
                .Select(file => file.Substring(mods.Length))
                .Where(file => !CompiledFolders.Any(folder => file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            Assert.Empty(unchecked_);
        }
    }
}
