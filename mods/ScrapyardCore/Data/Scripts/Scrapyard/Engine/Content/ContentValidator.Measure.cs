using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;

namespace Scrapyard.Engine.Content
{
    // Every structure's prefab is read and measured: what a piece needs to be placed.
    public static partial class ContentValidator
    {
        /// <summary>How far a dynamic grid of a static structure may reach below the ground before it is reported, in metres.</summary>
        public const float DynamicGridInGround = 0.05f;

        /// <summary>
        /// How deep a piece with a static grid is in the ground at least, at the lowest
        /// ground under it, in metres. The terrain is only known at samples, up to 5 m
        /// apart, and the ground between them can lie lower: without this the low edge could
        /// show a gap. The mesh a grid meets in the game was measured to follow the sampled
        /// ground within centimetres. This is the default for Spawn.StaticBurial.
        /// </summary>
        public const float StaticBurial = 0.5f;

        private sealed partial class Validation
        {
            // Warnings about a structure, held back until it is known whether it stays.
            private readonly List<KeyValuePair<StructureDef, string>> _structureWarnings = new List<KeyValuePair<StructureDef, string>>();

            // A structure whose prefab can't be measured is taken out. Each prefab is read
            // once, however many structures use it, and given back to the game at the end.
            public void MeasureStructures(IGameData game, float staticBurial)
            {
                var prefabs = new Dictionary<string, PrefabData>();
                var unreadable = new Dictionary<string, string>();

                // Every name the game was asked for: it may have loaded the file even when reading failed.
                var asked = new HashSet<string>();
                try
                {
                    foreach (StructureDef structure in new List<StructureDef>(_registry.Structures.Values))
                    {
                        string name = structure.Prefab;
                        var problems = new List<PieceProblem>();
                        bool exception = false;
                        try
                        {
                            PrefabData prefab;
                            if (!prefabs.TryGetValue(name, out prefab) && !unreadable.ContainsKey(name))
                            {
                                asked.Add(name);
                                try
                                {
                                    prefabs[name] = prefab = game.ReadPrefab(name);
                                }
                                catch (PrefabUnreadable e)
                                {
                                    unreadable[name] = e.Message.TrimEnd('.');
                                }
                            }

                            string why;
                            if (unreadable.TryGetValue(name, out why))
                                problems.Add(new PieceProblem { IsError = true, Text = "Prefab=\"" + name + "\": the prefab's file could not be read: " + why });
                            else if (prefab == null)
                                problems.Add(new PieceProblem { IsError = true, Text = "Prefab=\"" + name + "\": the game has no prefab with this name" });
                            else
                                MeasureWithPoses(prefab, structure, staticBurial, problems);
                        }
                        catch (Exception e)
                        {
                            // One prefab the code can't cope with costs its structures, not all content.
                            exception = true;
                            structure.Piece = null;
                            problems.Add(new PieceProblem { IsError = true, Text = "Prefab=\"" + name + "\": measuring the prefab failed unexpectedly: " + e });
                        }

                        foreach (PieceProblem problem in problems)
                        {
                            if (problem.IsError)
                            {
                                var issue = _log.Error(structure.At, problem.Text + ". The structure is not used, and neither is a pool entry for it");
                                if (exception || unreadable.ContainsKey(name))
                                    issue.Explanation = "Prefab could not be measured. Check the file and server log.";
                            }
                            else
                                _structureWarnings.Add(new KeyValuePair<StructureDef, string>(structure, problem.Text));
                        }

                        if (structure.Piece != null)
                        {
                            WarnAboutTheGround(structure);
                            continue;
                        }

                        // The error has said that the pool entries go too: not one more for each entry.
                        RemoveStructure(structure);
                        _told.Add(structure.Key + "\n" + structure.Mod);
                    }
                }
                finally
                {
                    foreach (string name in asked)
                    {
                        PrefabData prefab;
                        bool known = prefabs.TryGetValue(name, out prefab);
                        if (prefab != null)
                            _registry.PrefabsRead++;
                        if (prefab != null || !known)
                            game.FreePrefab(name);
                    }
                }
            }

            // The structure as built, and after it in each pose that turns it, from the same
            // prefab. Piece stays null after an error, also after one in a pose.
            private void MeasureWithPoses(PrefabData prefab, StructureDef structure, float staticBurial, List<PieceProblem> problems)
            {
                IList<ICollection<int>> removed = BlockRemoval.For(prefab, BlockRemoval.RulesOf(_registry, structure, set => set.RemoveBlocks));
                IList<ICollection<int>> cleared = BlockRemoval.For(prefab, BlockRemoval.RulesOf(_registry, structure, set => set.ClearInventories));

                // Before the poses, which take it over.
                structure.MinimumBurial = staticBurial;
                structure.Piece = PieceMeasurer.Measure(prefab, structure, removed, cleared, problems);
                if (structure.Piece == null)
                    return;

                foreach (PoseDef pose in structure.Poses)
                {
                    pose.Structure = structure;
                    if (!pose.Turned)
                        continue;

                    var found = new List<PieceProblem>();
                    pose.Structure = structure.Posed(pose);
                    pose.Structure.Piece = PieceMeasurer.Measure(prefab, pose.Structure, removed, cleared, found);
                    if (pose.Structure.Piece != null)
                        continue;

                    // Its warnings are about the prefab, and have been given for the structure.
                    foreach (PieceProblem problem in found)
                    {
                        if (problem.IsError)
                            problems.Add(new PieceProblem { IsError = true, Text = "pose " + pose.Number + ": " + problem.Text });
                    }

                    structure.Piece = null;
                    return;
                }
            }

            // A static piece is sunk into the ground and can't be lifted off it; a piece
            // without a static grid stands on the ground and can't be sunk.
            private void WarnAboutTheGround(StructureDef structure)
            {
                PieceMeasure piece = structure.Piece;
                string offset = "GroundOffset=\"" + structure.GroundOffset.ToString("0.#######", CultureInfo.InvariantCulture) + "\": ";

                if (!piece.HasStatic)
                {
                    if (structure.GroundOffsetIsOwn && structure.GroundOffset < 0)
                        Hold(structure, offset + "the structure has no static grid, so it can't be sunk into the ground; this has no effect");
                    return;
                }

                if (structure.GroundOffsetIsOwn && structure.GroundOffset > 0)
                    Hold(structure, offset + "the structure has a static grid, so it can't be lifted off the ground; this has no effect");

                WarnAboutDynamicGrids(structure, structure, "");
                foreach (PoseDef pose in structure.Poses)
                {
                    if (pose.Turned)
                        WarnAboutDynamicGrids(structure, pose.Structure, "pose " + pose.Number + ": ");
                }
            }

            // The ground pushes out any grid that isn't static. The planner looks at the small
            // ones where the piece stands, but not at the large ones: this is all that is said
            // about those.
            private void WarnAboutDynamicGrids(StructureDef structure, StructureDef posed, string which)
            {
                PieceMeasure piece = posed.Piece;

                // On flat ground the terrain lies as far above the footprint's bottom as the
                // piece is sunk: by its offset, and by what every static piece is buried at least.
                // In doubles, as the planner counts.
                double sunk = Math.Max(-(double)posed.GroundOffset, posed.MinimumBurial);
                double ground = piece.Box.Min.Y + sunk;
                double small = 0, large = 0;
                foreach (GridMeasure grid in piece.Grids)
                {
                    if (grid.Static || grid.Blocks == 0) continue;
                    double depth = ground - grid.Lowest;
                    if (grid.Large) large = Math.Max(large, depth);
                    else small = Math.Max(small, depth);
                }

                WarnAboutDepth(structure, which + "a small grid", small, sunk);
                WarnAboutDepth(structure, which + "a large dynamic grid", large, sunk);
            }

            private void WarnAboutDepth(StructureDef structure, string grid, double deepest, double sunk)
            {
                // With a little room for what the sums lose: a grid right at the limit is fine.
                if (deepest > DynamicGridInGround + 0.0001)
                {
                    Hold(structure, grid + " of this static structure reaches " + deepest.ToString("0.00", CultureInfo.InvariantCulture)
                        + " m below the ground on flat terrain, where the structure is sunk by " + sunk.ToString("0.##", CultureInfo.InvariantCulture) + " m");
                }
            }

            private void Hold(StructureDef structure, string text)
            {
                _structureWarnings.Add(new KeyValuePair<StructureDef, string>(structure, text));
            }

            // Only for a structure that is still used: what is wrong with one that went has been said.
            public void EmitStructureWarnings()
            {
                foreach (var warning in _structureWarnings)
                {
                    if (_registry.Structures.ContainsKey(warning.Key.Key))
                        _log.Warning(warning.Key.At, warning.Value);
                }
            }
        }
    }
}
