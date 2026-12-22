using System;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.ModAPI;

namespace ScrapyardTestHost
{
    /// <summary>
    /// What the core left behind once its session was unloaded. Asked from here and not from
    /// a mod, as no code of a mod runs after the last component's unload.
    /// </summary>
    internal static class AfterUnload
    {
        private const string SessionType = "Scrapyard.Game.ScrapyardSession";

        // Both of the core's world variables start with it.
        private const string VariablePrefix = "Scrapyard.";

        /// <summary>One line that says what is left, or null when nothing is.</summary>
        /// <param name="unloaded">
        /// Whether the game raised <c>MySession.OnUnloaded</c>, near the end of the unload.
        /// <c>MySession.Static</c> can't be asked: the game keeps it when it exits.
        /// </param>
        public static string WhatIsLeft(bool unloaded)
        {
            var left = new List<string>();
            if (!unloaded)
                left.Add("the game did not finish unloading its session");

            int sessions = 0;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(SessionType, false);
                if (type == null)
                    continue;

                sessions++;
                int looked = 0;
                foreach (PropertyInfo property in type.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (property.PropertyType.IsValueType)
                        continue;
                    looked++;
                    if (property.GetValue(null) != null)
                        left.Add(property.Name + " is still set");
                }

                if (looked == 0)
                    left.Add(SessionType + " has no static property to look at");
            }

            if (sessions == 0)
                left.Add("no assembly has " + SessionType);

            if (MyAPIUtilities.Static == null)
                left.Add("the world's variables can't be read");
            else
            {
                foreach (string name in MyAPIUtilities.Static.Variables.Keys)
                {
                    if (name.StartsWith(VariablePrefix, StringComparison.Ordinal))
                        left.Add("the variable " + name + " is still there");
                }
            }

            return left.Count == 0 ? null : string.Join("; ", left);
        }
    }
}
