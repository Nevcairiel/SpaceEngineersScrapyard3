using System;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Tracking;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Game;
using Scrapyard.Game.Prefabs;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // Use real prefab builders and the loaded, processed content as independent references.
    internal static class OriginalFrames
    {
        // A separate flat Farm reload exercises individual exported pins.
        // Leave the original Farm slots in place and use distinct clear sites behind it.
        private static readonly string[] Names = { "Water Tower #01", "Feed Trough", "Fence #01", "Fence #01" };

        private static MatrixD Relative(int i) => MatrixD.CreateTranslation(40 + 25 * i, 0, 40);

        private static string Key(int i) => (i == 1 ? "ScrapyardExampleAddOn/" : "ScrapyardExample/") + "(NPC-SY) " + Names[i];

        private static LivePiece Original(StructureDef def, MatrixD pose, string use)
        {
            var game = new GameData(ScrapyardSession.Prefabs);
            try
            {
                var main = game.ReadPrefab(def.Prefab).Grids[0];
                var grid = new LiveGrid { Id = 1, World = def.Piece.Grids[0].ToPiece * pose,
                    Name = def.Prefab };
                grid.Data.Large = main.Large;
                grid.Data.Static = main.Static;
                grid.Data.Blocks.AddRange(main.Blocks);
                LivePiece result;
                string error = LivePiece.Resolve(new LiveGroup { Hit = 1, Grids = { grid } }, use,
                    ScrapyardSession.Content, new ClusterTable(), out result);
                if (error != null) throw new InvalidOperationException(error);
                return result;
            }
            finally { game.FreePrefab(def.Prefab); }
        }

        public static string Slots()
        {
            var content = ScrapyardSession.Content;
            var hangar = content.Structures["ScrapyardExample/(NPC-SY) Hangar #01"];
            var from = Original(hangar, MatrixD.Identity, hangar.Key);
            var map = GroundMap.Current(Vector3D.Zero, Vector3D.Up, null);
            string slots = "";
            for (int i = 0; i < Names.Length; i++)
            {
                // Compare a plain fence measurement with the override on the next panel.
                var child = Original(content.Structures[Key(i)], Relative(i), i == 2 ? null : Key(i));
                var pin = MeasuredPin.Ground(from.Pose, child.Pose, map);
                if (pin.Failure != null) throw new InvalidOperationException(pin.Failure);
                slots += "<Slot Ref=\"" + Key(i) + "\">" + pin.Xml + "</Slot>\n";
            }
            return slots;
        }

        public static string Replay(ClusterPlan plan)
        {
            int index = 0;
            MatrixD inverse = MatrixD.Invert(plan.Pieces[0].World);
            foreach (var piece in plan.Pieces)
            {
                if (piece.Parent != 0 || index >= Names.Length || piece.Structure.Key != Key(index)) continue;
                MatrixD grid = piece.Structure.Piece.Grids[0].ToPiece;
                MatrixD placed = grid * piece.World * inverse;
                MatrixD wanted = grid * Relative(index);
                if (index == 2)
                {
                    if (Math.Abs(Vector3D.Dot(placed.Forward, wanted.Forward)) > .00001)
                        return "Expected a quarter turn on the unkeyed fence";
                }
                else
                {
                    var delta = placed.Translation - wanted.Translation;
                    if (delta.X * delta.X + delta.Z * delta.Z > .000001 ||
                        (placed.Forward - wanted.Forward).Length() > .00001 || (placed.Up - wanted.Up).Length() > .00001)
                        return "Planned grid pose changed for " + Names[index] + " by " + delta;
                    MyLog.Default.WriteLineAndConsole("ScrapyardTests: single-pin replay " + Names[index] + " grid delta " + delta);
                }
                index++;
            }
            return index == Names.Length ? null : "Expected four extra test slots, found " + index;
        }

        public static void Check()
        {
            Compare("ScrapyardExample", "Water Tower #01", 1.25);
            Compare("ScrapyardExampleAddOn", "Feed Trough", 1.25);
            Compare("ScrapyardExample", "Hangar #01", 1.25);
            Compare("ScrapyardExample", "Rail Bridge 1A", -1);
            Compare("ScrapyardExample", "Fence #01", -1);
        }

        private static void Compare(string mod, string shortName, double expected)
        {
            string name = "(NPC-SY) " + shortName;
            var content = ScrapyardSession.Content;
            var def = content.Structures[mod + "/" + name];
            var game = new GameData(ScrapyardSession.Prefabs);
            try
            {
                var file = game.ReadPrefab(name);
                var main = file.Grids[0];
                var grid = new LiveGrid { Id = 1, World = MatrixD.Identity, Name = name };
                grid.Data.Large = main.Large;
                grid.Data.Static = main.Static;
                grid.Data.Blocks.AddRange(main.Blocks);
                var group = new LiveGroup { Hit = 1, Grids = { grid } };
                var table = new ClusterTable();
                LivePiece raw, named;
                var error = LivePiece.Resolve(group, null, content, table, out raw);
                if (error != null) throw new InvalidOperationException(name + " original " + error);
                error = LivePiece.Resolve(group, def.Key, content, table, out named);
                if (error != null || named.Key != def.Key || named.Check == null || named.Check.Suggestion)
                    throw new InvalidOperationException(name + " match " + error);
                if (expected >= 0)
                {
                    LivePiece plain;
                    error = LivePiece.Resolve(group, null, content, table, out plain, suggest: true);
                    if (error != null || plain.Key != null || plain.Check == null ||
                        Math.Abs(plain.Check.Metres - expected) > .001)
                        throw new InvalidOperationException(name + " missing parent adjustment: " + plain?.Check?.Metres);
                }
                var saved = def.Piece.Grids[0];
                var before = saved.ToPiece * raw.World;
                var after = saved.ToPiece * named.World;
                double shift = Math.Sqrt(before.Translation.X * before.Translation.X + before.Translation.Z * before.Translation.Z);
                if (expected >= 0 && Math.Abs(shift - expected) > 0.001)
                    throw new InvalidOperationException(name + " unexpected baseline shift " + shift);
                if (shortName == "Rail Bridge 1A")
                {
                    if (named.Check.Groups != 4 || !named.Check.Different) throw new InvalidOperationException("Missing wagon warning");
                }
                else if (named.Check.Different || after.Translation.Length() > .001 ||
                    (after.Forward - Vector3D.Forward).Length() > .00001 || (after.Up - Vector3D.Up).Length() > .00001 ||
                    named.Check.Excluded != main.Blocks.Count - saved.Blocks || grid.Data.Blocks.Count != main.Blocks.Count)
                    throw new InvalidOperationException(name + " original, saved mismatch " + named.Check.Summary());
                if (shortName == "Fence #01" && Math.Abs(Vector3D.Dot(before.Forward, Vector3D.Forward)) > .00001)
                    throw new InvalidOperationException("Expected unkeyed fence quarter turn");
                // A copy of the spawned piece, without the helpers. Only the fence has a facing of its own.
                if (shortName != "Rail Bridge 1A")
                {
                    grid.Data.Blocks.Clear();
                    for (int i = 0; i < main.Blocks.Count; i++)
                        if (!saved.Removed.Contains(i)) grid.Data.Blocks.Add(main.Blocks[i]);
                    LivePiece clean;
                    error = LivePiece.Resolve(group, def.Key, content, table, out clean);
                    if (error != null) throw new InvalidOperationException(name + " stripped " + error);
                    var copy = saved.ToPiece * clean.World;
                    if (clean.Check.Excluded != 0 || clean.Check.Different || copy.Translation.Length() > .001 ||
                        (copy.Forward - Vector3D.Forward).Length() > .00001 || (copy.Up - Vector3D.Up).Length() > .00001)
                        throw new InvalidOperationException(name + " stripped, saved mismatch " + clean.Check.Summary());
                }
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection original " + name +
                    " excluded=" + named.Check.Excluded + " shift=" + shift + " remaining=" + after.Translation.Length());
            }
            finally { game.FreePrefab(name); }
        }
    }
}
