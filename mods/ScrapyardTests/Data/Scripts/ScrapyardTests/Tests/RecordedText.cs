namespace Scrapyard.Tests
{
    /// <summary>
    /// A recorded text held line by line against the text a run gives. It reads no file, so
    /// the in-game cases and the unit tests compare the same way.
    /// </summary>
    public static class RecordedText
    {
        /// <summary>
        /// The index of the first line at which <paramref name="expected"/> and
        /// <paramref name="actual"/> differ, or -1 when they hold the same lines. They are
        /// compared to the end of the longer one; past its own end, the shorter one reads
        /// as <paramref name="end"/>, and null there differs from every line.
        /// </summary>
        public static int FirstDifference(string[] expected, string[] actual, string end)
        {
            for (int i = 0; i < expected.Length || i < actual.Length; i++)
            {
                string wanted = i < expected.Length ? expected[i] : end;
                string had = i < actual.Length ? actual[i] : end;
                if (wanted != had)
                    return i;
            }

            return -1;
        }
    }
}
