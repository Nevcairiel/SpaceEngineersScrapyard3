using System.Collections.Generic;

namespace Scrapyard.Engine.Content
{
    public enum ContentSeverity
    {
        Warning,
        Error,
    }

    /// <summary>One thing the loader has to say about a mod's content.</summary>
    public sealed class ContentMessage
    {
        public ContentSeverity Severity;

        /// <summary>The mod's manifest id, or its name while the id isn't known.</summary>
        public string Mod;

        /// <summary>The file's path in the mod. Null when the message is about no single file.</summary>
        public string File;

        /// <summary>The line in the file, counted from 1. 0 when it isn't known.</summary>
        public int Line;

        /// <summary>The kind of item, such as "Pool". Null when the message is about the file.</summary>
        public string Kind;

        /// <summary>The item's id. Null when it has none.</summary>
        public string Id;

        public string Text;

        // Leave the original diagnostic in the server log. Reports can carry a
        // safer explanation and the field data lost in a fallback message.
        internal string Explanation, Field, Input;
        internal bool OwnerCheck, EmptyExtension;
        internal string Detail, Remedy;
        public string ReportText => Explanation ?? Text;

        /// <summary>For example: ERROR Scrapyard: Scrapyard/Themes.xml(12): Theme 'Farm': no anchor</summary>
        public override string ToString()
        {
            string result = (Severity == ContentSeverity.Error ? "ERROR " : "WARNING ") + Mod + ": ";
            if (File != null)
                result += File + (Line > 0 ? "(" + Line + ")" : "") + ": ";
            if (Kind != null)
                result += Kind + (Id != null ? " '" + Id + "'" : "") + ": ";
            return result + Text;
        }
    }

    /// <summary>Collects the messages of one content load, in the order they came up.</summary>
    public sealed class ContentLog
    {
        private readonly List<ContentMessage> _messages = new List<ContentMessage>();

        public IList<ContentMessage> Messages
        {
            get { return _messages; }
        }

        public int ErrorCount { get; private set; }

        public int WarningCount { get; private set; }

        public ContentMessage Error(string mod, string file, string kind, string id, string text, int line = 0)
        {
            ErrorCount++;
            return Add(ContentSeverity.Error, mod, file, kind, id, text, line);
        }

        public ContentMessage Warning(string mod, string file, string kind, string id, string text, int line = 0)
        {
            WarningCount++;
            return Add(ContentSeverity.Warning, mod, file, kind, id, text, line);
        }

        public ContentMessage Error(Where at, string text)
        {
            return Error(at.Mod, at.File, at.Kind, at.Id, text);
        }

        public ContentMessage Warning(Where at, string text)
        {
            return Warning(at.Mod, at.File, at.Kind, at.Id, text);
        }

        /// <summary>Takes over the messages of another log, in their order.</summary>
        public void Add(ContentLog other)
        {
            _messages.AddRange(other._messages);
            ErrorCount += other.ErrorCount;
            WarningCount += other.WarningCount;
        }

        private ContentMessage Add(ContentSeverity severity, string mod, string file, string kind, string id, string text, int line)
        {
            var message = new ContentMessage
            {
                Severity = severity,
                Mod = mod,
                File = file,
                Line = line,
                Kind = kind,
                Id = id,
                Text = text,
            };
            _messages.Add(message);
            return message;
        }
    }
}
