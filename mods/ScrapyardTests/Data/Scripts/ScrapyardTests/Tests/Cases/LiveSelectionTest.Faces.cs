using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Authoring;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // Which block a hit belongs to, on grids tilted against all world axes.
    public sealed partial class LiveSelectionTest
    {
        // Containers, programmable blocks and half-built containers. Each inner
        // cell has a neighbour of its own kind and of another one.
        private static readonly string[] Wall = { "CCPPH", "CCPHH", "PPCHH", "HHCPP", "HHCPC" };

        private static readonly Vector3I DoorAt = new Vector3I(1, 1, 0), PanelAt = new Vector3I(2, 1, 0);

        private static MyObjectBuilder_CubeGrid Tilted(MatrixD site, string name)
        {
            var forward = Vector3D.Normalize(new Vector3D(0.3, 0.5, 0.81));
            var up = Vector3D.Normalize(Vector3D.Cross(forward, new Vector3D(-0.7, 0.2, 0.4)));
            return new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large, DisplayName = name, IsStatic = true, CreatePhysics = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(site.Translation + site.Up * 35, forward, up)
            };
        }

        private void Faces(MatrixD site)
        {
            var grid = Tilted(site, "faces");
            for (int x = 0; x < 5; x++)
                for (int y = 0; y < 5; y++)
                {
                    char kind = Wall[y][x];
                    var block = kind == 'P'
                        ? LootCase.Block(typeof(MyObjectBuilder_MyProgrammableBlock), "LargeProgrammableBlock", new Vector3I(x, y, 0))
                        : LootCase.Block(typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", new Vector3I(x, y, 0));
                    if (kind == 'H') block.BuildPercent = block.IntegrityPercent = 0.4f;
                    grid.CubeBlocks.Add(block);
                    grid.CubeBlocks.Add(LootCase.Block(typeof(MyObjectBuilder_CubeBlock), "LargeBlockArmorBlock", new Vector3I(x, y, 1)));
                }
            Keep("faces", LootCase.Make(grid));
        }

        private void Doorway(MatrixD site)
        {
            var grid = Tilted(site, "door");
            for (int x = 0; x < 4; x++)
                grid.CubeBlocks.Add(LootCase.Block(typeof(MyObjectBuilder_CubeBlock), "LargeBlockArmorBlock", new Vector3I(x, 0, 0)));
            var door = (MyObjectBuilder_Door)LootCase.Block(typeof(MyObjectBuilder_Door), "", DoorAt);
            door.State = true;
            door.Opening = 1.2f;
            grid.CubeBlocks.Add(door);
            grid.CubeBlocks.Add(LootCase.Block(typeof(MyObjectBuilder_CubeBlock), "LargeArmorPanelLight", PanelAt));
            Keep("door", LootCase.Make(grid));
        }

        private void CheckFaces()
        {
            var grid = _grids["faces"];
            var frame = grid.WorldMatrix;
            var world = (SelectionWorld)_service.World;
            var wrong = new List<string>();
            int rays = 0;
            for (int i = 0; i < 90; i++)
            {
                var cell = new Vector3I(1 + i / 10 % 3, 1 + i / 30, 0);
                int spot = i % 5;
                double right = spot == 1 ? 0.4 : spot == 2 ? -0.4 : 0, up = spot == 3 ? 0.4 : spot == 4 ? -0.4 : 0;
                bool slanted = i % 10 >= 5;
                var face = grid.GridIntegerToWorld(cell) + (frame.Right * right + frame.Up * up + frame.Forward * 0.5) * grid.GridSize;
                var direction = slanted ? frame.Backward * Math.Cos(Math.PI / 6) + frame.Right * Math.Sin(Math.PI / 6) : frame.Backward;
                var ray = new SelectionRay(face - direction * 6, Vector3D.Normalize(direction));
                string at = cell + " " + Wall[cell.Y][cell.X] + " spot " + spot + (slanted ? " slanted" : "") + ": ";
                rays++;
                Vector3D end;
                IHitInfo hit = null;
                Require(ray.End(out end) && MyAPIGateway.Physics.CastRay(ray.Origin, end, out hit) && hit.HitEntity == grid, at + "missed the wall");
                // From the aim alone, so that the lookup is not its own judge.
                var local = Vector3D.Transform(hit.Position, grid.PositionComp.WorldMatrixNormalizedInv) / grid.GridSize - (Vector3D)cell;
                Require(local.Z < 0 && local.AbsMax() <= 0.5 + 0.02 / grid.GridSize, at + "hit beside the cell at " + local);

                LiveGroup group;
                var error = world.Pick(_owner, ray.Origin, end, out group);
                if (error != null || group.Cell != cell || group.Block != grid.GetCubeBlock(cell).BlockDefinition.Id.ToString())
                    wrong.Add(at + "Measure " + (error?.Detail ?? group.Cell + " " + group.Block));
                string preview = PickLoot(ray, false, cell), inspect = PickLoot(ray, true, cell);
                if (preview != null) wrong.Add(at + "Preview " + preview);
                if (inspect != (Wall[cell.Y][cell.X] == 'P' ? "Aim at an inventory block." : null)) wrong.Add(at + "Inspect " + inspect);
            }
            Require(wrong.Count == 0, wrong.Count + " wrong answers on " + rays + " clear hits, first " + string.Join("; ", wrong.GetRange(0, Math.Min(4, wrong.Count))));
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection " + rays + " hits on a tilted wall gave the aimed block");
        }

        // Null if Loot captured that cell, otherwise what it said.
        private string PickLoot(SelectionRay ray, bool inspect, Vector3I cell)
        {
            LootSnapshot scan;
            string failure = LootSnapshot.Capture(_service, _owner, new LootRead((SelectionWorld)_service.World, LootCase.IsPlayer),
                ray, inspect, inspect ? null : "BasicLoot", out scan);
            if (scan == null) return failure ?? "nothing";
            scan.Stop();
            return scan.Hit.Min == cell ? null : "gave " + scan.Hit.Min;
        }

        // The open leaf reaches into the cell of a thin panel. The aim is 12.5 cm in.
        private void CheckLeaf()
        {
            var grid = _grids["door"];
            var frame = grid.WorldMatrix;
            var edge = grid.GridIntegerToWorld(DoorAt) + frame.Right * (0.55 * grid.GridSize);
            foreach (var direction in new[] { frame.Forward, frame.Backward })
            {
                var ray = new SelectionRay(edge - direction * 5, direction);
                IHitInfo hit;
                Require(MyAPIGateway.Physics.CastRay(ray.Origin, edge, out hit) && hit.HitEntity != grid && !(hit.HitEntity is IMyCubeBlock),
                    "Expected a door leaf in front of the panel's cell");
                var local = Vector3D.Transform(hit.Position - hit.Normal * 0.005f, grid.PositionComp.WorldMatrixNormalizedInv);
                Vector3I cell;
                grid.FixTargetCube(out cell, (Vector3)(local / grid.GridSize));
                Require(cell == PanelAt, "Expected the leaf in the panel's cell, not " + cell);
                LiveGroup group;
                Vector3D end;
                ray.End(out end);
                var error = ((SelectionWorld)_service.World).Pick(_owner, ray.Origin, end, out group);
                Require(error == null && group.Cell == DoorAt, "The leaf gave " + (error?.Detail ?? group.Cell + " " + group.Block));
                string preview = PickLoot(ray, false, DoorAt);
                Require(preview == null, "Preview on the leaf " + preview);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection a door leaf in the next cell gave the door");
        }
    }
}
