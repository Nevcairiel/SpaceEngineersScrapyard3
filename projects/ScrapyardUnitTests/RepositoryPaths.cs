using System;
using System.IO;

namespace Scrapyard.UnitTests
{
    /// <summary>Finds folders of the repository from where the tests run.</summary>
    public static class RepositoryPaths
    {
        /// <summary>The folder that holds Scrapyard.sln.</summary>
        public static string Root { get; } = FindRoot();

        /// <summary>The core's pure logic.</summary>
        public static string EngineSource =>
            Path.Combine(Root, "mods", "ScrapyardCore", "Data", "Scripts", "Scrapyard", "Engine");

        private static string FindRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Scrapyard.sln")))
                dir = dir.Parent;
            if (dir == null)
                throw new InvalidOperationException("Scrapyard.sln not found above " + AppContext.BaseDirectory);
            return dir.FullName;
        }
    }
}
