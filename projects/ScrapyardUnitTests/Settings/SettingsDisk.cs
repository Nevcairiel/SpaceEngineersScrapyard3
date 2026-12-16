using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Settings
{
    // Match the game's truncate-on-open semantics. Faults can change disk state
    // and throw independently, including while closing an already complete file.
    internal sealed class SettingsDisk
    {
        public const string Main = SettingsResolution.FileName, Backup = Main + ".bak", Pending = Main + ".pending";
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        public readonly List<string> Log = new List<string>(), Calls = new List<string>();
        public Action<string, string> Before;
        public Func<string, byte[], byte[]> WriteBytes = (name, bytes) => bytes;
        public SettingsStore Store;
        public SettingsService Service;
        public bool? Director = true;
        public Action<bool> Switch;
        public Func<bool?> ReadSignals { get; set; }
        public Action<bool> SetSignals { get; set; }

        public SettingsDisk(string xml = null)
        {
            Files[Main] = Bytes(xml ?? SettingsTemplate.Render());
            Switch = value => Director = value;
            Load();
        }

        public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
        public string Text => Encoding.UTF8.GetString(Files[Main]);

        public void Load()
        {
            Store = new SettingsStore(path => { Call("exists", path); return Files.ContainsKey(path); },
                Open, Write, path => { Call("delete", path); Files.Remove(path); },
                FakeContentFiles.Deserialize<SettingsRoot>, Log.Add);
            Service = new SettingsService(Store, () => Director, value => Switch(value),
                () => ReadSignals == null ? Service.Active.Signals.Enabled : ReadSignals(),
                value =>
                {
                    if (SetSignals != null) SetSignals(value);
                    else Service.Active.Signals.Enabled = value;
                });
            Calls.Clear();
        }

        private void Call(string op, string path)
        {
            Calls.Add(op + " " + path);
            Before?.Invoke(op, path);
        }

        private BinaryReader Open(string path)
        {
            Call("read", path);
            if (!Files.TryGetValue(path, out var bytes)) throw new FileNotFoundException();
            return new BinaryReader(new MemoryStream(bytes));
        }

        private BinaryWriter Write(string path)
        {
            Call("open", path);
            Files[path] = new byte[0];
            return new Writer(bytes =>
            {
                Call("write", path);
                Files[path] = WriteBytes(path, bytes);
            }, () => Call("close", path));
        }

        private sealed class Writer : BinaryWriter
        {
            private readonly Action<byte[]> _write;
            private readonly Action _close;
            public Writer(Action<byte[]> write, Action close) { _write = write; _close = close; }
            public override void Write(byte[] buffer) => _write(buffer);
            protected override void Dispose(bool disposing) { base.Dispose(disposing); _close(); }
        }

        public string Run(string tail)
        {
            Assert.True(AdminCommands.TryParse("/sy settings " + tail, out var command, out var error), error);
            if (command.Copy) return string.Join("\n", Service.Listing(command.SettingsGroup));
            var bodies = new List<string>();
            var rows = Service.Execute(command, out var severity);
            CommandWire.SendLines(rows, "Settings", bodies.Add, severity: severity);
            var body = Assert.Single(bodies);
            Assert.InRange(Bytes(body).Length, 1, 1983);
            return body;
        }
    }
}
