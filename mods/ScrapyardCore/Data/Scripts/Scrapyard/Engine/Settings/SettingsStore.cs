using System;
using System.IO;

namespace Scrapyard.Engine.Settings
{
    /// <summary>One server's accepted file. All three files use the same world storage and byte limit.</summary>
    public sealed class SettingsStore
    {
        private const string Changed = "Settings file changed. Reload the world to adopt it or restore the previous file and retry.";
        internal const string Inspect = "Settings writes blocked. Stop the world, copy all three files, fix or restore the XML, remove .pending and restart.";
        private readonly string _main, _backup, _pending;
        private readonly Func<string, bool> _exists;
        private readonly Func<string, BinaryReader> _open;
        private readonly Func<string, BinaryWriter> _write;
        private readonly Action<string> _delete, _log;
        private readonly Func<string, SettingsRoot> _deserialize;

        public SettingsFile File { get; private set; }
        public bool Blocked { get; private set; }

        public SettingsStore(Func<string, bool> exists, Func<string, BinaryReader> open,
            Func<string, BinaryWriter> write, Action<string> delete, Func<string, SettingsRoot> deserialize,
            Action<string> log, string name = SettingsResolution.FileName)
        {
            _main = name;
            _backup = name + ".bak";
            _pending = name + ".pending";
            _exists = exists;
            _open = open;
            _write = write;
            _delete = delete;
            _deserialize = deserialize;
            _log = log;
            File = Load();
        }

        private void Report(string message)
        {
            try { _log("settings: " + message); }
            catch (Exception) { } // Logging must not interrupt a recovery.
        }

        // Only a negative check, a failed open for absence and another negative
        // check together mean missing. A failed read or close never means missing.
        private bool Read(string name, out byte[] bytes)
        {
            bytes = null;
            try
            {
                bool seen = _exists(name);
                BinaryReader reader;
                try { reader = _open(name); }
                catch (FileNotFoundException)
                {
                    if (seen || _exists(name)) throw;
                    return true;
                }
                using (reader)
                    bytes = reader.ReadBytes(SettingsFile.MaxBytes + 1);
                if (bytes == null || bytes.Length > SettingsFile.MaxBytes)
                {
                    Report("failed size check for " + name);
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                Report("failed to read " + name + " (" + e.GetType().Name + ")");
                return false;
            }
        }

        private string CheckMain(byte[] expected)
        {
            byte[] actual;
            if (!Read(_main, out actual)) return "Could not read settings. Check the server log and retry.";
            if (actual == null) return "Settings file missing. Restore the previous file and retry.";
            return SettingsFile.SameBytes(expected, actual) ? null : Changed;
        }

        private bool Matches(string name, byte[] expected)
        {
            byte[] actual;
            return Read(name, out actual) && SettingsFile.SameBytes(expected, actual);
        }

        // The writer truncates on open. The caller must always verify main-file
        // bytes even when an exception is reported on write or close.
        private bool Write(string name, byte[] bytes, out bool opened)
        {
            opened = false;
            try
            {
                using (var writer = _write(name))
                {
                    if (writer == null) throw new InvalidOperationException();
                    opened = true;
                    writer.Write(bytes);
                }
                return true;
            }
            catch (Exception e)
            {
                Report("failed to write " + name + " (" + e.GetType().Name + ")");
                return false;
            }
        }

        private string Block()
        {
            Blocked = true;
            Report("ERROR " + Inspect);
            return Inspect;
        }

        private bool Clear(byte[] expected)
        {
            try
            {
                if (Matches(_pending, expected))
                {
                    _delete(_pending);
                    byte[] remaining;
                    if (Read(_pending, out remaining) && remaining == null) return true;
                }
            }
            catch (Exception e)
            {
                Report("failed to clear pending file (" + e.GetType().Name + ")");
            }
            Block();
            return false;
        }

        private string Failed(byte[] pending, string result)
        {
            return Clear(pending) ? result : result + " Cleanup failed. " + Inspect;
        }

        private static bool Prefix(byte[] part, byte[] full)
        {
            if (part == null || full == null || part.Length >= full.Length) return false;
            for (int i = 0; i < part.Length; i++)
                if (part[i] != full[i]) return false;
            return true;
        }

        // Even a strict prefix may be a complete document, for instance when
        // the writer omitted just the last newline. Check through the XML tail.
        private bool Partial(byte[] part, byte[] full)
        {
            return Prefix(part, full) && !SettingsFile.Parse(part, _deserialize).Resolution.Complete;
        }

        private bool Restore(byte[] previous, byte[] proposed, byte[] partial)
        {
            if (!Matches(_backup, previous) || !Matches(_pending, proposed) || !Matches(_main, partial))
                return false;
            bool opened;
            Write(_main, previous, out opened);
            if (!Matches(_main, previous)) return false;
            Report("restored verified backup");
            return true;
        }

        private SettingsFile Load()
        {
            byte[] pending, main, backup;
            bool pendingKnown = Read(_pending, out pending);
            if (pendingKnown && pending == null)
                return SettingsFile.Load(() => _exists(_main), () => _open(_main), () => _write(_main), _deserialize);

            // Never create a template over evidence of an unresolved transaction.
            bool readable = Read(_main, out main);
            var file = SettingsFile.Parse(readable ? main : null, _deserialize);
            if (pendingKnown && readable && main != null)
            {
                if (file.Resolution.Complete)
                {
                    if (Matches(_main, main) && Clear(pending))
                        Report("cleared stale pending file");
                    else if (!Blocked)
                        Block();
                    return file;
                }
                if (Read(_backup, out backup) && backup != null &&
                    (Prefix(main, pending) || Prefix(main, backup)))
                {
                    var previous = SettingsFile.Parse(backup, _deserialize);
                    if (previous.Resolution.Editable && SettingsFile.Parse(pending, _deserialize).Resolution.Editable
                        && Restore(backup, pending, main))
                    {
                        Clear(pending);
                        return previous;
                    }
                }
            }
            Block();
            return file;
        }

        // Whether the file is gone. One that can't be looked at counts as still there.
        private bool Remove(string name)
        {
            try { _delete(name); }
            catch (Exception e) { Report("failed to remove " + name + " (" + e.GetType().Name + ")"); }
            byte[] left;
            return Read(name, out left) && left == null;
        }

        /// <summary>
        /// Writes the accepted file into world storage that has become another world's, and
        /// replaces the files of a world that was there. File and Blocked stay as they are.
        /// </summary>
        internal void Carry()
        {
            byte[] bytes = File.Bytes;
            if (bytes == null)
            {
                Report("ERROR The file could not be read at the load, so the new world did not get it.");
                return;
            }
            if (Matches(_main, bytes)) return;

            // First, and only without them the main file: at a load, a write that was cut
            // off could pass for the start of the other world's backup.
            bool alone = Remove(_pending);
            alone &= Remove(_backup);
            bool opened;
            if (alone) Write(_main, bytes, out opened);
            if (alone && Matches(_main, bytes)) Report("saved with the new world");
            else Report("ERROR Could not write the settings of the new world. Stop it and copy " + _main
                + " from the folder of the world before. Remove .pending and .bak.");
        }

        // A null input requests reset. Return a failure reason or null, including
        // on a verified commit whose pending-file cleanup failed (see Blocked).
        internal string Save(Setting field, string input)
        {
            if (Blocked) return Inspect;
            SettingsFile next;
            string error = SettingsEditor.Prepare(File, field, input, _deserialize, out next);
            if (error != null) return error;
            byte[] old = File.Bytes;
            error = CheckMain(old);
            if (error != null) return error;
            if (next == File) return null;

            byte[] proposed = next.Bytes, pending;
            if (!Read(_pending, out pending) || pending != null) return Block();
            bool opened;
            if (!Write(_backup, old, out opened) || !Matches(_backup, old))
                return "Backup unverified. Keep the unchanged original. The backup may be incomplete.";
            if (!Write(_pending, proposed, out opened) || !Matches(_pending, proposed))
            {
                if (!Read(_pending, out pending)) return Block();
                if (pending != null)
                {
                    if (!opened || !(SettingsFile.SameBytes(pending, proposed) || Prefix(pending, proposed)))
                        return Block();
                    if (!Clear(pending)) return Inspect;
                }
                return "Could not verify pending settings. Original unchanged.";
            }
            error = CheckMain(old);
            if (error != null) return Failed(proposed, error);

            Write(_main, proposed, out opened);
            byte[] actual;
            if (!Read(_main, out actual) && !Read(_main, out actual)) return Block();
            if (SettingsFile.SameBytes(actual, proposed))
            {
                File = next;
                Clear(proposed);
                return null;
            }

            if (SettingsFile.SameBytes(actual, old))
                return Failed(proposed, "Settings write failed. Original unchanged.");
            if (opened && Partial(actual, proposed) && Restore(old, proposed, actual))
                return Failed(proposed, "Settings write failed. Backup restored.");
            return Block();
        }
    }
}
