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
        private const string BadOffset = "The offset cannot be stored to within 1 mm. Move the pieces closer together.";

        internal static MeasuredPin Fixed(MatrixD local, MatrixD? parentLocal)
        {
            var xml = new PinnedXml
            {
                Offset = Vector(local.Translation),
                Forward = Vector(local.Forward),
                Up = Vector(local.Up)
            };
            if (xml.Offset == null) return MeasuredPin.Fail(BadOffset);
            if (xml.Forward == null || xml.Up == null)
                return MeasuredPin.Fail("The fixed rotation cannot be stored.");
            PinnedPlacement pin = Read(xml);
            if (pin == null || !Near(pin.Offset, local.Translation)) return MeasuredPin.Fail(BadOffset);
            MatrixD read = PlanJob.Local(pin);
            if (!((read.Up - local.Up).Length() <= AngleTolerance && (read.Forward - local.Forward).Length() <= AngleTolerance))
                return MeasuredPin.Fail("The fixed rotation loses precision in XML.");

            if (parentLocal.HasValue)
            {
                MatrixD before = local * parentLocal.Value, after = read * parentLocal.Value;
                if (!before.IsValid() || !after.IsValid() || !SameTurn(PlanJob.PinnedTurn(before), PlanJob.PinnedTurn(after)))
                    return MeasuredPin.Fail("Rounding this nearly vertical rotation would turn dependent ground placements.");
            }

            return new MeasuredPin(pin, "<Pinned>\n" + Element("Offset", xml.Offset)
                + Element("Forward", xml.Forward) + Element("Up", xml.Up) + "</Pinned>", null);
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
            if (xml.Offset == null) return MeasuredPin.Fail(BadOffset);
            if (xml.Yaw == null) return MeasuredPin.Fail("The ground heading cannot be stored.");
            PinnedPlacement pin = Read(xml);
            if (pin == null || !Near(pin.Offset, offset)) return MeasuredPin.Fail(BadOffset);
            if (!SameTurn(radians, Headings.FromDegrees(pin.Yaw)))
                return MeasuredPin.Fail("The ground heading loses precision in XML.");
            return new MeasuredPin(pin, "<Pinned OnGround=\"true\" Yaw=\"" + xml.Yaw + "\">\n"
                + Element("Offset", xml.Offset) + "</Pinned>", note);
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
        private static string Number(float value)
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
