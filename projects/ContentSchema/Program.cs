using System;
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
            var bytes = new EditorSchema(new SchemaExamples(".")).Render();
            var schemas = new XmlSchemaSet { XmlResolver = null };
            using (var reader = XmlReader.Create(new MemoryStream(bytes)))
                schemas.Add(null, reader);
            schemas.Compile();
            int result = 0;
            foreach (var mod in new[] { "ScrapyardCore", "ScrapyardExample" })
            {
                string path = Path.Combine("mods", mod, "Scrapyard", "Scrapyard.xsd");
                if (args[0] == "--write")
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, bytes);
                    Console.WriteLine("Wrote " + path);
                }
                else if (!File.Exists(path) || !bytes.SequenceEqual(File.ReadAllBytes(path)))
                {
                    Console.Error.WriteLine("Missing or stale " + path);
                    result = 1;
                }
                else Console.WriteLine("Verified " + path);
            }
            return result;
        }
    }
}
