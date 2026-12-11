using System;

namespace Scrapyard.Engine
{
    /// <summary>Calls that are all made, whatever one of them throws.</summary>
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
    }
}
