namespace Scrapyard.Engine.Authoring
{
    // Wire values. Only the local ticket chooses how a failure is presented.
    public enum MeasureFailure : byte
    {
        None, Access, Unavailable, Busy, Timeout, Aim, SizeLimit, PartialTracking, Detached,
        ConvertedBase, ParentLost, SameGroup, StaticChild, Support, NoGravity, Ground, StaticGround,
        Clipboard, WrongGrid, Other
    }

    // A failed operation has one code and a detailed private explanation.
    // Only the code and local action can contribute to the short HUD caption.
    public sealed class MeasureError
    {
        public readonly MeasureFailure Code;
        public readonly string Detail;

        private MeasureError(MeasureFailure code, string detail)
        {
            Code = code;
            Detail = detail;
        }

        // Requests and delivery
        internal static readonly MeasureError AdminsOnly = new MeasureError(MeasureFailure.Access, Commands.CommandChat.AdminsOnly);
        internal static readonly MeasureError InvalidOwner = new MeasureError(MeasureFailure.Access,
            "Measurement unavailable. Check admin access.");
        internal static readonly MeasureError NoTracking = new MeasureError(MeasureFailure.Unavailable,
            "Measurement needs active tracking.");
        internal static readonly MeasureError Disconnected = new MeasureError(MeasureFailure.Unavailable,
            "Measurement unavailable. Retry once connected.");
        internal static readonly MeasureError SendFailed = new MeasureError(MeasureFailure.Unavailable,
            "Could not request measurement.");
        internal static readonly MeasureError Busy = new MeasureError(MeasureFailure.Busy,
            "Measurement busy. Try again.");
        internal static readonly MeasureError Timeout = new MeasureError(MeasureFailure.Timeout,
            "Measurement timed out.");
        internal static readonly MeasureError NoCamera = new MeasureError(MeasureFailure.Aim,
            "No usable camera. Check the active view.");
        internal static readonly MeasureError InvalidId = Other("Check the structure ID. Use at most 1024 UTF-8 bytes.");
        internal static readonly MeasureError LocalFault = Other("Measurement failed.");
        internal static readonly MeasureError ServerFault = Other("Measurement failed. Check the world log.");
        internal static readonly MeasureError InvalidResult = Other("Invalid or oversized measurement.");
        internal static readonly MeasureError ReplyTooLong = Other("Measurement too long. Shorten grid names.");
        internal static readonly MeasureError InvalidReply = Other("Invalid measurement reply.");
        internal static readonly MeasureError Clipboard = new MeasureError(MeasureFailure.Clipboard,
            "Clipboard failed. Repeat the command to measure again.");
        internal const string InvalidCommand = "Invalid measurement.";
        internal const string PreviousKept = " Previous parent kept.";

        internal string WithRetry(bool hasParent) => Detail + (hasParent ? " Repeat the command." : " " + SelectParent.Detail);

        // A child command cannot help if the parent is uncertain. Keep explicit
        // access and availability failures, which also prevent selecting a new parent.
        internal static bool NeedsParent(MeasureFailure code, bool lostParent) =>
            lostParent && code != MeasureFailure.Access && code != MeasureFailure.Unavailable;

        internal const string FromCommand = "/sy measure parent";

        // Selection and replacement
        internal static readonly MeasureError StaleSession = new MeasureError(MeasureFailure.Access,
            "This session is no longer current.");
        internal static readonly MeasureError CannotSelect = new MeasureError(MeasureFailure.Access,
            "Measurement needs a current admin session and tracking.");
        internal static readonly MeasureError SelectParent = new MeasureError(MeasureFailure.ParentLost,
            "Select the parent with " + FromCommand + ".");
        internal static readonly MeasureError ParentChanged = new MeasureError(MeasureFailure.ParentLost,
            "The parent changed. Use " + FromCommand + " again.");
        internal static readonly MeasureError GridChanged = new MeasureError(MeasureFailure.ParentLost,
            "The selected grid changed.");
        internal static readonly MeasureError WatchFailed = Other("Could not watch the selected group.");
        internal static readonly MeasureError SelectionChanged = Other("The selection changed. Try again.");
        internal static readonly MeasureError SameGroup = new MeasureError(MeasureFailure.SameGroup,
            "Choose a child outside the parent's mechanical group.");
        internal static readonly MeasureError WrongGrid = new MeasureError(MeasureFailure.WrongGrid,
            "The definition was chosen for another grid.");

        internal static MeasureError SelectionLost(bool watchLost) => new MeasureError(
            watchLost ? MeasureFailure.ParentLost : MeasureFailure.Access,
            watchLost ? "The selection changed." : "Measurement access changed.");

        internal static MeasureError ParentLost(MeasureError cause, bool trackingEnded)
        {
            if (trackingEnded) return new MeasureError(MeasureFailure.ParentLost, Loss(SelectionLoss.TrackingEnded));
            return cause == null ? ParentChanged : new MeasureError(MeasureFailure.ParentLost, cause.Detail + " " + SelectParent.Detail);
        }

        internal static string Loss(SelectionLoss cause) => (cause == SelectionLoss.TrackingEnded
            ? "Tracking ended. The live frame may differ from the definition. "
            : "Parent lost (" + cause + "). ") + SelectParent.Detail;

        // Placement
        internal static readonly MeasureError InvalidMode = Other("Choose one placement mode.");
        internal static readonly MeasureError StaticChild = new MeasureError(MeasureFailure.StaticChild,
            "Static grids require ground placement.");

        internal static MeasureError SupportPoint(string detail) => new MeasureError(MeasureFailure.Support, detail);

        internal static MeasureError UncertainSupport(Support survey)
        {
            string hint = survey.NoGravity ? " Use /sy measure fixed." :
                "\nContacts on grids " + survey.Floor + ", on terrain " + survey.Terrain + " (" + survey.Samples + " samples)." +
                "\nOn a deck use /sy measure fixed. On terrain use /sy measure ground.";
            return new MeasureError(survey.NoGravity ? MeasureFailure.NoGravity : MeasureFailure.Support,
                "Could not choose placement. " + survey.Failure + hint);
        }

        internal static MeasureError Ground(string detail, bool requiresGround, bool terrain)
        {
            if (terrain && !requiresGround)
                detail = "Terrain support found. " + detail + "\nUse /sy measure fixed to keep this pose.";
            return new MeasureError(requiresGround ? MeasureFailure.StaticGround : MeasureFailure.Ground, detail);
        }

        // World picks and snapshot limits
        private static MeasureError Aim(string detail) => new MeasureError(MeasureFailure.Aim, detail);
        internal static MeasureError Other(string detail) => new MeasureError(MeasureFailure.Other, detail);
        internal static readonly MeasureError BadRay = Aim("Invalid camera ray.");
        internal static readonly MeasureError OutsideWorld = Aim("Camera outside the world.");
        internal static readonly MeasureError TooManyHits = Aim("Too many camera hits.");
        internal static readonly MeasureError InvalidHit = Aim("Could not identify the first object in view. Try a different angle.");
        internal static readonly MeasureError Obstructed = Aim("Another object blocks the target.");
        internal static readonly MeasureError EdgeHit = Aim("Two surfaces meet under the crosshair. Aim farther from the edge.");
        public static readonly MeasureError NoTarget = Aim("No target within 150 m.");
        public static readonly MeasureError GridGone = Aim("The selected grid is gone.");
        internal static readonly MeasureError NoGroup = Aim("No mechanical group.");
        internal static readonly MeasureError GridLimit = new MeasureError(MeasureFailure.SizeLimit,
            "The mechanical group is oversized. Select at most " + LivePiece.MaxGrids + " grids.");
        internal static readonly MeasureError UnavailableGrid = Other("An unavailable grid is part of the selection.");
        internal static readonly MeasureError CellLimit = new MeasureError(MeasureFailure.SizeLimit,
            "The group spans more than one million cells.");

        internal static MeasureError BlockCount(bool empty, long? grid = null)
        {
            if (empty) return Other(grid.HasValue ? "Grid " + grid.Value + " is empty." : "Empty grid.");
            return new MeasureError(MeasureFailure.SizeLimit, "More than " + LivePiece.MaxBlocks +
                " blocks" + (grid.HasValue ? " at grid " + grid.Value : "") + ".");
        }

        internal static MeasureError UnsupportedBlock(long grid) => Other("Unsupported live block geometry on grid " + grid + ".");

        // Live and tracked groups
        internal static readonly MeasureError NoContent = new MeasureError(MeasureFailure.Unavailable,
            "Content or tracking unavailable.");
        internal static readonly MeasureError MissingGrid = Other("Missing grid.");
        internal static readonly MeasureError DuplicateGrid = Other("Invalid or duplicate grid ID.");
        internal static readonly MeasureError PartialTracking = new MeasureError(MeasureFailure.PartialTracking,
            "Scrapyard tracks only part of this build. It may have been damaged or modified. Try measuring an intact copy.");
        internal static readonly MeasureError JoinedSpawns = Other(
            "These connected grids came from separate Scrapyard spawns. Disconnect them before measuring.");
        internal static readonly MeasureError HitLeft = Other("The selected grid left the group.");
        internal static readonly MeasureError StillSpawning = Other("Wait for the tracked cluster to finish spawning.");
        internal static readonly MeasureError MissingId = Other("Supply a structure ID.");
        internal static readonly MeasureError NoLiveMeasure = Other(
            "Cannot measure this group. Check removal rules and the main grid.");
        internal static readonly MeasureError InvalidComponents = Other("Invalid prefab group data.");
        internal static readonly MeasureError ConvertedBase = new MeasureError(MeasureFailure.ConvertedBase,
            "An authored static grid was converted to a ship. Restore it before measuring.");
        internal static readonly MeasureError JoinedGroups = Other("Separate prefab groups have been joined.");
        internal static readonly MeasureError UnknownFragment = Other(
            "Unidentified fragment outside the selected group.");
        internal static readonly MeasureError MissingBase = Other("Missing original static grid for detached fragments.");
        internal static readonly MeasureError MismatchedFragments = Other(
            "The detached fragments do not match the static grid.");
        internal static readonly MeasureError TrackingChanged = Other("The tracking record changed during selection.");

        internal static MeasureError InvalidMotion(long id) =>
            Other("Invalid pose or motion on grid " + id + ".");
        internal static MeasureError Detached(string owner) =>
            new MeasureError(MeasureFailure.Detached, "Detached grid. Aim at the original section of " + LivePiece.Label(owner) + ".");
        internal static MeasureError UnknownTrackedGrid(long id) =>
            Other("Detached or unidentified tracked grid " + id + ".");
        internal static MeasureError DifferentPiece(long id) =>
            Other("Grid " + id + " belongs to a different tracked structure.");
        internal static MeasureError MissingDefinition(string owner) =>
            Other("Missing tracked definition or measure for " + LivePiece.Label(owner) + ".");
        internal static MeasureError EmbeddedOverride(string owner) =>
            Other("This group spawns with " + LivePiece.Label(owner) + ". Split the prefab, reload, spawn both structures and measure again.");
        internal static MeasureError WrongFrame(string owner) =>
            Other("The tracked frame belongs to " + LivePiece.Label(owner) + ".");
        internal static MeasureError InvalidBlock(long id) =>
            Other("Unknown or overlapping live block on grid " + id + ".");
        internal static MeasureError MissingMeasure(string key) =>
            Other("No measure for " + LivePiece.Label(key) + ".");
        internal static MeasureError MissingReference(string owner) =>
            Other("Missing measurement reference for " + LivePiece.Label(owner) + ".");
        internal static MeasureError GridMismatch(long id, string owner, int index) =>
            Other("Grid " + id + " does not match " + LivePiece.Label(owner) + " at prefab index " + index + ".");
        internal static MeasureError MissingPrefabGrid(int index, string owner) =>
            Other("Missing prefab grid " + index + " of " + LivePiece.Label(owner) + ".");
        internal static MeasureError ConflictingRecord(long id) =>
            Other("Conflicting tracking row for grid " + id + ".");
        internal static MeasureError InvalidIndex(long id) =>
            Other("Invalid prefab index for tracked grid " + id + ".");
        internal static MeasureError OutsideGroup(long id) =>
            Other("Tracked grid " + id + " is outside the mechanical group.");

        public static string Caption(MeasureFailure failure, MeasureAction action)
        {
            switch (failure)
            {
                case MeasureFailure.Access: return "Admin access required.";
                case MeasureFailure.Unavailable: return "Measurement unavailable. Check the session.";
                case MeasureFailure.Busy: return "Measurement busy. Wait a moment.";
                case MeasureFailure.Timeout: return "No reply. Check your connection.";
                case MeasureFailure.Aim: return "No clear target. Aim at a grid.";
                case MeasureFailure.SizeLimit: return "Build too large. Select a smaller group.";
                case MeasureFailure.PartialTracking: return "Partly tracked build. Select an intact copy.";
                case MeasureFailure.Detached: return "Detached grid. Aim at the original section.";
                case MeasureFailure.ConvertedBase: return "Restore the base to a station first.";
                case MeasureFailure.ParentLost: return "Parent lost. Select it again.";
                case MeasureFailure.SameGroup: return "Pick a child outside the parent's group.";
                case MeasureFailure.StaticChild: return "Static build. Choose Ground.";
                case MeasureFailure.Support: return "Support unclear. Use Shift + RMB to choose placement.";
                case MeasureFailure.NoGravity: return "No gravity. Choose Fixed.";
                case MeasureFailure.Ground: return "Ground unavailable. Try Fixed.";
                case MeasureFailure.StaticGround: return "Ground unavailable. Check the planet and gravity.";
                case MeasureFailure.Clipboard: return "Copy failed. Measure again.";
                case MeasureFailure.WrongGrid: return "Different grid. Aim at the same one or release Shift.";
                default:
                    switch (action)
                    {
                        case MeasureAction.From: return "Can't select this grid. Try /sy measure parent for details.";
                        case MeasureAction.Fixed: return "Can't measure this grid. Try /sy measure fixed for details.";
                        case MeasureAction.Ground: return "Can't measure this grid. Try /sy measure ground for details.";
                        default: return "Can't measure this grid. Try /sy measure for details.";
                    }
            }
        }
    }

    // Reusable geometry and survey routines return diagnostics without deciding
    // the failure code. The same geometry can fail a pick or invalidate a parent.
    internal static class MeasureDetail
    {
        // Contact survey
        internal const string NoGravity = "No usable natural gravity.";
        internal const string MixedSupport = "Both grid and terrain support.";
        internal const string NoContact = "No resting contact found.";
        internal const string MissingSurfaces = "Could not check nearby surfaces.";
        internal const string NearbyGrid = "A nearby grid may also support this build.";
        internal const string UnknownTerrain = "Could not verify the terrain body.";
        internal const string NearbyTerrain = "Terrain may also support this build.";
        internal const string UnknownFloor = "Could not verify the supporting grid.";
        internal const string UndersideCast = "Invalid underside cast.";
        internal const string UndersideSurface = "Invalid underside surface.";
        internal const string MultipleTerrain = "Different terrain bodies.";
        internal const string InvalidSurface = "Invalid support surface.";
        internal const string Overlap = "A surface overlaps the underside.";
        internal const string InvalidCast = "Invalid support cast.";
        internal const string UnknownSurface = "Unknown support surface.";
        internal const string TiedSurfaces = "Tied support surfaces.";
        internal const string ConflictingSurfaces = "Conflicting support readings.";
        internal const string MissingGeometry = "Missing support geometry.";
        internal const string TooManyWheels = "More than eight wheels.";
        internal const string TooManyAttachments = "Too many possible attachment points.";

        internal const string OriginalSupport = "Cannot measure the original build for support.";

        // Ground projection and placement
        internal static string ParentProjection(string error) => "Parent: " + error;
        internal static string ChildProjection(string error) => "Child: " + error;
        internal const string InvalidPlane = "Ground placement needs a valid level plane and gravity.";
        internal const string PlanetMismatch = "The level plane and planet centre disagree.";
        internal const string OffMap = "cannot project this position onto the shared ground map.";
        internal const string Vertical = "forward is nearly vertical. A ground heading is ambiguous.";
        internal const string InvalidProjection = "invalid ground projection.";
        internal const string NoGroundMap = "Ground placement needs a shared ground map and gravity.";
        internal const string RequiresGround = "This child requires ground placement because it includes or requires a static grid.";

        // Pin export
        internal const string BadOffset = "The offset cannot be stored to within 1 mm. Move the grids closer together.";
        internal const string BadRotation = "The fixed rotation cannot be stored.";
        internal const string RotationPrecision = "The fixed rotation loses precision in XML.";
        internal const string VerticalRounding = "Rounding this nearly vertical rotation would turn dependent ground placements.";
        internal const string BadYaw = "The ground heading cannot be stored.";
        internal const string YawPrecision = "The ground heading loses precision in XML.";

        // Pose recovery
        internal static string MissingPose(string name) => name + " has no measure.";
        internal static string MissingReference(string name) => name + " has no matching reference grid.";
        internal static string EmptyReference(string name) => name + " reference grid is missing or empty.";
        internal static string BadLocal(string name) => name + " reference has an invalid transform into its own frame.";
        internal static string BadWorld(string name) => name + " reference has an invalid world transform.";
        internal static string InvalidPivot(string name) => name + " pivot is outside the supported range.";
    }
}
