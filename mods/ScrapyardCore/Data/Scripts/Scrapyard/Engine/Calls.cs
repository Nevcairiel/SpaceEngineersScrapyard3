using System;

namespace Scrapyard.Engine
{
    /// <summary>
    /// Calls that one that throws does not cut short: <see cref="Each"/> still makes the
    /// others, and <see cref="Log"/> loses only the line.
    /// </summary>
    public static class Calls
    {
        /// <summary>
        /// Calls <paramref name="call"/> once with each index from 0 to
        /// <paramref name="count"/> - 1, in that order, also after one of them threw. The
        /// first exception then leaves this method as it was thrown, with its own stack;
        /// what a later call throws is lost.
        /// </summary>
        public static void Each(int count, Action<int> call)
        {
            int i = 0;
            try
            {
                for (; i < count; i++)
                    call(i);
            }
            finally
            {
                // Reached with i below count only when call(i) threw. The rest are called,
                // and what they throw is dropped, as the first exception is on its way out.
                for (i++; i < count; i++)
                {
                    try
                    {
                        call(i);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// Writes <paramref name="line"/> to <paramref name="log"/>. A log that is missing
        /// or throws loses the line and nothing else: whoever writes goes on as if it had
        /// been written, so this never throws.
        /// </summary>
        public static void Log(Action<string> log, string line)
        {
            try
            {
                if (log != null)
                    log(line);
            }
            catch (Exception)
            {
            }
        }
    }
}
