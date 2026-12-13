using System;
using System.Collections.Generic;

namespace Scrapyard.Engine
{
    /// <summary>
    /// A draw by weight, shared by the theme pick and the loot roll's datapad stories. The pool
    /// pick keeps a calculation of its own, as it has a share of "nothing" past its entries.
    /// </summary>
    public static class Weights
    {
        /// <summary>
        /// One draw by weight among <paramref name="weights"/>, which is not empty and whose
        /// weights are above 0: the index of the one drawn. Exactly one number is drawn, also
        /// when only one weight is given. A draw falls on the first weight whose running sum
        /// lies strictly above it, so a draw exactly at the end of one's share falls on the
        /// next.
        /// </summary>
        public static int Draw(IList<double> weights, Random random)
        {
            // Summed in the order given: a sum of doubles in another order can round to
            // another total, and the draw would then fall elsewhere.
            double total = 0;
            for (int i = 0; i < weights.Count; i++)
                total += weights[i];

            double drawn = random.NextDouble() * total;
            double passed = 0;
            for (int i = 0; i < weights.Count - 1; i++)
            {
                passed += weights[i];
                if (drawn < passed)
                    return i;
            }

            // The last one takes the rest of the range, also a draw that rounding brings to
            // its top.
            return weights.Count - 1;
        }
    }
}
