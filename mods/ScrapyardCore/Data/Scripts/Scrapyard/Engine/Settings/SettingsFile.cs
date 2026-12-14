using System;
using System.IO;
using System.Text;

namespace Scrapyard.Engine.Settings
{
    /// <summary>The exact file accepted on this load and its separately resolved values.</summary>
    public sealed class SettingsFile
    {
        public const int MaxBytes = 64 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public SettingsResolution Resolution { get; private set; }
        public byte[] Bytes { get; private set; }
        public string Text { get; private set; }
        public bool Bom { get; private set; }
        public bool Created { get; private set; }
        public string ExceptionType { get; private set; }

        public int Overrides
        {
            get
            {
                int count = 0;
                foreach (Setting field in SettingsCatalogue.All)
                    if (Resolution.SourceOf(field) == SettingSource.WorldFile) count++;
                return count;
            }
        }

        public static SettingsFile Load(Func<bool> exists, Func<BinaryReader> open, Func<BinaryWriter> create,
            Func<string, SettingsRoot> deserialize)
        {
            string operation = "check for the file";
            try
            {
                // Both ModAPI calls can mask access errors. Never create after a
                // positive check, an open handle or a failed read from that handle.
                bool seen = exists();
                operation = "open for reading";
                BinaryReader reader;
                try
                {
                    reader = open();
                    if (reader == null) throw new InvalidOperationException();
                }
                catch (FileNotFoundException)
                {
                    if (seen) throw;
                    reader = null;
                }

                byte[] template = null;
                if (reader == null)
                {
                    template = Utf8.GetBytes(SettingsTemplate.Render());
                    operation = "recheck the file";
                    if (exists())
                        template = null;
                    else
                    {
                        operation = "create the template";
                        using (BinaryWriter writer = create())
                            writer.Write(template);
                    }
                    operation = "open for reading";
                    reader = open();
                }

                operation = "read the file";
                byte[] bytes;
                using (reader)
                    bytes = reader.ReadBytes(MaxBytes + 1);
                if (bytes.Length > MaxBytes)
                    return Failure("The file exceeds 65536 bytes. Reduce it to 64 KiB or less.");
                if (template != null && !SameBytes(bytes, template))
                    return Failure("The new template did not match its readback. Check the file while stopped.");

                var file = Parse(bytes, deserialize);
                file.Created = template != null;
                return file;
            }
            catch (Exception e)
            {
                return Failure("Could not " + operation + ". Check file permissions, free space and UTF-8 encoding while stopped.", e);
            }
        }

        internal static byte[] Encode(string text, bool bom)
        {
            return Utf8.GetBytes(bom ? "\ufeff" + text : text);
        }

        internal static SettingsFile Parse(byte[] bytes, Func<string, SettingsRoot> deserialize)
        {
            if (bytes == null || bytes.Length > MaxBytes)
                return Failure("Missing or oversized settings file.");
            var file = new SettingsFile { Bytes = bytes };
            string operation = "decode UTF-8";
            try
            {
                file.Bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
                int start = file.Bom ? 3 : 0;
                file.Text = Utf8.GetString(bytes, start, bytes.Length - start);
                operation = "parse XML";
                file.Resolution = WorldSettingsReader.Read(file.Text, deserialize);
                return file;
            }
            catch (Exception e)
            {
                return Failure("Could not " + operation + ". Check file permissions, free space and UTF-8 encoding while stopped.", e);
            }
        }

        public static bool SameBytes(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        private static SettingsFile Failure(string reason, Exception exception = null)
        {
            var resolution = new SettingsResolution { CanWrite = false };
            resolution.Error("Storage", reason + " Using built-in defaults. File writes are blocked.");
            return new SettingsFile { Resolution = resolution, ExceptionType = exception?.GetType().Name };
        }
    }
}
