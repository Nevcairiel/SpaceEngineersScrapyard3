using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum MeasureAction : byte { From = 1, Auto, Fixed, Ground, Clear }
    public enum MeasureReason : byte { None, Explicit, Static, Floor, Terrain }

    public sealed class MeasureRequest
    {
        public Guid Connection, Id;
        public long Number, Generation;
        public MeasureAction Action;
        public SelectionRay Ray;
        public string Use;
        // The grid that Use is meant for, or 0. Any other target is refused.
        public long Expect;
        public bool Child => Action == MeasureAction.Auto || Action == MeasureAction.Ground || Action == MeasureAction.Fixed;

        public bool Valid()
        {
            if (Id == Guid.Empty || Number <= 0 || (Child ? Generation <= 0 : Generation != 0)) return false;
            if (Action == MeasureAction.Clear)
                return Use == null && Expect == 0 && Ray.Origin == Vector3D.Zero && Ray.Direction == Vector3D.Zero;
            Vector3D end;
            return (Child || Action == MeasureAction.From) && Ray.End(out end) &&
                (Use == null ? Expect == 0 : Text(Use, 1024));
        }

        internal static bool Text(string value, int bytes)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > bytes || value.IndexOf('\0') >= 0) return false;
            try { return ReportWire.Utf8.GetByteCount(value) <= bytes; }
            catch (ArgumentException) { return false; }
        }
    }

    // Only the confirmed identities and display data survive a request. No world objects.
    public sealed class MeasureRole
    {
        public MeasureDrawing Drawing;
        public FrameCheck Check;
        public long Hit, Reference, Cluster;
        public Vector3I? Cell;
        public int Piece, Component, Count, Grids, Groups;
        public string Owner, Key, HitName, ReferenceName, Block, Warning;
        public FrameSource Source;
        public FrameNotice Notice;
        public bool Moving, RequiresGround, HasPoses;
        public FrameProblem Problem;
        public bool FrameIssue => Problem != FrameProblem.None;
        public string FrameAdvice => Problem == FrameProblem.Controls ? "Controls disagree. Set Up and Forward." :
            Problem == FrameProblem.Pivot ? "Pivot outside bounds. Check pivot axes." :
            Problem == FrameProblem.Other ? "Check the live frame before exporting." : null;
        public bool Part => Source == FrameSource.PrefabGroup;
        // The definition to measure this build with again: the one in use, or the one its name suggests.
        internal string Definition => Check?.Suggestion == true ? Check.Hint :
            Source == FrameSource.LiveOverride ? Key : null;

        public static MeasureRole Capture(LivePiece piece)
        {
            return new MeasureRole
            {
                Drawing = MeasureDrawing.Capture(piece), Check = piece.Check, Problem = piece.Problem,
                Hit = piece.Hit, Reference = piece.Reference, Cell = piece.Cell, Cluster = piece.Cluster,
                Piece = piece.Piece, Component = piece.Component, Count = piece.Count,
                Grids = piece.PrefabGrids, Groups = piece.PrefabGroups, Owner = piece.OwnerKey, Key = piece.Key,
                HitName = Label(piece.HitName), ReferenceName = Label(piece.ReferenceName), Block = piece.Block,
                Source = piece.Source, Notice = piece.Notice, Moving = piece.Moving,
                RequiresGround = piece.Pose.RequiresGround, HasPoses = piece.HasPoses, Warning = piece.Warning
            };
        }

        private static string Label(string text) => string.IsNullOrWhiteSpace(text) ? "(unnamed)" : text;

        public bool Same(MeasureRole other)
        {
            return other != null && Hit == other.Hit && Reference == other.Reference && Cell == other.Cell && Block == other.Block &&
                Cluster == other.Cluster && Piece == other.Piece && Component == other.Component &&
                Count == other.Count && Source == other.Source && Owner == other.Owner && Key == other.Key &&
                Grids == other.Grids && Groups == other.Groups;
        }

        // A pick and its frame can be on different grids of the same group.
        // Two components of one tracked piece can be inspected, but at most one is its base.
        public bool SeparateFrom(MeasureRole other)
        {
            if (Hit == other.Hit || Hit == other.Reference || Reference == other.Hit || Reference == other.Reference)
                return false;
            if (Cluster == 0 || Cluster != other.Cluster || Piece != other.Piece) return true;
            if ((!Part && !other.Part) || Owner != other.Owner || Component == other.Component ||
                Groups != other.Groups || Grids != other.Grids || Groups < 2) return false;
            // Each component has at least one surviving grid. Two parts still need a base.
            int remaining = Grids - Count - other.Count;
            return Groups == 2 ? remaining == 0 && !(Part && other.Part) : remaining >= Groups - 2;
        }

        public bool Valid()
        {
            if (Problem > FrameProblem.Other || FrameIssue && Source == FrameSource.Tracked ||
                HasPoses && Source != FrameSource.Tracked) return false;
            if (Check != null && (!Check.Valid() || Source != (Check.Suggestion ? FrameSource.Live : FrameSource.LiveOverride)))
                return false;
            if (Hit == 0 || Reference == 0 || Count < 1 || Count > LivePiece.MaxGrids ||
                (Hit != Reference && Count == 1) || !MeasureRequest.Text(HitName, 512) ||
                !MeasureRequest.Text(ReferenceName, 512) ||
                (Cell.HasValue ? !MeasureRequest.Text(Block, 512) : Block != null) ||
                (Key != null && !MeasureRequest.Text(Key, 1024)) ||
                (Notice == FrameNotice.None ? Warning != null : !MeasureRequest.Text(Warning, 1024))) return false;
            if (Source == FrameSource.Live || Source == FrameSource.LiveOverride)
                return Owner == null && (Key != null) == (Source == FrameSource.LiveOverride) &&
                    Cluster == 0 && Piece == 0 && Grids == 0 && Groups == 0 && Component == -1 &&
                    Notice == FrameNotice.LiveHelpers;
            if (!MeasureRequest.Text(Owner, 1024) || Cluster <= 0 || Piece < 0 || Grids < Count ||
                Groups < 0 || Groups > Grids || (Groups == 0 ? Component != -1 : Component < 0)) return false;
            if (Groups <= 1 ? Grids != Count : Grids - Count < Groups - 1) return false;
            if (Part) return Key == null && Notice == FrameNotice.ProcessedGroup && Groups > 1 && Grids > Count;
            // Tracked splits into prefab groups only when its base reference is static.
            return Source == FrameSource.Tracked && Key == Owner && (Groups == 0 || RequiresGround) &&
                Notice == (Groups > 1 ? FrameNotice.OtherGroupsRespawn : FrameNotice.None);
        }
    }

    public sealed class MeasureResult
    {
        public SelectionOutcome Outcome;
        public long Generation;
        public string Error;
        public MeasureFailure Failure;
        public bool EmptyMiss;
        public MeasureRole From, Measured;
        public MeasureReason Reason;
        public Measurement Values;

        public static MeasureResult Failed(MeasureError error, long generation = 0, bool emptyMiss = false)
        {
            return new MeasureResult { Error = error.Detail, Generation = generation, Failure = error.Code, EmptyMiss = emptyMiss };
        }

        public static MeasureResult Capture(SelectionResult result)
        {
            if (result.Error != null) return Failed(result.Error, result.Generation, result.EmptyMiss);
            var reply = new MeasureResult { Outcome = result.Outcome, Generation = result.Generation };
            if (result.Parent != null) reply.From = MeasureRole.Capture(result.Parent);
            if (result.Child != null)
            {
                reply.Measured = MeasureRole.Capture(result.Child);
                reply.Values = result.Values;
                reply.Reason = reply.Measured.RequiresGround ? MeasureReason.Static :
                    result.Survey == null ? MeasureReason.Explicit :
                    result.Survey.Kind == SupportKind.Floor ? MeasureReason.Floor : MeasureReason.Terrain;
            }
            // A bad local drawing cannot turn a usable measurement into an error.
            if (!reply.DrawingsValid())
            {
                reply.From.Drawing = null;
                if (reply.Measured != null) reply.Measured.Drawing = null;
            }
            return reply;
        }

        private bool DrawingsValid()
        {
            if (From?.Drawing == null) return Measured?.Drawing == null;
            return From.Drawing.Valid(From) && (Measured == null ||
                Measured.Drawing != null && Measured.Drawing.Valid(Measured, From.Drawing));
        }

        public bool Valid(MeasureRequest request)
        {
            if (Generation < 0) return false;
            if (Outcome == SelectionOutcome.Failed)
                return From == null && Measured == null && Values == null && Reason == MeasureReason.None &&
                    Failure > MeasureFailure.None && Failure <= MeasureFailure.Other &&
                    (!EmptyMiss || request.Action == MeasureAction.From && Generation == 0 && Failure == MeasureFailure.Aim) &&
                    MeasureRequest.Text(Error, CommandWire.MostLineBytes);
            if (Error != null || EmptyMiss || Failure != MeasureFailure.None) return false;
            if (Outcome == SelectionOutcome.Cleared)
                return request.Action == MeasureAction.Clear && Generation == 0 && From == null &&
                    Measured == null && Values == null && Reason == MeasureReason.None;
            if (From == null || Generation <= 0 || !From.Valid() || !DrawingsValid()) return false;
            if (Outcome == SelectionOutcome.Selected)
                return request.Action == MeasureAction.From && Measured == null && Values == null &&
                    Reason == MeasureReason.None && MatchesOverride(From, request.Use);
            if (!request.Child || Generation != request.Generation || Measured == null || !Measured.Valid() ||
                !MatchesOverride(Measured, request.Use) || Values == null ||
                !From.SeparateFrom(Measured) ||
                Outcome != (From.Part || Measured.Part ? SelectionOutcome.MeasuredOnly : SelectionOutcome.Exportable))
                return false;

            var fixedMode = Values.Mode == PinMode.Fixed;
            if (request.Action == MeasureAction.Ground && fixedMode || request.Action == MeasureAction.Fixed && !fixedMode ||
                fixedMode && Measured.RequiresGround) return false;
            var expected = Measured.RequiresGround ? MeasureReason.Static : request.Action != MeasureAction.Auto ?
                MeasureReason.Explicit : fixedMode ? MeasureReason.Floor : MeasureReason.Terrain;
            if (Reason != expected || !(Values.OffsetMetres.LengthSquared() < 1e20)) return false;
            if (fixedMode)
                return PiecePose.Unit(Values.Forward) && PiecePose.Unit(Values.Up) &&
                    Math.Abs(Vector3D.Dot(Values.Forward, Values.Up)) <= 1e-5 && Values.Note == null;
            return Values.Mode == PinMode.Ground && Values.OffsetMetres.Y == 0 && Values.YawRadians >= 0 &&
                Values.YawRadians < 2 * Math.PI && Values.Note == GroundMap.CurrentNote;
        }

        private static bool MatchesOverride(MeasureRole role, string use)
        {
            if (use == null) return role.Source != FrameSource.LiveOverride;
            return role.Key != null && (role.Key == use ||
                use.IndexOf(ContentIds.Separator) < 0 && role.Key.EndsWith(ContentIds.Separator + use, StringComparison.Ordinal));
        }
    }
}
