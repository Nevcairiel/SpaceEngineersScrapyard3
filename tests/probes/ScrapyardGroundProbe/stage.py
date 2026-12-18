"""Assemble an isolated test tree and the standalone mod from tracked sources."""
from pathlib import Path
import hashlib
import io
import shutil
import subprocess
import sys
import zipfile

here = Path(__file__).resolve().parent
root = here.parents[2]
dest = Path(sys.argv[1]).resolve()
if dest == root or root in dest.parents or dest.exists():
    sys.exit("Use a new directory outside the checkout")
dest.mkdir(parents=True)
tree = dest / "Suite"
package = dest / "ScrapyardSignalProbe"
code = Path("mods/ScrapyardCore/Data/Scripts/Scrapyard")
cases = tree / "mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests"
src = tree / code
git = lambda *args: subprocess.check_output(["git", "-C", str(root), *args])
commit = git("rev-parse","HEAD").decode().strip()
with zipfile.ZipFile(io.BytesIO(git("archive","--format=zip",commit))) as archive:
    archive.extractall(tree)

def patch(path, before, after):
    text = path.read_text(encoding="utf-8")
    if text.count(before) != 1:
        raise ValueError(f"{path}: expected one occurrence of {before}")
    path.write_bytes(text.replace(before,after).encode())

# These hooks exist only in the staged build. Both peers and the suite use
# the identical planner. Fresh calls still take the original traversal.
plan = src / "Engine/Planning"
stand = plan / "PieceStand.cs"
trace = plan / "StandingPreview.cs"
patch(src / "Engine/Directing/Director.cs", "internal Func<bool> TraceEnabled;", "internal Func<bool> TraceEnabled = null;")
patch(src / "Engine/Authoring/PinXml.cs", "private static string Number(", "internal static string Number(")
patch(stand, "private static void Finish(", "internal static void Finish(")
patch(stand, "                    Start(terrain, piece.Box", """                    if (trace != null && trace.FixedAxes)
                    {
                        _ground = trace.Ground;
                        _right = trace.Right;
                        _forward = trace.Forward;
                        _up = trace.Up;
                    }
                    Start(terrain, piece.Box""")
patch(trace, "        public bool Complete", """        internal StandingTrace Capture => _trace;
        public bool Complete""")
patch(trace, "        public const int Limit", """        internal bool FixedAxes;
        internal GroundFit Fit;
        internal int LowIndex, HighIndex;
        internal readonly System.Collections.Generic.List<Extra> Checks =
            new System.Collections.Generic.List<Extra>();
        public const int Limit""")
patch(trace, "            Ground = ground;", """            Fit = samples.Fit;
            Ground = ground;""")
patch(trace, "            Reserve(reserved, ref n, low);", """            LowIndex = pivot && standing.Low == 0 ? -1 : low;
            HighIndex = pivot && standing.High == 0 ? -1 : high;
            Reserve(reserved, ref n, low);""")
text = stand.read_text(encoding="utf-8")
start = text.index("                        double pivot = standing.Bottom")
stop = text.index("                            if (trace != null)",start)
old = text[start:stop]
decision = old.replace("piece.Box.Min.Y","minY").replace("_samples.Fit.High","high").replace("piece.Grids[_grid - 1].Lowest","lowest")
decision = "\n".join(line[12:] for line in decision.splitlines())
patch(stand, old, """                        if (trace != null)
                            trace.Checks.Add(new Extra { High = _samples.Fit.High,
                                Lowest = piece.Grids[_grid - 1].Lowest, Count = _samples.Fit.Samples,
                                Peak = _samples.Surface[_samples.High] });
                        if (Small(piece.Box.Min.Y, _samples.Fit.High, piece.Grids[_grid - 1].Lowest, ref standing))
                        {
                            bool unreadable = standing.Failure == Unreadable;
""")
patch(stand, "if (double.IsNaN(depth)) trace.Count", "if (unreadable) trace.Count")
patch(stand, "        private static string Text(", """        internal static bool Small(float minY, double high, float lowest, ref Standing standing)
        {
""" + decision + """
                return true;
            }
            return false;
        }

        private static string Text(""")
patch(cases/"GameTestList.cs", "                new GroundPreviewTest(),",
      "                new GroundPreviewTest(),\n                new GroundProbe.GroundProbeCase(),")
patch(tree/"tools/InGameCases.txt", "ground-preview\n","ground-preview\nground-probe\n")
live = cases/"Cases/LiveSelectionTest.cs"
patch(live, '            var down = world.Down(trial.Site);', """            var subject = new GroundProbe.LiveTarget(_planets);
            try
            {
                int fixture = kind == SurfaceKind.Terrain ? 2 : 3;
                subject.PinGrid(fixture,_grids[name]);
                var shot = subject.Read(fixture,true);
                Require(subject.Current() && shot.Marks.Length == 6,"Live capture " + name);
                var map = GroundProbe.Fixtures.Terrain(shot.Planet);
                shot.Frame = GroundProbe.Basis.Read(map,shot.Site,shot.Facing);
                Require(shot.Frame.FindWitnesses(map,shot.Site),"Witness points");
                var packet = new GroundProbe.Packet { Action = GroundProbe.Op.Result, Mode = GroundProbe.Arm.D,
                    Run = Guid.NewGuid(), Session = Guid.NewGuid(), Data = shot };
                var data = GroundProbe.Wire.Encode(packet);
                var clone = GroundProbe.Wire.Decode(data).Data;
                var guard = new GroundProbe.Binding(clone);
                try
                {
                    Require(guard.Current() && GroundProbe.Work.SameGeometry(shot,subject.Read(fixture,false)), "Live refresh " + name);
                    MyLog.Default.WriteLineAndConsole("ScrapyardTests: ground-probe binding " + name + " wheels=" +
                        clone.Marks.Length + " packet=" + data.Length);
                }
                finally { guard.Stop(); }
            }
            finally { subject.Clear(); }
            var down = world.Down(trial.Site);""")
for trigger, indent in [('grid.Close();\n                    _service.Sweep();',20),('_part = grid.Split(remove);',12)]:
    pad = ' '*indent
    patch(live,pad+trigger,pad+"""var guard = new GroundProbe.Binding(new GroundProbe.Snapshot {
""" + pad + """    Anchor = grid.WorldMatrix, Reference = grid.EntityId, Members = new[] {grid.EntityId} });
""" + pad + """try
""" + pad + """{
""" + pad + """    Require(guard.Current(),"Missing initial binding");
""" + pad + '    ' + trigger + """
""" + pad + """    Require(!guard.Current(),"Stale bound grid");
""" + pad + """}
""" + pad + """finally { guard.Stop(); }""")
for file in (here/"Source").glob("*.cs"):
    shutil.copyfile(file,(plan if file.name == "Extra.cs" else src)/file.name)
for file in (here/"Tests").glob("*.cs"):
    shutil.copyfile(file, (cases/"Cases" if file.name.endswith(("Case.cs","Proof.cs")) else tree/"projects/ScrapyardUnitTests")/file.name)
# Whitelist the game adapters. No production session, spawner, commands,
# definitions, prefabs, client settings or Workshop metadata are shipped.
scripts = package/"Data/Scripts/GroundProbe"
shutil.copytree(src/"Engine",scripts/"Engine")
for file in list(src.glob("*.cs")) + [
    src/"Game"/(name+".cs") for name in ("GamePlayers","Directing/GameDirectorWorld","Directing/SafeZonesCheck",
    "Planning/PlanetTerrain","Authoring/SelectionWorld","Authoring/ParentWatch",
    "Authoring/GridSnapshot","Authoring/SupportArea")]:
    target = scripts/file.relative_to(src)
    target.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(file,target)
check = tree/"projects/ProbeBuild"
check.mkdir()
template = (tree/"projects/ScrapyardTests/ScrapyardTests.csproj").read_text()
template = template[:template.index("    <Compile Include=")] + r'''    <Compile Include="..\..\..\ScrapyardSignalProbe\Data\Scripts\**\*.cs" />
  </ItemGroup>
</Project>
'''
(check/"ProbeBuild.csproj").write_bytes(template.replace("ScrapyardTests","ProbeBuild").encode())
shutil.copyfile(tree/"projects/ScrapyardTests/mdk.ini",check/"mdk.ini")

def manifest(base,files,name):
    rows = [hashlib.sha256(f.read_bytes()).hexdigest()+"  "+f.relative_to(base).as_posix() for f in sorted(files)]
    (dest/name).write_bytes(("\n".join(rows)+"\n").encode())
manifest(package, [f for f in package.rglob("*") if f.is_file()], "Package.sha256")
manifest(tree, [f for f in tree.rglob("*") if f.is_file()], "Sources.sha256")
manifest(here,[f for f in here.rglob("*") if f.is_file() and "__pycache__" not in f.parts], "Inputs.sha256")
(dest/"base.txt").write_text(commit)
print(dest,commit,hashlib.sha256((dest/"Package.sha256").read_bytes()).hexdigest())
