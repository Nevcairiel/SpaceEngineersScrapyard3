using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Input;
using VRage.ModAPI;
using VRage.Utils;

namespace Scrapyard.Game.Authoring
{
    // Observe independently of equip, screen visibility and active tool. The
    // native clipboard can close a grid before the session sees the click.
    internal sealed class PasteObserver
    {
        private readonly ToolControls _tool;
        private readonly HashSet<IMyEntity> _grids = new HashSet<IMyEntity>();
        private readonly List<IMyEntity> _projected = new List<IMyEntity>();
        private bool _added;
        private static readonly MyStringId[] Entry = {
            MyStringId.GetOrCompute("COPY_OBJECT"), MyStringId.GetOrCompute("COPY_OBJECT_DETACHED"),
            MyStringId.GetOrCompute("COPY_OBJECT_MAGNETIC_LOCKS"), MyStringId.GetOrCompute("PASTE_OBJECT"),
            MyStringId.GetOrCompute("CUT_OBJECT"), MyStringId.GetOrCompute("CUT_OBJECT_DETACHED"),
            MyStringId.GetOrCompute("CUT_OBJECT_MAGNETIC_LOCKS")
        };
        private static readonly MyStringId Slot = MyStringId.GetOrCompute("SLOT0");

        public PasteObserver(ToolControls tool) { _tool = tool; }

        public void Start()
        {
            var entities = MyAPIGateway.Entities;
            entities.OnEntityAdd += Added;
            entities.OnEntityRemove += Removed;
            var initial = new HashSet<IMyEntity>();
            entities.GetEntities(initial, Candidate);
            foreach (var grid in initial) Added(grid);
        }

        private static bool Candidate(IMyEntity entity)
        {
            var grid = entity as MyCubeGrid;
            return grid != null && grid.IsPreview && grid.Projector == null;
        }

        private void Added(IMyEntity grid)
        {
            try
            {
                if (!Candidate(grid) || !_grids.Add(grid)) return;
                _added = true;
                _tool.PreviewStarting();
                grid.OnMarkForClose += Closing;
            }
            catch (Exception) { _tool.TrackingFault(); }
        }

        private void Closing(IMyEntity grid)
        {
            if (_grids.Contains(grid)) _tool.PreviewStarting();
        }

        private void Removed(IMyEntity grid)
        {
            try
            {
                if (!_grids.Remove(grid)) return;
                grid.OnMarkForClose -= Closing;
                _tool.PreviewChanged(_grids.Count != 0, ((MyCubeGrid)grid).Projector == null);
            }
            catch (Exception) { _tool.TrackingFault(); }
        }

        public bool Observe()
        {
            // MyProjectorBase assigns Projector after MyEntities.Add, in the
            // activation callback. Reclassify before the next input sample.
            if (_added)
            {
                foreach (var grid in _grids)
                    if (((MyCubeGrid)grid).Projector != null) _projected.Add(grid);
                foreach (var grid in _projected)
                {
                    _grids.Remove(grid);
                    grid.OnMarkForClose -= Closing;
                }
                _projected.Clear();
                _added = false;
                _tool.PreviewChanged(_grids.Count != 0, _grids.Count != 0);
            }

            var input = MyAPIGateway.Input;
            var gui = MyAPIGateway.Gui;
            if (gui.ChatEntryVisible || gui.IsCursorVisible || !string.IsNullOrEmpty(gui.ActiveGamePlayScreen))
                return false;
            foreach (var action in Entry)
                if (input.IsNewGameControlPressed(action))
                {
                    _tool.PasteEntry();
                    break;
                }
            bool dismissing = input.IsNewKeyPressed(MyKeys.Escape) || input.IsNewGameControlPressed(Slot);
            if (dismissing) _tool.PasteDismissed();
            return dismissing;
        }

        public void Unload()
        {
            var entities = MyAPIGateway.Entities;
            entities.OnEntityAdd -= Added;
            entities.OnEntityRemove -= Removed;
            foreach (var grid in _grids) grid.OnMarkForClose -= Closing;
            _grids.Clear();
        }
    }
}
