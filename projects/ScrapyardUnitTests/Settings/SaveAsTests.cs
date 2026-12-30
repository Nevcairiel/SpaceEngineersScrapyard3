using System;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Settings;
using Xunit;
using static Scrapyard.UnitTests.Settings.SettingsDisk;

namespace Scrapyard.UnitTests.Settings
{
    public class SaveAsTests
    {
        private const string Saves = @"C:\Game\Saves\";
        private const string Root = "<ScrapyardSettings Version='1'>";
        private const string End = "</ScrapyardSettings>";
        private const string Other = Root + "<Director><MinPlayerDistance>1234</MinPlayerDistance></Director>" + End;
        private const string Edit = "Director.MinPlayerDistance 2400";

        // World storage is the new world's from the moment of the save.
        private static byte[] Leave(SettingsDisk disk, string main = null, string backup = null, string pending = null)
        {
            byte[] old = disk.Files[Main];
            disk.Files.Clear();
            disk.Calls.Clear();
            disk.Log.Clear();
            if (main != null) disk.Files[Main] = Bytes(main);
            if (backup != null) disk.Files[Backup] = Bytes(backup);
            if (pending != null) disk.Files[Pending] = Bytes(pending);
            return old;
        }

        [Fact]
        public void ANewWorldGetsTheFileWithItsChatEditAndCanBeEdited()
        {
            var disk = new SettingsDisk("\ufeff" + Root + "<!-- Épave -->" + End);
            Assert.Contains("saved", disk.Run(Edit));
            byte[] old = Leave(disk);
            disk.Service.Carry();
            Assert.Equal(old, disk.Files[Main]);
            Assert.Contains("2400", disk.Text);
            Assert.StartsWith("\ufeff", disk.Text);
            Assert.Equal(new[] { Main }, disk.Files.Keys);
            Assert.Equal(new[] { "settings: saved with the new world" }, disk.Log);
            Assert.False(disk.Store.Blocked);

            Assert.Contains("2300", disk.Run("Director.MinPlayerDistance 2300"));
            Assert.Contains("2300", disk.Text);
            Assert.Equal(old, disk.Files[Backup]);
        }

        [Fact]
        public void TheFilesOfAnOverwrittenWorldAreReplaced()
        {
            var disk = new SettingsDisk();
            byte[] old = Leave(disk, Other, Other, Other);
            disk.Service.Carry();
            Assert.Equal(old, disk.Files[Main]);
            Assert.Equal(new[] { Main }, disk.Files.Keys);
            Assert.Contains("saved", disk.Run(Edit));
        }

        [Fact]
        public void TheSameBytesAreLeftAloneWithTheirSideFiles()
        {
            var disk = new SettingsDisk(Other);
            Leave(disk, Other, "backup", "pending");
            var before = disk.Files.ToArray();
            disk.Service.Carry();
            Assert.Equal(before, disk.Files.ToArray());
            Assert.DoesNotContain(disk.Calls, call => call.StartsWith("open") || call.StartsWith("delete"));
            Assert.Empty(disk.Log);
        }

        [Fact]
        public void AFileThatWasNotReadIsNotCarried()
        {
            var disk = new SettingsDisk { Before = (op, path) => { if (op == "read") throw new IOException(); } };
            disk.Load();
            Assert.Null(disk.Service.File.Bytes);
            disk.Before = null;
            Leave(disk, Other, Other);
            var before = disk.Files.ToArray();
            disk.Service.Carry();
            Assert.Equal(before, disk.Files.ToArray());
            Assert.StartsWith("settings: ERROR ", Assert.Single(disk.Log));
        }

        [Theory]
        [InlineData(Root + "<Unknown/>" + End)]
        [InlineData("<Scrap")]
        public void AFileWithMistakesIsCarriedAsItIs(string text)
        {
            var disk = new SettingsDisk(text);
            Leave(disk);
            disk.Service.Carry();
            Assert.Equal(text, disk.Text);
        }

        [Fact]
        public void ABlockedStoreStaysBlocked()
        {
            var disk = new SettingsDisk(Other);
            disk.Files[Pending] = Bytes("<Scrap");
            disk.Before = (op, path) => { if (op == "delete") throw new IOException(); };
            disk.Load();
            Assert.True(disk.Store.Blocked);
            disk.Before = null;
            Leave(disk);
            disk.Service.Carry();
            Assert.Equal(Other, disk.Text);
            Assert.True(disk.Store.Blocked);
        }

        [Theory]
        [InlineData("open")]
        [InlineData("write")]
        [InlineData("cut")]
        public void AFailedWriteIsLoggedAndBlocksNothing(string fault)
        {
            var disk = new SettingsDisk();
            var file = disk.Service.File;
            Leave(disk);
            if (fault == "cut") disk.WriteBytes = (name, bytes) => bytes.Take(10).ToArray();
            else disk.Before = (op, path) => { if (op == fault) throw new IOException(); };
            disk.Service.Carry();
            Assert.StartsWith("settings: ERROR ", disk.Log.Last());
            Assert.Same(file, disk.Service.File);
            Assert.False(disk.Store.Blocked);
        }

        [Fact]
        public void AWriteThatIsWholeCountsThoughClosingThrew()
        {
            var disk = new SettingsDisk();
            byte[] old = Leave(disk);
            disk.Before = (op, path) => { if (op == "close") throw new IOException(); };
            disk.Service.Carry();
            Assert.Equal(old, disk.Files[Main]);
            Assert.Equal("settings: saved with the new world", disk.Log.Last());
        }

        // Else a write that is cut off could be taken for the start of the other world's backup.
        [Theory]
        [InlineData(Backup)]
        [InlineData(Pending)]
        public void NothingIsWrittenBesideASideFileThatStays(string stays)
        {
            var disk = new SettingsDisk();
            Leave(disk, Other, Other, Other);
            disk.Before = (op, path) => { if (op == "delete" && path == stays) throw new IOException(); };
            disk.Service.Carry();
            Assert.Equal(Other, disk.Text);
            Assert.True(disk.Files.ContainsKey(stays));
            Assert.StartsWith("settings: ERROR ", disk.Log.Last());
            Assert.False(disk.Store.Blocked);
        }

        [Fact]
        public void OnlyAnotherFolderIsAnotherWorld()
        {
            var watch = new SaveAsWatch(Saves + "My World");
            Assert.False(watch.Saved(Saves + "My World", "My World"));
            Assert.False(watch.Saved(Saves + "my world", "My World"));
            Assert.False(watch.Saved(Saves + @"My World\", "My World"));
            Assert.True(watch.Saved(Saves + "Copy", "My World"));
            Assert.False(watch.Saved(Saves + "Copy", "Copy"));
            Assert.True(watch.Saved(Saves + "My World", "Copy"));
        }

        [Theory]
        [InlineData("Mars Base", "Mars: Base", "Mars Base")]
        [InlineData("Mars Base", "Mars Base ", "Mars Base")]
        [InlineData(@"Mars Base\", "Mars: Base", "Mars Base")]
        [InlineData("Mars 2026-12-30 21-05", "Mars 2026-12-30 21:05", null)]
        [InlineData("Mars Base", "Mars Base", null)]
        [InlineData("Mars Base", "mars base", null)]
        [InlineData(@"Mars Base\", "Mars Base", null)]
        public void ACopyTakesTheNameOfItsFolderUnlessALoadFindsIt(string folder, string typed, string expected)
        {
            var watch = new SaveAsWatch(Saves + "Old");
            Assert.Null(watch.NewName("Old"));
            Assert.True(watch.Saved(Saves + folder, "Old"));
            Assert.Equal(expected, watch.NewName(typed));
            Assert.Null(watch.NewName(typed));
        }

        [Fact]
        public void TheSameNameTypedAgainIsASaveAsToo()
        {
            var watch = new SaveAsWatch(Saves + "Mars Base");
            Assert.False(watch.Saved(Saves + "Mars Base", "Mars Base"));
            Assert.Equal("Mars Base", watch.NewName("Mars: Base"));
        }

        [Fact]
        public void APlainSaveLeavesANameThatDiffersFromTheFolder()
        {
            var watch = new SaveAsWatch(Saves + "Mars Base");
            Assert.False(watch.Saved(Saves + "Mars Base", "Red Planet"));
            Assert.Null(watch.NewName("Red Planet"));
            // Changed later, with no save: nothing to look at.
            Assert.Null(watch.NewName("Blue Planet"));
        }

        [Fact]
        public void ASaveAfterASaveAsIsAPlainOneAgain()
        {
            var watch = new SaveAsWatch(Saves + "Old");
            Assert.True(watch.Saved(Saves + "Mars Base", "Old"));
            Assert.Equal("Mars Base", watch.NewName("Mars: Base"));
            Assert.False(watch.Saved(Saves + "Mars Base", "Red Planet"));
            Assert.Null(watch.NewName("Red Planet"));
        }

        [Fact]
        public void ASaveAsIsNotForgottenWhenAnotherSaveFollowsAtOnce()
        {
            var watch = new SaveAsWatch(Saves + "Old");
            Assert.True(watch.Saved(Saves + "Mars Base", "Old"));
            Assert.False(watch.Saved(Saves + "Mars Base", "Mars: Base"));
            Assert.Equal("Mars Base", watch.NewName("Mars: Base"));
        }
    }
}
