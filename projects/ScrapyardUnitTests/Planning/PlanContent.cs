using System.Text;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>A registry for planner tests, put together by hand: structures, pools, slots and themes of one mod.</summary>
    public sealed class PlanContent
    {
        public const string Mod = "T";

        public static readonly PlanetInfo EarthLike = new PlanetInfo { Generator = "EarthLike", HasAtmosphere = true };
        public static readonly PlanetInfo Moon = new PlanetInfo { Generator = "Moon", HasAtmosphere = false };

        public readonly ContentRegistry Registry = new ContentRegistry(new ContentLog());

        public static string Key(string id)
        {
            return ContentIds.Key(Mod, id);
        }

        /// <summary>A structure under this id; a static 10 × 4 × 10 box unless a builder is given.</summary>
        public StructureDef Structure(string id, PlanBuilder builder = null, params SlotDef[] slots)
        {
            StructureDef structure = (builder ?? PlanBuilder.Box(10, 4, 10).Static()).Build();
            structure.Mod = Mod;
            structure.Id = id;
            structure.Slots.AddRange(slots);
            Registry.Structures.Add(structure.Key, structure);
            return structure;
        }

        /// <summary>
        /// A structure of 10 × 4 × 10 that can lie in these poses. A turned one is a piece of
        /// its own, higher by 10 m for each number, with the same slots.
        /// </summary>
        public StructureDef Posed(string id, params PoseDef[] poses)
        {
            StructureDef structure = Structure(id);
            for (int i = 0; i < poses.Length; i++)
            {
                poses[i].Number = i + 1;
                poses[i].Structure = structure;
                if (poses[i].Turned)
                {
                    StructureDef posed = PlanBuilder.Box(10, 4 + 10 * (i + 1), 30).Static().Build();
                    posed.Mod = Mod;
                    posed.Id = id;
                    posed.Slots = structure.Slots;
                    posed.Pose = poses[i];
                    poses[i].Structure = posed;
                }

                structure.Poses.Add(poses[i]);
            }

            return structure;
        }

        public PoolDef Pool(string id, float nothingWeight, params PoolEntry[] entries)
        {
            var pool = new PoolDef { Mod = Mod, Id = id, NothingWeight = nothingWeight };
            pool.Entries.AddRange(entries);
            Registry.Pools.Add(pool.Key, pool);
            return pool;
        }

        public ThemeDef Theme(string id, SlotDef anchor, params SlotDef[] slots)
        {
            var theme = new ThemeDef { Mod = Mod, Id = id, Anchor = anchor };
            theme.Slots.AddRange(slots);
            Registry.Themes.Add(theme.Key, theme);
            return theme;
        }

        /// <summary>An entry naming a structure or pool of this content.</summary>
        public static PoolEntry Entry(string id, float weight = 1, ConditionSet conditions = null)
        {
            return new PoolEntry { Ref = Key(id), Mod = Mod, ExplicitWeight = true, Weight = weight, Conditions = conditions };
        }

        /// <summary>An entry without a written weight.</summary>
        public static PoolEntry Unweighted(string id, ConditionSet conditions = null)
        {
            return new PoolEntry { Ref = Key(id), Mod = Mod, Conditions = conditions };
        }

        /// <summary>A slot naming a structure or pool of this content. Without a placement it is an anchor's.</summary>
        public static SlotDef Slot(string id, Placement placement = null, int min = 1, int max = 1, float chance = 1, ConditionSet conditions = null,
            float spacing = 0, bool required = false)
        {
            return new SlotDef
            {
                Mod = Mod,
                Ref = Key(id),
                Placement = placement,
                Count = new IntRange(min, max),
                Chance = chance,
                Conditions = conditions,
                Spacing = spacing,
                Required = required,
            };
        }

        public static ScatterPlacement Scatter(double min, double max)
        {
            return new ScatterPlacement { Distance = new FloatRange(min, max) };
        }

        public static PinnedPlacement Pinned(float x, float y, float z, bool onGround = false)
        {
            return new PinnedPlacement { Offset = new Vector3(x, y, z), OnGround = onGround };
        }

        /// <summary>A line whose first piece is scattered at this distance from the parent.</summary>
        public static LinePlacement Line(double min, double max, double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Distance = new FloatRange(min, max), Gap = new FloatRange(gapMin, gapMax) };
        }

        /// <summary>An anchor's line: its first piece stands on the site.</summary>
        public static LinePlacement AnchorLine(double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Gap = new FloatRange(gapMin, gapMax) };
        }

        public static ConditionSet Only(params string[] planets)
        {
            var set = new ConditionSet();
            set.AllowedPlanets.AddRange(planets);
            return set;
        }

        /// <summary>A rolled cluster as text: its seeds, then slot by slot what was rolled, a gap in a line as "-".</summary>
        public static string Print(RolledCluster rolled)
        {
            if (rolled == null)
                return "null";

            var text = new StringBuilder();
            text.Append("seed ").Append(rolled.Seed).Append(" plan ").Append(rolled.PlanSeed).Append(" loot ").Append(rolled.LootSeed).Append('\n');
            Print(text, rolled.Anchor, "anchor ", "");
            foreach (RolledSlot slot in rolled.Slots)
                Print(text, slot, "slot ", "");
            return text.ToString();
        }

        /// <summary>The theme's slots only, as <see cref="Print(RolledCluster)"/> writes them.</summary>
        public static string PrintSlots(RolledCluster rolled)
        {
            var text = new StringBuilder();
            foreach (RolledSlot slot in rolled.Slots)
                Print(text, slot, "slot ", "");
            return text.ToString();
        }

        private static void Print(StringBuilder text, RolledSlot slot, string word, string indent)
        {
            text.Append(indent).Append(word).Append(slot.Slot.Ref).Append('\n');
            foreach (RolledPiece piece in slot.Pieces)
            {
                text.Append(indent).Append("  ").Append(piece.Structure == null ? "-" : piece.Structure.Id).Append('\n');
                foreach (RolledSlot own in piece.Slots)
                    Print(text, own, "slot ", indent + "    ");
            }
        }
    }
}
