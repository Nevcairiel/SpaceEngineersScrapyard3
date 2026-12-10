using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using Scrapyard.UnitTests;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;

namespace Scrapyard.PlanPicture
{
    /// <summary>Plans clusters of the example content and draws them from above, one picture with a cell for every seed.</summary>
    public static class Program
    {
        private const string Usage = @"Draws cluster plans from above.

  PlanPicture <theme> [--seeds 1-6] [--slope <degrees>] [--ridges <clear radius>] [--addon]
              [--out <file.png>] [--cell <pixels>]

  <theme>     a theme of the example content, such as Farm or Works
  --seeds     one seed or a range; every seed gets a cell (default 1-6)
  --slope     plan on a slope of this many degrees instead of level ground
  --ridges    furrow the ground beyond this many metres from the site
  --addon     load the example add-on as well
  --out       where to write the picture (default: PlanPicture-<theme>.png in the temp folder)
  --cell      the size of a cell in pixels (default 700)

In a cell: north is the map's forward. The anchor is dark, pieces with a static grid
blue, pieces without one orange. An arrow shows where a piece looks, a thin line leads to
its parent. The inner circle is the plan's radius, the dashed one the radius bound.";

        public static int Main(string[] args)
        {
            if (args.Length == 0 || args[0].StartsWith("-"))
            {
                Console.WriteLine(Usage);
                return 1;
            }

            string themeId = args[0], output = null;
            int first = 1, last = 6, cell = 700;
            double slope = 0, ridges = 0;
            bool addOn = false;
            try
            {
                for (int i = 1; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--seeds":
                            string[] ends = args[++i].Split('-');
                            first = int.Parse(ends[0], CultureInfo.InvariantCulture);
                            last = ends.Length > 1 ? int.Parse(ends[1], CultureInfo.InvariantCulture) : first;
                            break;
                        case "--slope": slope = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                        case "--ridges": ridges = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                        case "--addon": addOn = true; break;
                        case "--out": output = args[++i]; break;
                        case "--cell": cell = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                        default: throw new FormatException("unknown option " + args[i]);
                    }
                }

                if (last < first || last - first >= 64)
                    throw new FormatException("--seeds takes up to 64 seeds, lowest first");
            }
            catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException || e is OverflowException)
            {
                Console.Error.WriteLine("Can't read the options: " + e.Message);
                Console.WriteLine(Usage);
                return 1;
            }

            ContentRegistry registry = Load(addOn);
            ThemeDef theme = registry.Themes.Values.FirstOrDefault(t => t.Id == themeId || t.Key == themeId);
            if (theme == null)
            {
                Console.Error.WriteLine("No theme " + themeId + ". There are: " + string.Join(", ", registry.Themes.Keys.OrderBy(k => k, StringComparer.Ordinal)));
                return 1;
            }

            var planet = new PlanetInfo { Generator = "EarthLike", HasAtmosphere = true };
            var site = new Vector3D(0, 300, 0);
            var jobs = new List<PlanJob>();
            var terrains = new List<ITerrain>();
            for (int seed = first; seed <= last; seed++)
            {
                RolledCluster rolled = ClusterRoll.Roll(registry, theme, planet, seed);
                if (rolled == null)
                {
                    Console.Error.WriteLine("The theme can't be rolled on " + planet.Generator + ".");
                    return 1;
                }

                ITerrain terrain = slope > 0 ? (ITerrain)new SlopeTerrain(slope, new Vector3D(1, 0, 2)) : new FlatTerrain();
                if (ridges > 0)
                    terrain = new RidgeTerrain(terrain, terrain.SurfaceAt(site), ridges, 3, 3.7);
                terrains.Add(terrain);
                jobs.Add(PlanRun.ToEnd(rolled, terrain, site));
            }

            string ground = (slope > 0 ? "a slope of " + slope.ToString("0.#", CultureInfo.InvariantCulture) + "°" : "level ground")
                + (ridges > 0 ? ", furrowed beyond " + ridges.ToString("0.#", CultureInfo.InvariantCulture) + " m" : "");
            output = output ?? Path.Combine(Path.GetTempPath(), "PlanPicture-" + theme.Id + ".png");
            Draw(jobs, terrains, theme.Key + " on " + ground, first, cell, output);

            Console.WriteLine(Path.GetFullPath(output));
            for (int i = 0; i < jobs.Count; i++)
                Console.WriteLine("seed " + (first + i) + ": " + Summary(jobs[i], terrains[i]));
            return 0;
        }

        private static ContentRegistry Load(bool addOn)
        {
            var files = new FolderContentFiles();
            if (addOn)
                files.AddMod(Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExampleAddOn"));
            files.AddMod(Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExample"));
            ContentRegistry registry = ContentLoader.Load(files, ExamplePrefabs.Game());
            UseRecordedMeasures(registry);
            return registry;
        }

        // Outside the game the example prefabs are stand-ins of a block or two. Their real
        // boxes are in the file the in-game test records, so the pieces get those: the size
        // and whether there is a static grid. The small grids stay the stand-ins'.
        private static void UseRecordedMeasures(ContentRegistry registry)
        {
            string file = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardTests", "Expected", "PrefabMeasures.txt");
            StructureDef structure = null;
            var found = new HashSet<string>();
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.StartsWith("Structure "))
                {
                    registry.Structures.TryGetValue(line.Substring(10).Trim(), out structure);
                }
                else if (structure != null && line.StartsWith("  box: "))
                {
                    float[] n = line.Substring(7).Split(new[] { '(', ')', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                        .Where(part => part != "to").Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                    structure.Piece.Box = new BoundingBox(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]));
                    structure.Piece.MeasuredBox = structure.Piece.Box;
                    found.Add(structure.Key);
                }
                else if (structure != null && line.StartsWith("  blocks: "))
                {
                    structure.Piece.HasStatic = line.EndsWith("static: yes");
                }
            }

            foreach (string key in registry.Structures.Keys.Where(key => !found.Contains(key)).OrderBy(key => key, StringComparer.Ordinal))
                Console.Error.WriteLine("No recorded measure for " + key + "; it is drawn as a stand-in.");
        }

        private static string Summary(PlanJob job, ITerrain terrain)
        {
            if (job.State == PlanState.Rejected)
                return "rejected: " + job.Rejection;

            string wrong = PlanChecker.Check(job.Plan, terrain, 0.001);
            return job.Plan.Pieces.Count + " pieces, " + job.Plan.Dropped.Count + " dropped, radius "
                + job.Plan.Radius.ToString("0.0", CultureInfo.InvariantCulture) + " of at most " + job.Plan.RadiusBound.ToString("0.0", CultureInfo.InvariantCulture)
                + " m, " + job.Samples + " samples" + (wrong == null ? "" : "; THE CHECKER SAYS: " + wrong);
        }

        private static void Draw(List<PlanJob> jobs, List<ITerrain> terrains, string title, int firstSeed, int cell, string output)
        {
            // One scale for all cells, so that they can be compared: the widest plan fills its cell.
            double reach = 10;
            foreach (PlanJob job in jobs)
            {
                if (job.State == PlanState.Planned)
                    reach = Math.Max(reach, job.Plan.Radius);
            }

            float scale = (float)((cell / 2.0 - 30) / reach);
            int columns = (int)Math.Ceiling(Math.Sqrt(jobs.Count));
            int rows = (jobs.Count + columns - 1) / columns;
            const int Header = 34;

            using (var picture = new Bitmap(columns * cell, Header + rows * cell, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(picture))
            using (var titleFont = new Font("Segoe UI", 13, FontStyle.Bold))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);
                g.DrawString(title + "   (grid 10 m)", titleFont, Brushes.Black, 8, 6);

                for (int i = 0; i < jobs.Count; i++)
                {
                    var area = new Rectangle(i % columns * cell, Header + i / columns * cell, cell, cell);
                    g.SetClip(area);
                    DrawCell(g, jobs[i], terrains[i], firstSeed + i, area, scale);
                    g.ResetClip();
                    g.DrawRectangle(Pens.Gray, area.X, area.Y, area.Width - 1, area.Height - 1);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
                picture.Save(output, ImageFormat.Png);
            }
        }

        private static void DrawCell(Graphics g, PlanJob job, ITerrain terrain, int seed, Rectangle area, float scale)
        {
            var middle = new PointF(area.X + area.Width / 2f, area.Y + area.Height / 2f);
            Func<Vector2D, PointF> at = map => new PointF(middle.X + (float)map.X * scale, middle.Y + (float)map.Y * scale);

            using (var text = new Font("Segoe UI", 9))
            using (var small = new Font("Segoe UI", 7.5f))
            using (var grid = new Pen(Color.FromArgb(232, 232, 232)))
            {
                for (float offset = 0; offset < area.Width / 2f; offset += 10 * scale)
                {
                    g.DrawLine(grid, middle.X + offset, area.Top, middle.X + offset, area.Bottom);
                    g.DrawLine(grid, middle.X - offset, area.Top, middle.X - offset, area.Bottom);
                    g.DrawLine(grid, area.Left, middle.Y + offset, area.Right, middle.Y + offset);
                    g.DrawLine(grid, area.Left, middle.Y - offset, area.Right, middle.Y - offset);
                }

                if (job.State == PlanState.Rejected)
                {
                    g.DrawString("seed " + seed + "\nrejected: " + job.Rejection, text, Brushes.Firebrick, new RectangleF(area.X + 6, area.Y + 6, area.Width - 12, area.Height - 12));
                    return;
                }

                ClusterPlan plan = job.Plan;
                using (var bound = new Pen(Color.Silver) { DashStyle = DashStyle.Dash })
                {
                    Circle(g, bound, middle, (float)plan.RadiusBound * scale);
                    Circle(g, Pens.DarkGray, middle, (float)plan.Radius * scale);
                }

                // Parents first, so that the pieces lie over the lines to them.
                using (var link = new Pen(Color.FromArgb(150, 110, 110, 110)))
                {
                    foreach (PlannedPiece piece in plan.Pieces)
                    {
                        if (piece.Parent >= 0)
                            g.DrawLine(link, at(piece.Spot), at(plan.Pieces[piece.Parent].Spot));
                    }
                }

                for (int i = 0; i < plan.Pieces.Count; i++)
                {
                    PlannedPiece piece = plan.Pieces[i];
                    Color colour = piece.Kind == PieceKind.Anchor ? Color.FromArgb(60, 60, 70)
                        : piece.Structure.Piece.HasStatic ? Color.FromArgb(52, 120, 190) : Color.FromArgb(225, 130, 40);

                    PointF[] corners = Enumerable.Range(0, 4).Select(c => at(piece.Footprint.Corner(c))).ToArray();
                    using (var fill = new SolidBrush(Color.FromArgb(110, colour)))
                    using (var edge = new Pen(colour, 1.5f))
                    using (var arrow = new Pen(colour, 1.5f) { CustomEndCap = new AdjustableArrowCap(4, 4) })
                    using (var ink = new SolidBrush(colour))
                    {
                        g.FillPolygon(fill, corners);
                        g.DrawPolygon(edge, corners);

                        PointF pivot = at(piece.Spot);
                        double length = Math.Max(2, Math.Min(piece.Footprint.Half.X, piece.Footprint.Half.Y));
                        g.DrawLine(arrow, pivot, at(piece.Spot + Headings.Direction(piece.Heading) * length));
                        g.FillEllipse(ink, pivot.X - 2.5f, pivot.Y - 2.5f, 5, 5);

                        PointF label = at(piece.Footprint.Centre);
                        g.DrawString(i + " " + Short(piece.Structure.Id), small, Brushes.Black, label.X + 3, label.Y + 3);
                    }
                }

                string wrong = PlanChecker.Check(plan, terrain, 0.001);
                string caption = "seed " + seed + ": " + plan.Pieces.Count + " pieces, radius " + plan.Radius.ToString("0.0", CultureInfo.InvariantCulture)
                    + " of at most " + plan.RadiusBound.ToString("0.0", CultureInfo.InvariantCulture) + " m";
                g.DrawString(caption, text, Brushes.Black, area.X + 6, area.Y + 6);
                if (wrong != null)
                    g.DrawString("checker: " + wrong, text, Brushes.Firebrick, new RectangleF(area.X + 6, area.Y + 24, area.Width - 12, 40));

                // What found no place, at the bottom.
                var dropped = plan.Dropped.GroupBy(d => Short(d.Structure.Id) + ": " + d.Reason).Select(group => (group.Count() > 1 ? group.Count() + " × " : "") + group.Key).ToList();
                if (dropped.Count > 0)
                {
                    string list = "dropped: " + string.Join("; ", dropped);
                    SizeF size = g.MeasureString(list, small, area.Width - 12);
                    g.DrawString(list, small, Brushes.DimGray, new RectangleF(area.X + 6, area.Bottom - size.Height - 6, area.Width - 12, size.Height + 2));
                }
            }
        }

        private static void Circle(Graphics g, Pen pen, PointF middle, float radius)
        {
            g.DrawEllipse(pen, middle.X - radius, middle.Y - radius, 2 * radius, 2 * radius);
        }

        // The example prefabs all start with the same tag.
        private static string Short(string id)
        {
            return id.StartsWith("(NPC-SY) ") ? id.Substring(9) : id;
        }
    }
}
