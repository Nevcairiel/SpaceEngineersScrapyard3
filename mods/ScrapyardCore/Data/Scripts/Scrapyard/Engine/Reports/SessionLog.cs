using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Scrapyard.Engine.Reports
{
    // One game-thread writer per load. Opening the other slot never truncates the latest log.
    public sealed class SessionLog : IDisposable
    {
        public const int Limit = 4194304, Reserve = 524288, LineLimit = 8192;
        public const string A = "Scrapyard-A.log", B = "Scrapyard-B.log";
        private const string Prefix = "Scrapyard log ";
        private readonly Action<string> _game;
        private readonly List<string> _recent = new List<string>();
        private BinaryWriter _writer;
        private bool _dirty, _full, _closed, _warned;
        private long _tick, _flush;
        public bool Debug;
        public string Name { get; private set; }
        public string Problem { get; private set; }
        public int Bytes { get; private set; }
        public long Warnings { get; private set; }
        public long Omitted { get; private set; }
        public IEnumerable<string> Recent => _recent;

        public SessionLog(Action<string> game, Func<string, bool> exists, Func<string, BinaryReader> read,
            Func<string, BinaryWriter> write, DateTime start)
        {
            _game = game;
            try
            {
                long a = Generation(A, exists, read), b = Generation(B, exists, read);
                if ((a == b && a != 0) || Math.Max(a, b) == long.MaxValue) { Disable(); return; }
                Name = a == 0 ? A : b == 0 ? B : a <= b ? A : B;
                if ((Name == A ? a : b) == 0 && exists(Name)) { Disable(); return; }
                _writer = write(Name);
                WriteBytes(Encoding.UTF8.GetBytes(Prefix + (Math.Max(0, Math.Max(a, b)) + 1).ToString(CultureInfo.InvariantCulture)
                    + " " + start.ToString("o", CultureInfo.InvariantCulture) + "\n"));
                Flush();
            }
            catch (Exception) { Disable(); }
        }

        // Zero means absent, -1 a torn or invalid header. A read or close error is fatal.
        private static long Generation(string name, Func<string, bool> exists, Func<string, BinaryReader> read)
        {
            bool seen = exists(name);
            BinaryReader reader;
            try { reader = read(name); }
            catch (FileNotFoundException)
            {
                if (seen || exists(name)) throw;
                return 0;
            }
            byte[] data;
            using (reader) data = reader.ReadBytes(128);
            string header = Encoding.UTF8.GetString(data);
            int end = header.IndexOf('\n');
            if (end < 0 || !header.StartsWith(Prefix, StringComparison.Ordinal)) return -1;
            int space = header.IndexOf(' ', Prefix.Length);
            long generation;
            DateTime started;
            return space > Prefix.Length && space < end &&
                DateTime.TryParseExact(header.Substring(space + 1, end - space - 1), "o", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out started) && long.TryParse(header.Substring(Prefix.Length, space - Prefix.Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out generation) && generation > 0 ? generation : -1;
        }

        public void Update(long tick)
        {
            _tick = tick;
            if (_dirty && tick - _flush >= 300) Flush();
        }

        public void Game(string line)
        {
            try { _game(line); }
            catch (Exception) { }
        }

        // Existing service callbacks supply complete lines with fixed severity prefixes.
        public void Service(string line)
        {
            if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) ||
                line.StartsWith("Scrapyard: warning:", StringComparison.Ordinal)) Important(line);
            else if (Debug) Write(line, false);
        }

        public void Important(string line)
        {
            if (_closed) return;
            Game(line);
            bool error = line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) ||
                line.StartsWith("Scrapyard: ERROR ", StringComparison.Ordinal) ||
                line.StartsWith("Scrapyard: settings: ERROR ", StringComparison.Ordinal);
            if (line.StartsWith("Scrapyard: warning:", StringComparison.Ordinal))
            {
                Warnings++;
                if (_recent.Count == 32) _recent.RemoveAt(0);
                _recent.Add(ReportText.Safe(Commands.CommandWire.Fit(line, 512)));
            }
            Write(line, error);
        }

        private void Write(string line, bool error)
        {
            if (_closed) return;
            if (_writer == null || _full && !error) { Omitted++; return; }
            try
            {
                line = _tick.ToString(CultureInfo.InvariantCulture) + " " + line.Replace("\r", "\\r").Replace("\n", "\\n");
                var bytes = Encoding.UTF8.GetBytes(Commands.CommandWire.Fit(line, LineLimit - 1) + "\n");
                if (Bytes + bytes.Length > (error ? Limit - 96 : Limit - Reserve))
                {
                    Omitted++;
                    if (!_full || error)
                    {
                        _full = true;
                        Problem = error ? "World log full" : "World log limited to errors";
                        WriteBytes(Encoding.UTF8.GetBytes(Problem + "\n"));
                        Flush();
                        Warn();
                        if (error) CloseWriter();
                    }
                    return;
                }
                WriteBytes(bytes);
                if (error) Flush();
            }
            catch (Exception) { Disable(); }
        }

        private void WriteBytes(byte[] bytes)
        {
            _writer.Write(bytes);
            Bytes += bytes.Length;
            _dirty = true;
        }

        public void Flush()
        {
            if (_writer == null) return;
            try { _writer.Flush(); _flush = _tick; _dirty = false; }
            catch (Exception) { Disable(); }
        }

        private void Warn()
        {
            if (_warned) return;
            _warned = true;
            Game("Scrapyard: warning: " + Problem);
        }

        private void Disable()
        {
            Problem = "World log unavailable";
            CloseWriter();
            Warn();
        }

        private void CloseWriter()
        {
            var writer = _writer;
            _writer = null;
            _dirty = false;
            try { writer?.Dispose(); }
            catch (Exception) { Problem = "World log could not close"; Warn(); }
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            Flush();
            CloseWriter();
        }
    }
}
