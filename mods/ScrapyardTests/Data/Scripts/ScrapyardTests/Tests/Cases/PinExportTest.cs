using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Content;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>Farm job 1 with real builders, measured before physics. No grids are spawned.</summary>
    public sealed class PinExportTest : IGameTest
    {
        public string Name { get { return "pin-export"; } }
        public int TimeoutTicks { get { return 1200; } }

        private sealed class Flat : ITerrain
        {
            public double SampleStep { get { return GroundSamples.LargestStep; } }
            public Vector3D SurfaceAt(Vector3D p) { return new Vector3D(p.X, 0, p.Z); }
            public Vector3D UpAt(Vector3D point) { return Vector3D.Up; }
        }

        // The first four Pinned elements in the example file are, in order, the
        // wheelbarrow, dumpster, truck and roof load. Replace just those elements.
        private sealed class Overlay : IContentFiles
        {
            private readonly GameContentFiles _files = new GameContentFiles();
            public string ExtraSlots;
            public readonly string[] Pins = new string[4];
            public bool Applied;
            public IList<ContentMod> Mods { get { return _files.Mods; } }
            public bool Exists(ContentMod mod, string path) { return _files.Exists(mod, path); }
            public T FromXml<T>(string xml) { return _files.FromXml<T>(xml); }

            public string Read(ContentMod mod, string path)
            {
                string text = _files.Read(mod, path);
                if (mod.Name != "ScrapyardExample" || path != "Scrapyard/Structures.xml") return text;
                if (ExtraSlots != null)
                {
                    int end = text.IndexOf("</Structure>", StringComparison.Ordinal);
                    Applied = true;
                    return text.Insert(end, ExtraSlots);
                }
                int start = 0;
                foreach (string pin in Pins)
                {
                    int open = text.IndexOf("<Pinned", start, StringComparison.Ordinal);
                    int close = open < 0 ? -1 : text.IndexOf("</Pinned>", open, StringComparison.Ordinal);
                    if (close < 0) throw new InvalidOperationException("Missing example pin.");
                    text = text.Substring(0, open) + pin + text.Substring(close + "</Pinned>".Length);
                    start = open + pin.Length;
                }
                Applied = true;
                return text;
            }
        }

        private PlanetTerrain _planet;
        private Vector3D _centre, _site;
        private int _pass;
        private PlanJob _job;
        private ClusterPlan _original;
        private Overlay _overlay;

        public GameTestStatus Update(GameTestContext context)
        {
            if (_planet == null)
            {
                var planet = ClusterPlansTest.FindPlanet();
                if (planet == null) return Fail(context, "No test planet.");
                _planet = new PlanetTerrain(planet);
                _centre = planet.WorldMatrix.Translation;
                _site = _centre + Vector3D.Normalize(new Vector3D(-0.752, 0.245, -0.036)) * planet.AverageRadius;
            }

            // Flat, reloaded flat, shorthand flat, planet, reloaded planet.
            bool planetRun = _pass == 3 || _pass == 4;
            if (_pass == 5 && _job == null) _overlay = new Overlay { ExtraSlots = OriginalFrames.Slots() };
            bool original = _pass == 0 || _pass == 3;
            if (_job == null)
            {
                var registry = ScrapyardSession.Content;
                if (!original)
                {
                    _overlay.Applied = false;
                    if (_pass == 2) _overlay.Pins[0] = "<Pinned Yaw='90'><Offset x='0' y='3' z='5'/></Pinned>";
                    registry = ContentLoader.Load(_overlay, new GameData(ScrapyardSession.Prefabs));
                    if (!_overlay.Applied) return Fail(context, "The example overlay was skipped.");
                    foreach (var issue in registry.Log.Messages) return Fail(context, "Reload: " + issue);
                }
                var roll = ClusterRoll.Roll(registry, registry.Themes["ScrapyardExample/Farm"], _planet.Info, 110);
                if (roll == null) return Fail(context, "Farm did not roll.");
                _job = new PlanJob(roll, planetRun ? (ITerrain)_planet : new Flat(), planetRun ? _site : Vector3D.Zero);
            }
            if (_job.Step(64) == PlanState.Running) return GameTestStatus.Running;
            if (_job.State != PlanState.Planned) return Fail(context, _job.Rejection);
            var plan = _job.Plan;
            if (plan.Pieces.Count < 5) return Fail(context, "Missing Farm pieces.");
            string error = _pass == 5 ? OriginalFrames.Replay(plan) :
                original ? Export(plan, planetRun) : Compare(plan, planetRun);
            if (error != null) return Fail(context, error);
            _job = null;
            _pass++;
            return _pass == 6 ? GameTestStatus.Passed : GameTestStatus.Running;
        }

        private string Export(ClusterPlan plan, bool planetRun)
        {
            _original = plan;
            _overlay = new Overlay();
            var pieces = plan.Pieces;
            string[] names = { "Hangar #01", "Wheelbarrow", "Dumpster #01", "KCLang Truck #03", "Wheelbarrow" };
            int[] parents = { -1, 0, 0, 0, 3 };
            var poses = new PiecePose[5];
            for (int j = 0; j < poses.Length; j++)
            {
                var p = pieces[j];
                var def = p.Structure;
                if (def.Prefab != "(NPC-SY) " + names[j] || p.Parent != parents[j])
                    return "Expected Farm piece " + names[j];
                var grids = ScrapyardSession.Prefabs.Acquire(def.Prefab);
                if (grids == null) return "Missing prefab " + def.Prefab;
                try
                {
                    BuiltPiece built = PieceBuilder.Build(def, grids);
                    if (built.Failure != null) return built.Failure;
                    int index = built.PrefabIndex[built.Reference];
                    if (LivePiece.SpawnReference(def.Piece) != index || def.Piece.Grids[index].ToPiece != built.ReferenceToPiece) return "Reference mismatch for " + names[j];
                    poses[j] = new PiecePose(def.Piece, index, built.ReferenceToPiece * p.World);
                }
                finally { ScrapyardSession.Prefabs.Release(def.Prefab); }
            }

            var map = GroundMap.Standing(plan.Centre, plan.Up, planetRun ? (Vector3D?)_centre : null,
                pieces[0].Bottom - pieces[0].Structure.Piece.Box.Min.Y, pieces[2].Bottom - pieces[2].Structure.Piece.Box.Min.Y);
            Vector3D[] offsets = { Vector3D.Zero, new Vector3D(0, 3, 5), new Vector3D(-22, 0, -3),
                new Vector3D(-4, 3, 5), new Vector3D(0, 3.5, -3.25) };
            for (int j = 1; j < poses.Length; j++)
            {
                MeasuredPin result = j == 2 ? MeasuredPin.Ground(poses[0], poses[j], map)
                    : MeasuredPin.Fixed(poses[parents[j]], poses[j], poses[0]);
                if (result.Failure != null) return names[j] + " failed: " + result.Failure;
                _overlay.Pins[j - 1] = result.Xml;
                var pin = result.Placement;
                double error = (pin.Offset - offsets[j]).Length();
                if (!(error <= (j == 2 && planetRun ? 0.02 : 0.001))) return names[j] + " offset error " + error;
                if (j == 2)
                {
                    if (!pin.OnGround || Math.Abs(pin.Yaw - 90) > 0.00057) return "Dumpster yaw " + pin.Yaw;
                    if (planetRun) MyLog.Default.WriteLineAndConsole("ScrapyardTests: pin-export planet offset error "
                        + error.ToString("R", CultureInfo.InvariantCulture) + " m");
                }
                else if (pin.OnGround || !pin.Forward.HasValue || !pin.Up.HasValue
                    || (pin.Forward.Value - (j == 1 ? Vector3.Right : Vector3.Forward)).Length() > 1e-5
                    || (pin.Up.Value - Vector3.Up).Length() > 1e-5)
                    return names[j] + " fixed axes changed.";
            }
            return null;
        }

        private string Compare(ClusterPlan plan, bool planetRun)
        {
            for (int j = 0; j < 5; j++)
            {
                var a = _original.Pieces[j];
                var b = plan.Pieces[j];
                if (a.Structure.Key != b.Structure.Key || a.Parent != b.Parent || a.Kind != b.Kind)
                    return "Different placement after reload at " + j;
                bool sampled = j == 2 && planetRun;
                if ((a.Spot - b.Spot).Length() > (sampled ? 0.02 : 0.001)
                    || (Headings.Direction(a.Heading) - Headings.Direction(b.Heading)).Length() > 1e-5)
                    return "Map pose changed for " + a.Structure.Id;
                // Re-sampling the planet can change slope and elevation at a nearby spot.
                if (!sampled && ((a.World.Translation - b.World.Translation).Length() > 0.001
                    || (a.World.Forward - b.World.Forward).Length() > 1e-5 || (a.World.Up - b.World.Up).Length() > 1e-5))
                    return "World pose changed for " + a.Structure.Id;
            }
            return null;
        }

        private GameTestStatus Fail(GameTestContext context, string error)
        {
            context.Message = "Pass " + _pass + ": " + error;
            return GameTestStatus.Failed;
        }
    }
}
