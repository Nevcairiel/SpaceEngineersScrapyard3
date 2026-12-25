using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Reports
{
    // One writer per lookup. Only owned slots and generated pools expand.
    public sealed class Inspection
    {
        private readonly ReportText _text = new ReportText();
        private readonly List<KeyValuePair<string, string>> _sources = new List<KeyValuePair<string, string>>();
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        public static ReportResult Show(ContentRegistry registry, CommandField kind, string id, int? slot)
        {
            if (string.IsNullOrWhiteSpace(id)) return ReportResult.Problem("Give a content ID.");
            Definition item;
            string error, key;
            switch (kind)
            {
                case CommandField.Theme:
                    key = ContentLookup.Key(registry.Themes, id, "theme", out error, registry.Log, Kinds.Theme);
                    item = key == null ? null : registry.Themes[key];
                    break;
                case CommandField.Structure:
                    key = ContentLookup.Key(registry.Structures, id, "structure", out error, registry.Log, Kinds.Structure);
                    item = key == null ? null : registry.Structures[key];
                    break;
                case CommandField.Pool:
                    key = ContentLookup.Key(registry.Pools, id, "pool", out error, registry.Log, Kinds.Pool);
                    item = key == null ? null : registry.Pools[key];
                    break;
                default: return ReportResult.Problem("Choose a theme, structure or pool.");
            }
            if (item == null) return ReportResult.Problem(error);
            var view = new Inspection();
            view._text.Line(item.Kind + " " + item.Key);
            view.Source(item.Key, item.File);
            var theme = item as ThemeDef;
            var structure = item as StructureDef;
            var slots = theme != null ? theme.Slots : structure?.Slots;
            if (slot.HasValue)
            {
                int n = slot.Value;
                if (slots == null || n < 0 || n > slots.Count || (n == 0 && theme == null))
                    return ReportResult.Problem("Invalid slot. This definition has " + (slots?.Count ?? 0) + " numbered slots.");
                view.Slot(registry, n == 0 ? theme.Anchor : slots[n - 1], n);
            }
            else
            {
                if (theme != null) view.Theme(theme);
                if (structure != null) view.Structure(structure);
                if (item is PoolDef) view.Pool(registry, (PoolDef)item);
                if (slots != null)
                {
                    if (theme != null) view.Slot(registry, theme.Anchor, 0);
                    for (int i = 0; i < slots.Count && !view._text.Full; i++) view.Slot(registry, slots[i], i + 1);
                }
            }
            view._text.Line();
            view._text.Line("Sources");
            foreach (var source in view._sources) view._text.FileLine("  " + source.Key + "  ", source.Value);
            return ReportResult.Done(view._text);
        }

        private void Source(string key, string file)
        {
            var row = new KeyValuePair<string, string>(key, file);
            if (!_sources.Contains(row)) _sources.Add(row);
        }

        private void Profile<T>(Profile<T> profile, bool pool = false)
        {
            if (profile == null) return;
            string key = ContentIds.Key(profile.Mod, profile.Id);
            Source(key, profile.File);
            _text.Line((pool ? "  Pool profile  " : "  Profile  ") + key);
        }

        private string From(ValueOrigin origin)
        {
            if (!origin.Location.HasValue) return "built-in";
            var at = origin.Location.Value;
            string key = at.Id != null && at.Id.IndexOf('/') >= 0 ? at.Mod + " extending " + at.Id : ContentIds.Key(at.Mod, at.Id ?? at.Kind);
            Source(key, at.File);
            return origin.Kind + " " + key;
        }

        private void Value(ValueOrigins origins, string name, string effective, string profile = null, SchemaValue field = null)
        {
            var origin = origins[name];
            string row = "  " + name + "  " + effective + "  [" + From(origin) + "]";
            if (profile != null && (origin.Kind == OriginKind.Direct || origin.Kind == OriginKind.Extension))
                row += "  " + (profile == effective ? "explicit, same as profile" : "replaces " + profile);
            if (field != null) row += "  " + field.Purpose;
            _text.Line(row);
        }

        private static string N(float x) => x.ToString("R", Culture);
        private static string N(double x) => x.ToString("R", Culture);
        private static string Range(FloatRange r) => N(r.Min) + (r.Max == r.Min ? "" : "-" + N(r.Max)) + " m";
        private static string Count(IntRange r) => r.Min.ToString(Culture) + (r.Max == r.Min ? "" : "-" + r.Max.ToString(Culture));
        private static string Flag(bool value) => value ? "true" : "false";
        private static string Written(bool direct) => direct ? " [direct]" : " [default]";
        // Scale the round-trip decimal spelling so tiny chances stay distinct from zero.
        private static string Chance(float value) => (double.Parse(N(value), Culture) * 100).ToString("G9", Culture) + "%";
        private static string Vector(Vector3? v) => v.HasValue ? "(" + N(v.Value.X) + ", " + N(v.Value.Y) + ", " + N(v.Value.Z) + ")" : "automatic";
        private static string Ref(string id) => id == null ? "none" : id.Length == 0 ? "cleared" : id;
        private static string Rules(List<string> ids, string mod)
        {
            if (ids == null) return null;
            if (ids.Count == 0) return "cleared";
            var keys = new List<string>();
            foreach (var id in ids) keys.Add(ContentIds.Qualify(id, mod));
            return string.Join(", ", keys);
        }

        private static string Conditions(ConditionSet c)
        {
            if (c == null) return "none";
            return "atmosphere " + c.Atmosphere + (c.AllowedPlanets.Count == 0 ? "" : ", allow " + string.Join(", ", c.AllowedPlanets))
                + (c.BlockedPlanets.Count == 0 ? "" : ", block " + string.Join(", ", c.BlockedPlanets));
        }

        private void Structure(StructureDef d)
        {
            _text.Line("  Prefab  " + d.Prefab);
            if (d.InlineIn != null) _text.Line("  Inline in " + d.InlineIn);
            Profile(d.Profile, d.PoolProfile);
            var p = d.Profile?.Values;
            var o = d.Origins;
            _text.Line("Placement");
            _text.Line("  ForceStatic  " + Flag(d.ForceStatic) + Written(d.ExplicitStatic));
            if (d.Yaw.HasValue) _text.Line("  Yaw  " + N(d.Yaw.Value) + " deg [direct]");
            _text.Line("  Forward " + Vector(d.Forward) + "  Up " + Vector(d.Up) + "  Pivot " + Vector(d.Pivot));
            if (d.Footprint != null) _text.Line("  Footprint  " + Vector(d.Footprint.Min) + " to " + Vector(d.Footprint.Max));
            if (d.Piece != null)
            {
                _text.Line("  Frame  " + d.Piece.Source + ", grid " + d.Piece.SourceGrid);
                _text.Line("  Effective footprint (m)  " + Vector(d.Piece.Box.Min) + " to " + Vector(d.Piece.Box.Max));
            }
            var schema = ContentSchema.Find(d.InlineIn == null ? (d.File == ContentFileReader.ManifestPath ? "ScrapyardManifest" : "ScrapyardContent") : d.EntryParent,
                d.InlineIn == null ? "Structure" : "Entry");
            Value(o, "GroundOffset", N(d.GroundOffset) + " m", p?.GroundOffset == null ? null : N(p.GroundOffset.Value) + " m", schema?.Attribute("GroundOffset"));
            Value(o, "MaxSlope", N(d.MaxSlope) + " deg", p?.MaxSlope == null ? null : N(p.MaxSlope.Value) + " deg", schema?.Attribute("MaxSlope"));
            Value(o, "MaxHeightVariation", N(d.MaxHeightVariation) + " m", p?.MaxHeightVariation == null ? null : N(p.MaxHeightVariation.Value) + " m", schema?.Attribute("MaxHeightVariation"));
            if (d.Poses.Count > 0) Poses(d);
            _text.Line("Processing and loot");
            Value(o, "Processing", d.Processing.Count == 0 && o["Processing"].Kind == OriginKind.BuiltIn ? "none" : Rules(d.Processing, d.Mod),
                Rules(p?.Processing, d.Profile?.Mod));
            Value(o, "Loot", Ref(d.Loot), p?.Loot == null ? null : Ref(p.Loot.Length == 0 ? "" : ContentIds.Qualify(p.Loot, d.Profile.Mod)));
            Value(o, "DefaultLoot", Ref(d.DefaultLoot));
        }

        private void Poses(StructureDef d)
        {
            Value(d.Origins, "Poses", d.Poses.Count.ToString(Culture));
            double total = 0;
            foreach (PoseDef pose in d.Poses) total += pose.Weight;
            foreach (PoseDef pose in d.Poses)
            {
                string row = "    " + pose.Number.ToString(Culture) + "  " + Angles(pose) + "  " + (pose.Weight / total * 100).ToString("0.##", Culture) + "%";
                if (pose.Turned && pose.Structure != null)
                    row += "  footprint (m)  " + Vector(pose.Structure.Piece.Box.Min) + " to " + Vector(pose.Structure.Piece.Box.Max);
                _text.Line(row);
            }
        }

        private static string Angles(PoseDef pose)
        {
            if (!pose.Turned) return "as built";
            var angles = new List<string>();
            if (pose.Roll != 0) angles.Add("Roll " + N(pose.Roll));
            if (pose.Pitch != 0) angles.Add("Pitch " + N(pose.Pitch));
            if (pose.Yaw != 0) angles.Add("Yaw " + N(pose.Yaw));
            return string.Join(", ", angles) + " deg";
        }

        private void Theme(ThemeDef d)
        {
            _text.Line("  Weight  " + N(d.Weight) + Written(d.ExplicitWeight));
            Value(d.Origins, "Owner", d.Owner);
            Value(d.Origins, "Loot", d.Loot == null && d.Origins["Loot"].Kind == OriginKind.Direct ? "cleared" : Ref(d.Loot));
            Value(d.Origins, "Conditions", Conditions(d.Conditions));
            var schema = ContentSchema.Find("Theme", "Signal");
            Value(d.Origins, "Signal.Enabled", Flag(d.Signal.Enabled), field: schema.Attribute("Enabled"));
            Value(d.Origins, "Signal.Label", d.Signal.Label, field: schema.Attribute("Label"));
            Value(d.Origins, "Signal.Colour", "#" + d.Signal.Colour.ToString("X6", Culture), field: schema.Attribute("Colour"));
        }

        private void Pool(ContentRegistry registry, PoolDef pool)
        {
            _text.Line("  NothingWeight  " + N(pool.NothingWeight) + Written(pool.ExplicitNothing));
            if (pool.Profile != null) _text.Line("  Inline profile  " + pool.Profile);
            foreach (var entry in pool.Entries)
            {
                if (_text.Full) return;
                bool sum = !entry.ExplicitWeight && registry.Pools.ContainsKey(entry.Ref);
                _text.FileLine("    " + entry.Ref + (entry.Inline ? " (inline)" : "") + "  Weight "
                    + (sum ? N((float)PoolPick.WeightOf(registry, entry, null, false)) + " [sum of the pool]" : N(entry.Weight) + Written(entry.ExplicitWeight))
                    + "  Conditions " + Conditions(entry.Conditions) + "  " + entry.Mod + " ", entry.File);
            }
            if (pool.LostEntries) _text.Line("  Some entries were rejected. See /sy errors.");
        }

        private void Slot(ContentRegistry registry, SlotDef slot, int n)
        {
            _text.Line();
            _text.Line((n == 0 ? "Anchor" : "Slot " + n) + "  " + slot.Ref);
            var o = slot.Origins;
            _text.FileLine("  Declared by " + From(o.Declaration) + "  ", slot.File);
            Profile(slot.Profile);
            var p = slot.Profile?.Values;
            Value(o, "Required", Flag(slot.Required), p?.Required == null ? null : Flag(p.Required.Value));
            Value(o, "Count", Count(slot.Count), p?.Count == null ? null : Count(p.Count.Value));
            Value(o, "Chance", Chance(slot.Chance), p?.Chance == null ? null : Chance(p.Chance.Value));
            Value(o, "Spacing", N(slot.Spacing) + " m", p?.Spacing == null ? null : N(p.Spacing.Value) + " m");
            if (o["Poses"].Kind != OriginKind.BuiltIn)
                Value(o, "Poses", Flag(slot.Poses), p?.Poses == null ? null : Flag(p.Poses.Value));
            Value(o, "Placement", PlacementText(slot.Placement), p?.Placement == null ? null : PlacementText(p.Placement));
            _text.Line("  Conditions  " + Conditions(slot.Conditions));
            if (slot.OwnPool != null) Pool(registry, slot.OwnPool);
        }

        // Several to draw from as "0, 90 or 180".
        private static string Yaws(float yaw, List<float> several)
        {
            if (several == null) return N(yaw);
            var numbers = several.ConvertAll(N);
            int last = numbers.Count - 1;
            return string.Join(", ", numbers.GetRange(0, last)) + " or " + numbers[last];
        }

        private static string Heading(float? yaw, List<float> several, bool face, Placement placement)
        {
            return (yaw.HasValue ? ", Yaw " + Yaws(yaw.Value, several) + " deg" : "") + ", FaceParent " + Flag(face) + Written(placement.HasFaceParent);
        }

        private static string PlacementText(Placement placement)
        {
            var scatter = placement as ScatterPlacement;
            if (scatter != null) return "Scatter " + Range(scatter.Distance) + Heading(scatter.Yaw, scatter.Yaws, scatter.FaceParent, scatter);
            var line = placement as LinePlacement;
            if (line != null) return "Line " + (line.Distance.HasValue ? Range(line.Distance.Value) : line.Offset.HasValue ? "offset " + Vector(line.Offset) : "at site")
                + Heading(line.Yaw, null, line.FaceParent, line) + ", Direction " + N(line.Direction) + " deg" + Written(line.HasDirection)
                + ", Gap " + Range(line.Gap) + Written(line.HasGap);
            var pin = placement as PinnedPlacement;
            if (pin == null) return "central";
            return "Pinned " + Vector(pin.Offset) + ", OnGround " + Flag(pin.OnGround) + Written(pin.HasOnGround)
                + (pin.OnGround || pin.HasYaw ? ", Yaw " + Yaws(pin.Yaw, pin.Yaws) + " deg" + Written(pin.HasYaw) : ", Forward " + Vector(pin.Forward) + ", Up " + Vector(pin.Up));
        }
    }
}
