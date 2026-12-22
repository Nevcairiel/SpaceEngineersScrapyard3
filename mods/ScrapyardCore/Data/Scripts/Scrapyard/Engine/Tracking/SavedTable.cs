using System;

namespace Scrapyard.Engine.Tracking
{
    /// <summary>The cluster table as the world keeps it between sessions: its text, under a world variable.</summary>
    public static class SavedTable
    {
        private const string LogPrefix = "Scrapyard: ";

        /// <summary>
        /// What the session stores the table's text under, a world variable. The game saves
        /// the variables in the world's Sandbox file (sbc), so the table is as old as the last save.
        /// </summary>
        public const string Variable = "Scrapyard.Table";

        /// <summary>A text that could not be read is kept under this, by the session that could not read it.</summary>
        public const string UnreadVariable = "Scrapyard.Table.Unread";

        // How much of a text that can't be read the log shows.
        private const int ShownCharacters = 200;

        /// <summary>
        /// The text of the world variable, for <see cref="Load"/>. A variable that is no text
        /// gives null and an error through <paramref name="log"/>, and is not
        /// <paramref name="read"/>. Null, for a world without the variable, gives null and is.
        /// </summary>
        public static string TextOf(object saved, Action<string> log, out bool read)
        {
            var text = saved as string;
            read = saved == null || text != null;
            if (!read)
            {
                Calls.Log(log, LogPrefix + "error: the saved cluster table " + Variable + " is no text but a " + saved.GetType().Name
                    + ". The engine starts with no clusters");
            }

            return text;
        }

        /// <summary>
        /// The table of a saved text, matched to the world that was loaded: the grids that
        /// are not in it are dropped, the claims are set, and the clusters left without what
        /// holds them have ended. Nothing hears of those ends: the table has no handler yet.
        /// <para>
        /// <paramref name="text"/> null: a world the engine was never saved in, an empty
        /// table and no message. The game keeps the world variables in one dictionary for
        /// the whole process and gives a new world, or a save without variables, the
        /// dictionary of the world before (read, <c>MyScriptManager.Init</c>); the session
        /// takes the engine's variables out of it when it unloads, so such a world gives
        /// null here too, not the table of another world.
        /// </para>
        /// <para>
        /// A text that can't be read, or a world whose <paramref name="inWorld"/> throws,
        /// gives an empty table, an error through <paramref name="log"/>, and the text in
        /// <paramref name="unread"/>, which is null otherwise. A <paramref name="claimed"/>
        /// that throws for a grid counts it as not claimed, with an error: the tracker asks
        /// every grid again in its first update. A log that throws loses the line, not the
        /// load. Never throws.
        /// </para>
        /// </summary>
        public static ClusterTable Load(string text, Func<long, bool> inWorld, Func<long, bool> claimed, Action<string> log, out string unread)
        {
            unread = null;
            if (text == null)
                return new ClusterTable();

            string error;
            string problem;
            ClusterTable table = TableText.Read(text, out error);
            if (table == null)
                problem = "can't be read (" + error + ")";
            else
            {
                // The world's answers are game calls.
                Func<long, bool> asked = entityId =>
                {
                    try
                    {
                        return claimed(entityId);
                    }
                    catch (Exception e)
                    {
                        Calls.Log(log, LogPrefix + "error: asking a saved grid for its owners failed: " + e);
                        return false;
                    }
                };

                try
                {
                    table.Loaded(inWorld, asked);
                    return table;
                }
                catch (Exception e)
                {
                    problem = "was read, but asking the loaded world for its grids failed (" + e + ")";
                }
            }

            unread = text;

            // On one line: the text's own line feeds are shown as \n.
            string start = text.Length <= ShownCharacters ? text : text.Substring(0, ShownCharacters);
            Calls.Log(log, LogPrefix + "error: the saved cluster table " + problem + "; " + text.Length + " characters, starting '"
                + start.Replace("\r", "\\r").Replace("\n", "\\n") + "'. The engine starts with no clusters; the old text is kept in the world as " + UnreadVariable);
            return new ClusterTable();
        }
    }
}
