namespace Scrapyard.Engine.Planning
{
    /// <summary>Makes of a seed the number a generator is started with.</summary>
    /// <remarks>
    /// What System.Random gives depends on its seed in a straight line: started with 1, 2
    /// and 3 some of its draws are nearly the same, and clusters rolled from neighbouring
    /// seeds would look alike in places. So a seed is stirred first. This is the last step
    /// of MurmurHash3 for 32 bits; every seed gives another number.
    /// </remarks>
    public static class Seeds
    {
        public static int Mix(int seed)
        {
            unchecked
            {
                uint mixed = (uint)seed;
                mixed ^= mixed >> 16;
                mixed *= 0x85ebca6b;
                mixed ^= mixed >> 13;
                mixed *= 0xc2b2ae35;
                mixed ^= mixed >> 16;
                return (int)mixed;
            }
        }
    }
}
