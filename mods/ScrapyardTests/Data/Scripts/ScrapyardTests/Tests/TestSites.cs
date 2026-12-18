using VRageMath;

namespace Scrapyard.Tests
{
    /// <summary>
    /// The sites on the test planet that more than one case stands on, as directions from
    /// the planet's centre. A site that only one case uses stays in that case.
    /// example-clusters-planned and example-clusters-stand give theirs as numbers in tables
    /// of their own; three of those are the Farm, Truck and Split sites here.
    /// </summary>
    public static class TestSites
    {
        /// <summary>
        /// The first site of the recorded plans, where they plan the Farm (job 1) and the
        /// Paddock (job 11): pieces-stand, pin-export (which spawns no grid), farm-support,
        /// commands-spawn, clusters-tracked, and table-saved-first, which runs after all of
        /// them and leaves its Farm standing.
        /// </summary>
        public static readonly Vector3D Farm = new Vector3D(-0.752, 0.245, -0.036);

        /// <summary>
        /// A truck's site, where the recorded plans plan the Works (job 5): cluster-claimed,
        /// table-saved-first, which removes its truck again, and in the second session
        /// second-session-spawns, after both trucks are gone.
        /// </summary>
        public static readonly Vector3D Truck = new Vector3D(0.251, -0.073, 0.857);

        /// <summary>
        /// Where the recorded plans plan the Paddock (job 9): split-parts, split-custom-window
        /// and loot-interrupted; the split case says that loot-interrupted spawns there after
        /// it has cleared it.
        /// </summary>
        public static readonly Vector3D Split = new Vector3D(-0.934, 0.541, -0.384);

        /// <summary>
        /// The first of the loot cases' two sites, found on the test world, whose ground is
        /// rough: a spot near it takes a loot case's hangar. processing-clears, loot-world,
        /// loot-filled, loot-interrupted and loot-not-after-load-first; loot-world says that
        /// loot-filled spawns there after it has cleared it.
        /// </summary>
        public static readonly Vector3D LootFirst = new Vector3D(-0.611, 0.204, -0.297);

        /// <summary>
        /// The second of the loot cases' two sites, found as the first: loot-datapads,
        /// loot-filled and loot-interrupted; loot-datapads says that loot-filled spawns
        /// there after it has cleared it.
        /// </summary>
        public static readonly Vector3D LootSecond = new Vector3D(-0.802, 0.297, 0.204);
    }
}
