using System.IO;

namespace Scrapyard.UnitTests
{
    /// <summary>
    /// The text a test held against a recorded one, kept in a file beside the test assembly
    /// to be looked at and, if the change is meant, copied over the recorded text.
    /// </summary>
    public static class ActualText
    {
        /// <summary>
        /// Writes <paramref name="actual"/> to <paramref name="path"/> when it
        /// <paramref name="differs"/> from the recorded text, and removes the file there when
        /// it does not: a file left from an earlier run is never taken for this one's.
        /// </summary>
        public static void Keep(string path, string actual, bool differs)
        {
            if (differs)
                File.WriteAllText(path, actual);
            else
                File.Delete(path);
        }
    }
}
