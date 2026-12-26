using System;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Build the reader's own input, then check what the planner would actually receive.
    internal static class PinXml
    {
        private const double AngleTolerance = 1e-5;
        // Unit direction chord for the 0.005 degree clipboard allowance.
        private static readonly double CopyChord = 2 * Math.Sin(0.005 * Math.PI / 360);

        internal static MeasuredPin Fixed(MatrixD local, MatrixD? parentLocal)
        {
            var xml = new PinnedXml
            {
                Offset = Vector(local.Translation),
                Forward = Vector(local.Forward),
                Up = Vector(local.Up)
            };
            if (xml.Offset == null) return MeasuredPin.Fail(MeasureDetail.BadOffset);
            if (xml.Forward == null || xml.Up == null)
                return MeasuredPin.Fail(MeasureDetail.BadRotation);
            PinnedPlacement pin = Read(xml);
            if (pin == null || !Near(pin.Offset, local.Translation)) return MeasuredPin.Fail(MeasureDetail.BadOffset);
            MatrixD read = PlanJob.Local(pin);
            if (!((read.Up - local.Up).Length() <= AngleTolerance && (read.Forward - local.Forward).Length() <= AngleTolerance))
                return MeasuredPin.Fail(MeasureDetail.RotationPrecision);

            if (parentLocal.HasValue)
            {
                MatrixD before = local * parentLocal.Value, after = read * parentLocal.Value;
                if (!before.IsValid() || !after.IsValid() || !SameTurn(PlanJob.PinnedTurn(before), PlanJob.PinnedTurn(after)))
                    return MeasuredPin.Fail(MeasureDetail.VerticalRounding);
            }

            return new MeasuredPin(pin, Text(xml), null);
        }

        internal static MeasuredPin Ground(Vector3D offset, double radians, string note)
        {
            float degrees = (float)(radians * 180 / Math.PI);
            var xml = new PinnedXml
            {
                OnGround = "true",
                Yaw = Number(degrees == 360 ? 0 : degrees),
                Offset = Vector(offset, true)
            };
            if (xml.Offset == null) return MeasuredPin.Fail(MeasureDetail.BadOffset);
            if (xml.Yaw == null) return MeasuredPin.Fail(MeasureDetail.BadYaw);
            PinnedPlacement pin = Read(xml);
            if (pin == null || !Near(pin.Offset, offset)) return MeasuredPin.Fail(MeasureDetail.BadOffset);
            if (!SameTurn(radians, Headings.FromDegrees(pin.Yaw)))
                return MeasuredPin.Fail(MeasureDetail.YawPrecision);
            return new MeasuredPin(pin, Text(xml), note);
        }

        private static string Text(PinnedXml xml)
        {
            if (xml.Yaw != null)
                return "<Pinned" + (xml.OnGround != null ? " OnGround=\"true\"" : "") + " Yaw=\"" + xml.Yaw + "\">\n"
                    + Element("Offset", xml.Offset) + "</Pinned>";
            return "<Pinned>\n" + Element("Offset", xml.Offset) + Element("Forward", xml.Forward)
                + Element("Up", xml.Up) + "</Pinned>";
        }

        // Only called after exact export succeeds. Keep the whole exact pin on any loss of precision,
        // but for the small tilt that a levelled pin leaves out.
        internal static string Clipboard(Measurement value, string exact)
        {
            if (value.Levelled) return Level(value);
            bool ground = value.Mode == PinMode.Ground;
            var xml = new PinnedXml { Offset = Rounded(value.OffsetMetres, 3, ground) };
            if (ground)
            {
                xml.OnGround = "true";
                double degrees = Math.Round(value.YawRadians * 180 / Math.PI, 4);
                xml.Yaw = ShortNumber(degrees == 360 ? 0 : degrees);
            }
            else
            {
                xml.Forward = Rounded(value.Forward, 4);
                xml.Up = Rounded(value.Up, 4);
            }

            string shorter = Text(xml);
            if (shorter.Length >= exact.Length) return exact;
            var pin = Read(xml);
            if (pin == null || !Near(pin.Offset, value.OffsetMetres)) return exact;
            bool safe = ground ? SameTurn(value.YawRadians, Headings.FromDegrees(pin.Yaw))
                : SameRotation(value, PlanJob.Local(pin));
            return safe ? shorter : exact;
        }

        // The heading alone, for a piece that is all but level in its parent. Two decimals keep it
        // within the 0.005 degrees of a copy.
        private static string Level(Measurement value)
        {
            var before = MatrixD.CreateWorld(Vector3D.Zero, value.Forward, value.Up);
            double degrees = Math.Round(PlanJob.PinnedTurn(before) * 180 / Math.PI, 2);
            var xml = new PinnedXml
            {
                Offset = Rounded(value.OffsetMetres, 3),
                Yaw = ShortNumber(degrees == 360 ? 0 : degrees)
            };
            var pin = Read(xml);
            if (pin == null || !Near(pin.Offset, value.OffsetMetres))
                xml.Offset = Vector(value.OffsetMetres);
            return Text(xml);
        }

        private static bool SameRotation(Measurement value, MatrixD after)
        {
            var before = MatrixD.CreateWorld(Vector3D.Zero, value.Forward, value.Up);
            // For two rigid frames the sum of squared axis differences equals twice
            // the squared chord of the full rotation, even for a compound tilt.
            double change = (before.Right - after.Right).LengthSquared()
                + (before.Up - after.Up).LengthSquared() + (before.Forward - after.Forward).LengthSquared();
            if (!(change <= 2 * CopyChord * CopyChord)) return false;

            // Use the original components for the threshold, even if normalization alone
            // would move Forward across it. Near vertical, projection can amplify a tilt.
            if (UsesUp(value.Forward) != UsesUp(after.Forward)) return false;
            before.Forward = value.Forward;
            before.Up = value.Up;
            var a = Headings.Direction(PlanJob.PinnedTurn(before));
            var b = Headings.Direction(PlanJob.PinnedTurn(after));
            return (a - b).Length() <= CopyChord;
        }

        private static bool UsesUp(Vector3D forward)
        {
            return new Vector2D(forward.X, forward.Z).Length() < PlanJob.NoHeadingLength;
        }

        private static VectorXml Rounded(Vector3D v, int digits, bool horizontal = false)
        {
            return new VectorXml
            {
                x = ShortNumber(Math.Round(v.X, digits)),
                y = horizontal ? null : ShortNumber(Math.Round(v.Y, digits)),
                z = ShortNumber(Math.Round(v.Z, digits))
            };
        }

        private static string ShortNumber(double rounded)
        {
            return rounded == 0 ? "0" : rounded.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static PinnedPlacement Read(PinnedXml xml)
        {
            return DefinitionBuilder.Pinned(xml, "", new Where(), new ContentLog());
        }

        private static bool SameTurn(double a, double b)
        {
            return (Headings.Direction(a) - Headings.Direction(b)).Length() <= AngleTolerance;
        }

        private static bool Near(Vector3 value, Vector3D expected)
        {
            return Math.Abs(value.X - expected.X) <= 0.001 && Math.Abs(value.Y - expected.Y) <= 0.001
                && Math.Abs(value.Z - expected.Z) <= 0.001;
        }

        private static string Element(string name, VectorXml v)
        {
            return "  <" + name + " x=\"" + v.x + "\"" + (v.y == null ? "" : " y=\"" + v.y + "\"")
                + " z=\"" + v.z + "\" />\n";
        }

        private static VectorXml Vector(Vector3D value, bool horizontal = false)
        {
            var v = new VectorXml { x = Number((float)value.X), z = Number((float)value.Z) };
            if (!horizontal) v.y = Number((float)value.Y);
            return v.x == null || v.z == null || (!horizontal && v.y == null) ? null : v;
        }

        // Content numbers never allow an exponent. Verify with the same decimal -> double
        // -> float path as the loader, including the .NET Framework round-trip fallback.
        internal static string Number(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return null;
            if (value == 0) return "0";
            string text = Decimal(value.ToString("R", CultureInfo.InvariantCulture));
            double parsed;
            if (ValueParser.Number(text, out parsed) && (float)parsed == value) return text;
            text = Decimal(value.ToString("G9", CultureInfo.InvariantCulture));
            return ValueParser.Number(text, out parsed) && (float)parsed == value ? text : null;
        }

        private static string Decimal(string text)
        {
            int e = text.IndexOf('E');
            if (e < 0) return text;
            int exponent = int.Parse(text.Substring(e + 1), CultureInfo.InvariantCulture);
            string sign = text[0] == '-' ? "-" : "";
            string digits = text.Substring(sign.Length, e - sign.Length).Replace(".", "").TrimEnd('0');
            // Scientific notation always has one digit before the decimal point.
            int point = 1 + exponent;
            if (point <= 0) return sign + "0." + new string('0', -point) + digits;
            if (point >= digits.Length) return sign + digits + new string('0', point - digits.Length);
            return sign + digits.Insert(point, ".");
        }
    }
}
