using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.ModAPI;
using Scrapyard.Engine.Settings;
using Scrapyard.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Save As gives the settings to the new world, by the call the pause menu ends in: into
    /// a new folder, with a chat edit, and over a world that has settings. The last case of
    /// the second session. It ends in the test world again, whose settings files the script
    /// compares. Run-Tests.ps1 removes the copies before a run.
    /// </summary>
    public sealed class SaveAsTest : IGameTest
    {
        private const string CopyA = "SYTest Copy A", CopyB = "SYTest Copy B";
        private const string Key = "Director.MinPlayerDistance";
        private const string Main = SettingsResolution.FileName, Backup = Main + ".bak";

        private readonly List<string> _replies = new List<string>();
        private ScrapyardSession _session;

        public string Name => "settings-save-as";
        public int TimeoutTicks => 1;

        public GameTestStatus Update(GameTestContext context)
        {
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out _session) || _session.Settings == null)
            {
                context.Message = "missing session settings";
                return GameTestStatus.Failed;
            }

            string home = MyAPIGateway.Session.CurrentPath.TrimEnd('\\', '/');
            byte[] original = _session.Settings.Bytes;
            byte[] backup = Read(Backup);
            string message;
            try { message = Check(original); }
            catch (Exception e) { message = e.ToString(); }

            string back;
            try { back = Return(home, original, backup); }
            catch (Exception e) { back = e.ToString(); }
            context.Message = message == null ? back : back == null ? message : message + "; and " + back;
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private string Check(byte[] original)
        {
            if (original == null || Read(Backup) == null) return "the test world has no settings to begin with";

            if (!MyAPIGateway.Session.Save(CopyA)) return "the first Save As returned false";
            if (!Is(Main, original)) return "the first copy has not the settings of the session";
            if (Read(Backup) != null) return "the first copy has a backup";
            string error = Run(Key + " 2400");
            if (error != null) return error;
            byte[] edited = _session.Settings.Bytes;
            if (SettingsFile.SameBytes(edited, original) || !Is(Main, edited) || !Is(Backup, original))
                return "the edit is not in the files of the first copy";

            if (!MyAPIGateway.Session.Save(CopyB)) return "the second Save As returned false";
            if (!Is(Main, edited)) return "the second copy has not the edit";
            if (Read(Backup) != null) return "the second copy has a backup";
            error = Run("reset " + Key);
            if (error != null) return error;
            if (!Is(Main, original)) return "the reset is not in the file of the second copy";

            // The first copy still has the edit and its backup.
            if (!MyAPIGateway.Session.Save(CopyA)) return "the third Save As returned false";
            if (!Is(Main, original)) return "the settings of the overwritten copy were not replaced";
            return Read(Backup) != null ? "the backup of the overwritten copy is still there" : null;
        }

        // Only with the bytes the test world has: with others the save would replace its
        // files, and the script would stop at those before it shows why the case failed.
        private string Return(string home, byte[] original, byte[] backup)
        {
            if (!SettingsFile.SameBytes(_session.Settings.Bytes, original) && Run("reset " + Key) != null)
            {
                // A copy that got no file refuses the reset. The first one has the edited file.
                MyAPIGateway.Session.Save(CopyA);
                Run("reset " + Key);
            }
            if (!SettingsFile.SameBytes(_session.Settings.Bytes, original))
                return "the session stays in the copy, as the edit could not be taken back";
            if (!MyAPIGateway.Session.Save(home)) return "the save of the test world returned false";
            return Is(Main, original) && SettingsFile.SameBytes(Read(Backup), backup)
                ? null : "the settings files of the test world changed";
        }

        private string Run(string change)
        {
            _replies.Clear();
            ScrapyardSession.Commands.Run("/sy settings " + change, 0, _replies.Add);
            return _replies.Count == 1 && _replies[0].Contains("saved for next world load")
                ? null : "settings " + change + " gave " + string.Join(" | ", _replies);
        }

        private static bool Is(string name, byte[] bytes) => SettingsFile.SameBytes(Read(name), bytes);

        // Null for a file that isn't there.
        private static byte[] Read(string name)
        {
            if (!MyAPIGateway.Utilities.FileExistsInWorldStorage(name, typeof(ScrapyardSession))) return null;
            using (BinaryReader input = MyAPIGateway.Utilities.ReadBinaryFileInWorldStorage(name, typeof(ScrapyardSession)))
                return input.ReadBytes(SettingsFile.MaxBytes + 1);
        }
    }
}
