using System;
using Sandbox.ModAPI;

namespace Scrapyard.AuthoringProbe
{
    public sealed partial class Probe
    {
        // Only the standalone probe's storage. Leave a failed write on disk so
        // recovery must actually take place on the next launch.
        private const string FileName = "SY11Probe.xml";
        private const string Backup = "SY11Probe.bak";
        private const string Example = "<!-- <Enabled>false</Enabled> -->";
        private const string Active = "<Enabled>true</Enabled>";
        private const string Template = "<ScrapyardSettings Version=\"1\">\n  <Signals>\n" +
            "    <!-- Test only. Preserve Ä and this comment. -->\n    " + Example +
            "\n  </Signals>\n</ScrapyardSettings>\n";

        private static string Read(string name)
        {
            var api = MyAPIGateway.Utilities;
            if (!api.FileExistsInWorldStorage(name, typeof(Probe)))
                return null;
            using (var reader = api.ReadFileInWorldStorage(name, typeof(Probe)))
                return reader.ReadToEnd();
        }

        private static void Write(string name, string text)
        {
            using (var writer = MyAPIGateway.Utilities.WriteFileInWorldStorage(name, typeof(Probe)))
                writer.Write(text);
            if (Read(name) != text)
                throw new InvalidOperationException("Read-back mismatch for " + name);
        }

        private static void CheckStorage()
        {
            string original = Read(FileName);
            string saved = Template.Replace(Example, Active);
            if (original == null && Read(Backup) == null)
            {
                Write(FileName, Template);
                Write(FileName, Read(FileName).Replace(Example, Active));
                Write(Backup, Read(FileName));
                if (Read(Backup) != saved)
                    throw new InvalidOperationException("Backup mismatch");
                Write(FileName, "<incomplete>");
                Log("LoadData storage first pass, verified UTF-8 edit and backup, simulated interruption");
            }
            else if (original == "<incomplete>" && Read(Backup) == saved)
            {
                Write(FileName, Read(Backup));
                Write(FileName, Read(FileName).Replace(Active, Example));
                if (Read(FileName) != Template)
                    throw new InvalidOperationException("Reset changed the template");
                Log("LoadData storage recovered from backup, exact reset verified");
            }
            else if (original == Template && Read(Backup) == saved)
                Log("LoadData storage reset persisted");
            else
                Log("unexpected storage contents, no write");
        }
    }
}
