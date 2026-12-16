using System;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Settings;
using Xunit;
using static Scrapyard.UnitTests.Settings.SettingsDisk;

namespace Scrapyard.UnitTests.Settings
{
    public class SettingsRecoveryTests
    {
        private const string Root = "<ScrapyardSettings Version='1'>";
        private const string End = "</ScrapyardSettings>";
        private const string Old = Root + "<Director><Enabled>true</Enabled></Director><!-- older -->" + End;
        private const string New = Root + "<Director><Enabled>false</Enabled></Director><!-- Épave -->" + End + "<!-- end --><?ok done?>\r\n";
        private const string Edit = "Director.Enabled false";

        private static SettingsDisk Interrupted(byte[] main, string backup = Old, string pending = New)
        {
            var disk = new SettingsDisk(Old);
            if (main == null) disk.Files.Remove(Main);
            else disk.Files[Main] = main;
            if (backup != null) disk.Files[Backup] = Bytes(backup);
            if (pending != null) disk.Files[Pending] = Bytes(pending);
            return disk;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(6)]
        [InlineData(-1)]
        [InlineData(-2)]
        [InlineData(-3)]
        [InlineData(-4)]
        public void OnlyIncompleteExactPrefixesOfEitherFileAreRestored(int cut)
        {
            byte[] partial;
            switch (cut)
            {
                case -1: partial = Bytes(Old.Substring(0, Old.Length - 2)); break;
                case -2: partial = Bytes(New).Take(Array.IndexOf(Bytes(New), (byte)0xc3) + 1).ToArray(); break;
                case -3: partial = Bytes(New.Substring(0, New.IndexOf("end -->") + 2)); break;
                case -4: partial = Bytes(New.Substring(0, New.IndexOf("done?>") + 3)); break;
                default: partial = Bytes(New.Substring(0, cut)); break;
            }
            var disk = Interrupted(partial);
            disk.Load();
            Assert.Equal(Old, disk.Text);
            Assert.Equal(Old, disk.Service.File.Text);
            Assert.Equal(Bytes(Old), disk.Files[Backup]);
            Assert.False(disk.Store.Blocked);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.Contains("settings: restored verified backup", disk.Log);
            Assert.Contains("active now", disk.Run(Edit));
        }

        [Theory]
        [InlineData(Old, true)]
        [InlineData(New, true)]
        [InlineData(Root + End, true)]
        [InlineData(Root + "<Unknown/>" + End, false)]
        [InlineData(Root + "<Signals><VisibleSeconds>99</VisibleSeconds></Signals>" + End, false)]
        [InlineData("<ScrapyardSettings Version='2'/>", false)]
        public void CompleteMainAlwaysWinsEvenWithDamagedPendingOrDifferentVersion(string main, bool writable)
        {
            var disk = Interrupted(Bytes(main), null, "<Scrap");
            disk.Load();
            Assert.Equal(main, disk.Text);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.Contains("settings: cleared stale pending file", disk.Log);
            Assert.Equal(writable, disk.Service.File.Resolution.Editable);
            Assert.Equal(writable, disk.Run(Edit).Contains("active now"));
        }

        [Fact]
        public void LosingOnlyTrailingWhitespaceIsNotAnInterruptedDocument()
        {
            var disk = Interrupted(Bytes(New.TrimEnd()));
            disk.Load();
            Assert.False(disk.Service.Active.DirectorEnabled);
            Assert.Equal(New.TrimEnd(), disk.Text);
            Assert.False(disk.Files.ContainsKey(Pending));
        }

        [Theory]
        [InlineData(null, Old, New)]
        [InlineData("<wrong/>", Old, New)]
        [InlineData("<!DOCTYPE x>" + Root + End, Old, New)]
        [InlineData("<?xml version='1.0' encoding='utf-16'?>" + Root + End, Old, New)]
        [InlineData(Root + "irrelevant", Old, New)]
        [InlineData("", null, New)]
        [InlineData("", "unrelated", New)]
        [InlineData("", Old, "")]
        [InlineData("", Old, Root + "<Unknown/>" + End)]
        [InlineData("", Old, Root + "<Signals><VisibleSeconds>99</VisibleSeconds></Signals>" + End)]
        [InlineData("", Old, "<Scrap")]
        public void UncertainRecoveryPreservesEveryFileUntilManualRepair(string main, string old, string next)
        {
            var disk = Interrupted(main == null ? null : Bytes(main), old, next);
            var before = disk.Files.ToArray();
            disk.Load();
            Assert.True(disk.Store.Blocked);
            Assert.Equal(0, disk.Service.File.Overrides);
            Assert.Contains("blocked", disk.Run(Edit));
            Assert.Equal(before, disk.Files.ToArray());
            disk.Files[Main] = Bytes(Old);
            disk.Files.Remove(Pending);
            disk.Load();
            Assert.Contains("active now", disk.Run(Edit));
        }

        [Fact]
        public void OnlyBackupDoesNotPreventExplicitRegeneration()
        {
            var disk = Interrupted(null);
            disk.Load();
            Assert.False(disk.Files.ContainsKey(Main));
            disk.Files.Remove(Pending);
            disk.Load();
            Assert.True(disk.Service.File.Created);
            Assert.Equal(SettingsTemplate.Render(), disk.Text);
            Assert.Equal(Bytes(Old), disk.Files[Backup]);
        }

        [Theory]
        [InlineData(Main)]
        [InlineData(Pending)]
        public void UnreadableStatePreventsRepairAndCreation(string path)
        {
            var disk = Interrupted(Bytes(New));
            disk.Before = (op, file) => { if (op == "read" && file == path) throw new IOException("private"); };
            disk.Load();
            Assert.True(disk.Store.Blocked);
            Assert.Equal(path == Main, disk.Service.Active.DirectorEnabled);
            Assert.Equal(New, disk.Text);
            Assert.True(disk.Files.ContainsKey(Pending));
            Assert.DoesNotContain("private", disk.Run(Edit));
            Assert.DoesNotContain(disk.Log, line => line.Contains("private"));
        }

        [Theory]
        [InlineData(Main)]
        [InlineData(Pending)]
        [InlineData(Backup)]
        public void OversizeDoesNotAuthoriseRecovery(string path)
        {
            var disk = Interrupted(Bytes(""));
            disk.Files[path] = new byte[65537];
            disk.Load();
            Assert.True(disk.Store.Blocked);
            Assert.True(disk.Files.ContainsKey(Pending));
            Assert.Equal(65537, disk.Files[path].Length);
        }

        [Theory]
        [InlineData(Backup, "open")]
        [InlineData(Backup, "write")]
        [InlineData(Backup, "close")]
        [InlineData(Backup, "read")]
        [InlineData(Pending, "open")]
        [InlineData(Pending, "write")]
        [InlineData(Pending, "close")]
        [InlineData(Pending, "read")]
        [InlineData(Main, "open")]
        public void FailedPreparationOrOpenKeepsMainAndActiveState(string path, string stage)
        {
            var disk = new SettingsDisk(Old);
            disk.Before = (op, file) =>
            {
                if (op == stage && file == path && (op != "read" || disk.Files.ContainsKey(path)))
                    throw new IOException("private");
            };
            string result = disk.Run(Edit);
            Assert.DoesNotContain("active now", result);
            Assert.DoesNotContain("private", result);
            Assert.Equal(Old, disk.Text);
            Assert.True(disk.Director);
            if (path != Main) Assert.DoesNotContain("open " + Main, disk.Calls);
            disk.Before = null;
            disk.Load();
            Assert.Equal(Old, disk.Text);
            Assert.Contains("active now", disk.Run(Edit));
        }

        [Theory]
        [InlineData("close")]
        [InlineData("read")]
        [InlineData("open")]
        public void VerifiedCandidateCommitsEvenAfterExceptionOrOneFailedRead(string stage)
        {
            var disk = new SettingsDisk(Old);
            int faults = 0;
            disk.Before = (op, path) =>
            {
                if (path != Main || op != stage || !disk.Files.ContainsKey(Pending)) return;
                if (op == "read" && !disk.Calls.Contains("open " + Main)) return;
                if (faults++ != 0) return;
                if (op == "open") disk.Files[Main] = Bytes(Old.Replace("true", "false"));
                throw new IOException("private");
            };
            Assert.Contains("active now", disk.Run(Edit));
            Assert.Contains(disk.Log, line => line.Contains("IOException"));
            Assert.False(disk.Director);
            Assert.Equal(Old.Replace("true", "false"), disk.Text);
            Assert.Single(disk.Calls, op => op == "open " + Main);
            Assert.False(disk.Files.ContainsKey(Pending));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PartialOrThrowingWriterRollsBackOnce(bool throws)
        {
            var disk = new SettingsDisk(Old);
            int writes = 0;
            disk.WriteBytes = (path, bytes) =>
            {
                if (path != Main || ++writes > 1) return bytes;
                if (throws) throw new IOException();
                return bytes.Take(32).ToArray();
            };
            Assert.Contains("Backup restored", disk.Run(Edit));
            Assert.Equal(2, writes);
            Assert.Equal(Old, disk.Text);
            Assert.True(disk.Director);
            Assert.False(disk.Files.ContainsKey(Pending));
        }

        [Theory]
        [InlineData(Main)]
        [InlineData(Backup)]
        [InlineData(Pending)]
        public void AnyExternalChangeDuringRollbackRechecksStopsRecovery(string target)
        {
            var disk = new SettingsDisk(Old);
            disk.WriteBytes = (path, bytes) => path == Main ? new byte[0] : bytes;
            int reads = 0;
            disk.Before = (op, path) =>
            {
                if (path == target && op == "read" && disk.Calls.Contains("open " + Main)
                    && ++reads == (target == Main ? 2 : 1)) disk.Files[target] = Bytes("new data");
            };
            Assert.Contains("blocked", disk.Run(Edit));
            Assert.Equal(Bytes("new data"), disk.Files[target]);
            Assert.Single(disk.Calls, op => op == "open " + Main);
            Assert.True(disk.Files.ContainsKey(Pending));
            Assert.True(disk.Director);
        }

        [Theory]
        [InlineData("open")]
        [InlineData("write")]
        [InlineData("read")]
        public void FailedRecoveryLeavesEvidenceAndCanResolveOnNextLoad(string step)
        {
            var disk = Interrupted(Bytes(""));
            bool rollingBack = false;
            disk.Before = (op, path) =>
            {
                if (path != Main) return;
                if (op == "open") rollingBack = true;
                if (rollingBack && op == step) throw new IOException();
            };
            disk.Load();
            Assert.True(disk.Store.Blocked);
            Assert.Equal(Bytes(New), disk.Files[Pending]);
            Assert.Equal(Bytes(Old), disk.Files[Backup]);
            disk.Before = null;
            disk.Load();
            Assert.Equal(Old, disk.Text);
            Assert.False(disk.Store.Blocked);
        }

        [Theory]
        [InlineData("unrelated")]
        [InlineData("missing")]
        [InlineData("inaccessible")]
        [InlineData("complete prefix")]
        public void NeverRollBackUncertainResults(string state)
        {
            var disk = new SettingsDisk(Old + "\n");
            disk.Before = (op, path) =>
            {
                if (path != Main || op != "read" || !disk.Calls.Contains("open " + Main)) return;
                if (state == "inaccessible") throw new IOException();
                if (state == "missing") disk.Files.Remove(Main);
                if (state == "unrelated") disk.Files[Main] = Bytes(New);
                if (state == "complete prefix") disk.Files[Main] = Bytes(Old.Replace("true", "false"));
            };
            Assert.Contains("blocked", disk.Run(Edit));
            Assert.Single(disk.Calls, op => op == "open " + Main);
            Assert.True(disk.Files.ContainsKey(Pending));
            Assert.True(disk.Director);
            Assert.Equal(Old + "\n", disk.Service.File.Text);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CleanupFailureReportsActualOutcomeAndBlocksUntilRestart(bool commit)
        {
            var disk = new SettingsDisk(Old);
            disk.Before = (op, path) =>
            {
                if (op == "delete" || (!commit && op == "open" && path == Main)) throw new IOException();
            };
            string reply = disk.Run(Edit);
            Assert.Contains(commit ? "active now" : "Original unchanged", reply);
            Assert.Contains("cleanup failed", reply.ToLowerInvariant());
            Assert.Equal(!commit, disk.Director);
            Assert.True(disk.Store.Blocked);
            Assert.Contains("blocked", disk.Run(Edit));
            disk.Load();
            Assert.True(disk.Store.Blocked);
            disk.Before = null;
            disk.Load();
            Assert.False(disk.Store.Blocked);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.Equal(!commit, disk.Service.Active.DirectorEnabled);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExternalChangesBlockBothNoOpAndRealEditsUntilRestoredOrReloaded(bool missing)
        {
            var disk = new SettingsDisk(Old);
            if (missing) disk.Files.Remove(Main);
            else disk.Files[Main] = Bytes(Old + "\n");
            string reason = missing ? "file missing" : "file changed";
            Assert.Contains(reason, disk.Run("Director.Enabled true"));
            Assert.Contains(reason, disk.Run(Edit));
            Assert.DoesNotContain(disk.Calls, op => op.StartsWith("open "));
            disk.Files[Main] = Bytes(Old);
            Assert.Contains("active now", disk.Run(Edit));
            disk.Files[Main] = Bytes(Old + "\n");
            disk.Load();
            Assert.Contains("active now", disk.Run(Edit));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void TransientReadFailuresDoNotClaimAnExternalChange(int failAt)
        {
            var disk = new SettingsDisk(Old);
            int reads = 0;
            disk.Before = (op, file) =>
            {
                if (file == Main && op == "read" && ++reads == failAt) throw new IOException("private");
            };
            Assert.Equal("ERROR  Could not read settings. Check the server log and retry.", disk.Run(Edit));
            Assert.DoesNotContain("open " + Main, disk.Calls);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.Equal(Old, disk.Text);
            Assert.True(disk.Director);
            Assert.Contains("active now", disk.Run(Edit));
        }

        [Fact]
        public void ShortBackupCannotReachTheOriginalOrTriggerRecovery()
        {
            var disk = new SettingsDisk(Old);
            disk.WriteBytes = (file, bytes) => file == Backup ? bytes.Take(10).ToArray() : bytes;
            Assert.Contains("backup may be incomplete", disk.Run(Edit));
            Assert.Equal(10, disk.Files[Backup].Length);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.DoesNotContain("open " + Main, disk.Calls);
            disk.Load();
            Assert.Equal(Old, disk.Text);
            Assert.Equal(Old, disk.Service.File.Text);
            Assert.False(disk.Store.Blocked);
        }

        [Fact]
        public void ASecondByteCheckCatchesChangesDuringPreparation()
        {
            var disk = new SettingsDisk(Old);
            disk.Before = (op, path) =>
            {
                if (op == "close" && path == Pending) disk.Files[Main] = Bytes(New);
            };
            Assert.Contains("file changed", disk.Run(Edit));
            Assert.Equal(New, disk.Text);
            Assert.False(disk.Files.ContainsKey(Pending));
            Assert.DoesNotContain("open " + Main, disk.Calls);
        }
    }
}
