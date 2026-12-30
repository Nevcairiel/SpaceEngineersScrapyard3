using System;

namespace Scrapyard.Engine.Settings
{
    /// <summary>
    /// Notices a Save As. Files in world storage go by the name of the world at a load, with
    /// ':' as '-'. Save As leaves a ':' out of the new folder's name and saves the copy under
    /// that name, but the next save writes the name as it was typed. A load would then look
    /// for the settings in another folder, so the copy keeps the name of its folder.
    /// </summary>
    public sealed class SaveAsWatch
    {
        private string _folder, _name;
        private bool _moved, _saved;

        /// <param name="folder">The path of the world's folder at the load.</param>
        public SaveAsWatch(string folder)
        {
            _folder = Trimmed(folder);
        }

        /// <summary>To be called in every save. True when world storage is another world's from now on.</summary>
        public bool Saved(string folder, string name)
        {
            folder = Trimmed(folder);
            bool moved = !Same(folder, _folder);
            _folder = folder;
            _name = name;
            _moved |= moved;
            _saved = true;
            return moved;
        }

        /// <summary>
        /// The name that the world has to get, or null. To be called once Save As is through:
        /// it changes the name after its save. A plain save changes neither folder nor name,
        /// and a world whose name was made to differ from its folder keeps it.
        /// </summary>
        public string NewName(string name)
        {
            if (!_saved)
                return null;
            bool saveAs = _moved || name != _name;
            _saved = false;
            _moved = false;
            if (!saveAs || name == null)
                return null;
            string own = _folder.Substring(_folder.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            return own.Length == 0 || Same(name.Replace(':', '-'), own) ? null : own;
        }

        private static string Trimmed(string folder) => (folder ?? "").TrimEnd('\\', '/');

        private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
