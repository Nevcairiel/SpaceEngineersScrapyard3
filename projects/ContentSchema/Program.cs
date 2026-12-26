using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Schema;

namespace Scrapyard.Authoring
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 1 || (args[0] != "--write" && args[0] != "--check") || !File.Exists("Scrapyard.sln"))
            {
                Console.Error.WriteLine("Run from the repository root with --write or --check.");
                return 2;
            }
            var examples = new SchemaExamples(".");
            var schema = new EditorSchema(examples).Render();
            var schemas = new XmlSchemaSet { XmlResolver = null };
            using (var reader = XmlReader.Create(new MemoryStream(schema)))
                schemas.Add(null, reader);
            schemas.Compile();
            var files = new Dictionary<string, byte[]>(WikiPages.Render(examples));
            foreach (var mod in new[] { "ScrapyardCore", "ScrapyardExample" })
                files.Add("mods/" + mod + "/Scrapyard/Scrapyard.xsd", schema);
            int result = 0;
            foreach (var file in files)
            {
                if (args[0] == "--write")
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file.Key));
                    File.WriteAllBytes(file.Key, file.Value);
                    Console.WriteLine("Wrote " + file.Key);
                }
                else if (!File.Exists(file.Key) || !file.Value.SequenceEqual(File.ReadAllBytes(file.Key)))
                {
                    Console.Error.WriteLine("Missing or stale " + file.Key);
                    result = 1;
                }
                else Console.WriteLine("Verified " + file.Key);
            }
            return result;
        }
    }
}
