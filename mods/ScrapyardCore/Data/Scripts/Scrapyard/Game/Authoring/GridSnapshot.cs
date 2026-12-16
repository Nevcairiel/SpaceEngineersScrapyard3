using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game.Prefabs;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed partial class SelectionWorld
    {
        // GetGrids visits every member. Retain one overflow entry to reject the whole read.
        internal sealed class Members : List<IMyCubeGrid>, ICollection<IMyCubeGrid>
        {
            void ICollection<IMyCubeGrid>.Add(IMyCubeGrid grid)
            {
                if (Count <= LivePiece.MaxGrids) Add(grid);
            }
        }

        private static string Snapshot(IMyCubeGrid picked, IHitInfo hit, Vector3D start, Vector3D end, out LiveGroup result)
        {
            result = null;
            if (picked == null || picked.MarkedForClose || picked.Closed) return "The selected grid is gone.";
            var link = picked.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (link == null) return "No mechanical group.";
            var members = link.GetGrids(new Members());
            if (members.Count > LivePiece.MaxGrids || !members.Contains(picked)) return "Missing group or more than 64 grids.";
            var group = new LiveGroup { Hit = picked.EntityId };
            var blocks = new List<IMySlimBlock>();
            int remaining = LivePiece.MaxBlocks;
            long cells = 1000000;
            foreach (var grid in members)
            {
                if (grid == null || grid.Closed || grid.MarkedForClose || !grid.InScene || grid.Physics == null
                    || !grid.Physics.Enabled || grid.GetGridGroup(GridLinkTypeEnum.Mechanical) != link)
                    return "An unavailable grid is part of the selection.";
                long x = (long)grid.Max.X - grid.Min.X + 1, y = (long)grid.Max.Y - grid.Min.Y + 1, z = (long)grid.Max.Z - grid.Min.Z + 1;
                if (x <= 0 || y <= 0 || z <= 0 || x > cells || y > cells / x || z > cells / (x * y))
                    return "The group spans more than one million cells.";
                cells -= x * y * z;
                blocks.Clear();
                grid.GetBlocks(blocks, b => blocks.Count <= remaining);
                if (blocks.Count == 0 || blocks.Count > remaining) return "Empty grid or more than 8192 blocks.";
                remaining -= blocks.Count;
                // The first physics hit has already identified this grid. The exact block
                // is optional evidence for measurement, never a guess at block ownership.
                if (grid == picked && hit != null)
                {
                    var selected = BlockAt(grid, blocks, hit, start, end);
                    if (selected != null && selected.CubeGrid == grid)
                    {
                        group.Cell = selected.Min;
                        group.Block = selected.BlockDefinition.Id.ToString();
                    }
                }
                var item = new LiveGrid
                {
                    Id = grid.EntityId, World = grid.WorldMatrix, Name = grid.DisplayName,
                    Linear = grid.Physics.LinearVelocity, Angular = grid.Physics.AngularVelocity
                };
                item.Data.Large = grid.GridSizeEnum == MyCubeSize.Large;
                item.Data.Static = grid.IsStatic;
                foreach (var block in blocks)
                {
                    var data = ReadBlock(block);
                    if (data == null) return "Unsupported live block geometry on grid " + grid.EntityId + ".";
                    item.Data.Blocks.Add(data);
                    if (SolidCube(block)) item.SolidCells.Add(block.Min);
                    if (block.FatBlock == null) continue;
                    var model = BoundingBoxD.CreateInvalid();
                    IncludeModel(ref model, block.FatBlock);
                    if (block.FatBlock is IMyWheel)
                    {
                        item.Wheels.Add(block.Min);
                        // Custom wheels can have arbitrary collision shapes.
                        // Keep their boxes. Stock tyres can extend beyond their
                        // cells, so retain the individual model around each hub.
                        var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                        if (definition.Context != null && definition.Context.IsBaseGame && data.Size.X == data.Size.Z)
                        {
                            item.RoundWheels.Add(block.Min, model);
                            continue;
                        }
                    }
                    item.AddModel(data, model);
                }
                group.Grids.Add(item);
            }
            result = group;
            return null;
        }

        private static bool SolidCube(IMySlimBlock block)
        {
            var definition = block.BlockDefinition as MyCubeBlockDefinition;
            return definition != null && definition.HasPhysics && definition.BlockTopology == MyBlockTopology.Cube &&
                definition.CubeDefinition != null && definition.CubeDefinition.CubeTopology == MyCubeTopology.Box;
        }

        private static void IncludeModel(ref BoundingBoxD bounds, IMyCubeBlock block)
        {
            var model = block.LocalAABB;
            var local = new BoundingBoxD(model.Min, model.Max);
            MatrixD transform = block.LocalMatrix;
            for (int i = 0; i < 8; i++) bounds.Include(Vector3D.Transform(local.GetCorner(i), transform));
        }

        private static IMySlimBlock BlockAt(IMyCubeGrid grid, List<IMySlimBlock> blocks, IHitInfo hit, Vector3D start, Vector3D end)
        {
            var direct = hit.HitEntity as IMyCubeBlock;
            if (direct != null) return direct.CubeGrid == grid ? direct.SlimBlock : null;
            if (blocks.Count == 1) return blocks[0];
            var candidate = grid.GetCubeBlock(grid.WorldToGridInteger(hit.Position - hit.Normal * 0.01f));
            if (candidate == null) return null;
            var line = new LineD(start, end);
            IMySlimBlock exact;
            double distance;
            if (!grid.GetLineIntersectionExactAll(ref line, out distance, out exact).HasValue || exact != candidate
                || !(Math.Abs(distance - (hit.Position - start).Length()) <= 0.02)) return null;

            // Both lookups can use the same nudged cell. A nearby model, especially
            // a wheel projecting into a neighbouring block, makes that insufficient.
            foreach (var block in blocks)
            {
                if (block == candidate || block.FatBlock == null) continue;
                if (SelectionRay.Competes(block.FatBlock.WorldAABB, hit.Position,
                    block.FatBlock is IMyWheel ? grid.GridSize : 0)) return null;
            }
            return candidate;
        }

        private static BlockData ReadBlock(IMySlimBlock block)
        {
            var definition = block.BlockDefinition as MyCubeBlockDefinition;
            if (definition == null) return null;
            var data = new BlockData
            {
                Min = block.Min, Size = definition.Size,
                Forward = block.Orientation.Forward, Up = block.Orientation.Up,
                Type = GameData.TypeName(definition.Id.TypeId.ToString()), Subtype = definition.Id.SubtypeName ?? ""
            };
            if (GridBoxes.CellsAsTurned(data) != block.Max - block.Min + Vector3I.One) return null;
            var fat = block.FatBlock;
            // The displayed name can be generated. Match the exact name a blueprint saves.
            // Copying a loaded projector would also clone and remap its projected grids.
            var terminal = fat is IMyTerminalBlock ? block.GetObjectBuilder(false) as MyObjectBuilder_TerminalBlock : null;
            if (terminal != null && !string.IsNullOrEmpty(terminal.CustomName)) data.Name = terminal.CustomName;
            if (fat is IMyRemoteControl)
            {
                var remote = terminal as MyObjectBuilder_RemoteControl;
                if (remote == null) return null;
                data.Role = BlockRole.RemoteControl;
                data.Main = remote.IsMainRemoteControl;
            }
            else if (fat is IMyCockpit)
            {
                data.Role = BlockRole.Cockpit;
                data.Functional = fat.IsFunctional;
                data.Main = ((IMyCockpit)fat).IsMainCockpit;
                var controller = definition as MyShipControllerDefinition;
                data.ShipControl = controller != null && controller.EnableShipControl;
            }
            else if (fat is IMyFlightMovementBlock) data.Role = BlockRole.FlightMovement;
            return data;
        }
    }
}
