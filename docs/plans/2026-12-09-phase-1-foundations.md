# Phase 1: Foundations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A repository in which the core mod loads in the game, pure engine code is unit-tested
with `dotnet test`, and a testing mod runs in-game tests and writes a result file.

**Architecture:** Three mod folders under `mods/` are linked into the game's Mods folder. Project
files sit under `projects/` and compile the script files in the mod folders, so nothing is copied on
build. The testing mod's script folder links the core's script folder, so the game compiles the
core and the in-game tests into one assembly.

**Tech Stack:** C# 6 for everything the game compiles (the game's compiler is fixed to
`LanguageVersion.CSharp6`); .NET Framework 4.8; MDK2 packages for game references and whitelist
analyzers (`Mal.Mdk2.References` 2.2.8, `Mal.Mdk2.ModAnalyzers` 2.1.15, no packager); xUnit for
unit tests; PowerShell for the link script.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §13a (and §4.2 *Ranges are inclusive* for
task 3). Until task 1 the file is in the repository root. Roadmap:
`docs/plans/2026-12-09-roadmap.md`.

## Global Constraints

- **Hendrik reviews every task and makes every commit.** A task ends with "Stop for review".
  Do not commit, and do not start the next task before the review.
- Mod names: `ScrapyardCore`, `ScrapyardExample`, `ScrapyardTests`. Namespace `Scrapyard` for the
  core, `Scrapyard.Tests` for in-game tests.
- Script files the game compiles use C# 6 only and only whitelisted types.
- The game compiles each first-level folder under `Data\Scripts` as its own assembly
  (`MyScriptManager.LoadScripts`). All scripts of one mod therefore sit under one such folder:
  `Data\Scripts\Scrapyard` in the core, `Data\Scripts\ScrapyardTests` in the testing mod.
- `Scrapyard\Engine` is pure logic: no game calls. `Scrapyard\Game` holds everything that
  touches the game.
- The core never uses its own mod name or folder, for storage paths or anything else.
- Numbers in text are read and written with the invariant culture.
- Ask Hendrik when something is unclear. Do not assume.

## Review Focus

1. **The link script meets an existing folder or link.** Removing a link must never delete the
   files it points to, and a real folder in the way must be left alone with an error. (Task 4)
2. **Decimal comma.** On a German system `"2.5-4"` must still parse as 2.5 to 4. (Task 3)
3. **Malformed ranges.** `""`, `"a"`, `"6-4"`, `"-3"`, `"1-2-3"` and `" 4 - 6 "` each have a
   defined result. (Task 3)
4. **An in-game test that throws or never finishes.** The run records a failure and goes on to
   the next test. (Task 5)
5. **A stale result file.** A result file from an earlier run can't be mistaken for the current
   one. (Task 5)

## File Structure

```
Scrapyard.sln
Directory.Build.props                 shared settings; path to the game's Bin64
.gitignore
docs/                                 design, notes, plans
mods/
  ScrapyardCore/
    metadata.mod
    Data/Scripts/Scrapyard/
      Engine/                         pure logic
        IRandom.cs, SeededRandom.cs, IntRange.cs, FloatRange.cs
      Game/
        ScrapyardSession.cs           the core's session component
  ScrapyardExample/
    metadata.mod
    Scrapyard/Manifest.xml            placeholder, filled in phase 3
  ScrapyardTests/
    metadata.mod
    Data/Scripts/ScrapyardTests/
      Core/                           link to ScrapyardCore/Data/Scripts/Scrapyard (not in git)
      Tests/
        IGameTest.cs, GameTestRunner.cs, GameTestSession.cs, GameTestList.cs
        Cases/CoreIsLinkedTest.cs
projects/
  ScrapyardCore/ScrapyardCore.csproj          compiles the core's scripts
  ScrapyardTests/ScrapyardTests.csproj compiles the in-game tests
  ScrapyardUnitTests/ScrapyardUnitTests.csproj xUnit
tools/
  Link-Mods.ps1
```

---

### Task 1: Repository layout and the core project

**Files:**
- Move: `Scrapyard-Reimplementation-Design.md`, `Scrapyard-Implementation-Notes.md` → `docs/`
  (with `git mv`, staged only)
- Create: `Scrapyard.sln`, `Directory.Build.props`
- Create: `projects/ScrapyardCore/ScrapyardCore.csproj`, `projects/ScrapyardCore/mdk.ini`
- Create: `mods/ScrapyardCore/metadata.mod`
- Create: `mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/ScrapyardSession.cs`
- Modify: `.gitignore`

**Interfaces:**
- Produces: MSBuild property `SpaceEngineersBin` (default
  `E:\Games\Steam\steamapps\common\SpaceEngineers\Bin64`, overridable in an untracked
  `Directory.Build.local.props`); assembly `ScrapyardCore`; class
  `Scrapyard.Game.ScrapyardSession : MySessionComponentBase`.

- [ ] **Step 1: Move the two documents to `docs/` and update `.gitignore`**

Add to `.gitignore`: `bin/`, `obj/`, `.vs/`, `/Directory.Build.local.props`,
`/mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Core`. Keep the existing
`/Reference Addons/` entry.

- [ ] **Step 2: Write `Directory.Build.props`**

Sets `SpaceEngineersBin` with the default above, imports `Directory.Build.local.props` when it
exists, and sets `Platforms` to `x64` and `Configurations` to `Debug;Release`.

- [ ] **Step 3: Write `projects/ScrapyardCore/ScrapyardCore.csproj`**

Follow `D:\Modding\SpaceEngineers\Mods\BlockPicker\BlockPicker.csproj` with these differences:
no `Mal.Mdk2.ModPackager`; no `AdditionalFiles` for content; `RootNamespace` `Scrapyard`;
`AssemblyName` `ScrapyardCore`; and the sources come from the mod folder:

```xml
<ItemGroup>
  <Compile Include="..\..\mods\ScrapyardCore\Data\Scripts\Scrapyard\**\*.cs" LinkBase="Scrapyard" />
</ItemGroup>
```

Keep `LangVersion` 6, `TargetFramework` `net48` and `GenerateAssemblyInfo` off. (Changed
during task 1: the whitelist analyzer also checks the generated assembly-attribute file and
rejects it, so `InternalsVisibleTo` can't be used. Types the unit tests need are `public`.)
Copy `mdk.ini` from BlockPicker (`type=mod`).

- [ ] **Step 4: Write the core's session component and mod metadata**

`ScrapyardSession` is a session component with update order `NoUpdate`. In `LoadData` it writes
one line to the game log with `MyLog.Default.WriteLineAndConsole`: `Scrapyard: core loaded`.
`metadata.mod` follows BlockPicker's. (Changed during task 1: no `modinfo.sbmi`. The game
writes that file when a mod is published; it holds the owner's Steam id and Workshop id.)

- [ ] **Step 5: Build**

Run: `dotnet build Scrapyard.sln -c Debug`
Expected: build succeeds, 0 errors.

- [ ] **Step 6: Prove the whitelist analyzer sees the linked sources**

Temporarily add `System.IO.File.ReadAllText("x");` to `ScrapyardSession.LoadData`.
Run: `dotnet build Scrapyard.sln -c Debug`
Expected: an MDK analyzer diagnostic naming `System.IO.File` as prohibited. Remove the line and
build again: 0 warnings from the analyzer.
If no diagnostic appears, stop and report: the analyzer isn't covering linked files, and the
project layout needs Hendrik's decision.

- [ ] **Step 7: Stop for review**

---

### Task 2: Unit test project and the pure-code rule

**Files:**
- Create: `projects/ScrapyardUnitTests/ScrapyardUnitTests.csproj`
- Create: `projects/ScrapyardUnitTests/RepositoryPaths.cs`
- Create: `projects/ScrapyardUnitTests/EngineIsPureTests.cs`
- Create: `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/IRandom.cs`
- Create: `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/SeededRandom.cs`
- Test: `projects/ScrapyardUnitTests/SeededRandomTests.cs`

**Interfaces:**
- Consumes: assembly `ScrapyardCore`, property `SpaceEngineersBin` (task 1).
- Produces:
  - `static string RepositoryPaths.Root` (walks up from the test assembly to the folder holding
    `Scrapyard.sln`) and `static string RepositoryPaths.EngineSource`
    (`mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine`).
  - `namespace Scrapyard.Engine`:
    `public interface IRandom { int NextInt(int minInclusive, int maxInclusive); double NextDouble(); }`
  - `public sealed class SeededRandom : IRandom { public SeededRandom(int seed); }`
    `NextDouble` returns a value in [0, 1).

- [ ] **Step 1: Write the test project**

`net48`, latest C# language version, packages `xunit`, `xunit.runner.visualstudio` and
`Microsoft.NET.Test.Sdk` (latest stable versions that support `net48`), a project reference to
`ScrapyardCore`, and a reference to `$(SpaceEngineersBin)\VRage.Math.dll` with `Private` true,
so vector types load when tests run. Add the project to the solution.

- [ ] **Step 2: Write the failing tests**

```csharp
public class SeededRandomTests
{
    [Fact]
    public void SameSeedGivesSameSequence()
    {
        var a = new SeededRandom(42); var b = new SeededRandom(42);
        for (int i = 0; i < 100; i++) Assert.Equal(a.NextInt(0, 1000), b.NextInt(0, 1000));
    }

    [Fact]
    public void NextIntIncludesBothEnds()
    {
        var r = new SeededRandom(1); var seen = new HashSet<int>();
        for (int i = 0; i < 1000; i++) seen.Add(r.NextInt(4, 6));
        Assert.Equal(new[] { 4, 5, 6 }, seen.OrderBy(x => x));
    }

    [Fact]
    public void NextIntWithEqualEndsReturnsThatValue() =>
        Assert.Equal(7, new SeededRandom(1).NextInt(7, 7));

    [Fact]
    public void NextIntRejectsReversedEnds() =>
        Assert.Throws<ArgumentException>(() => new SeededRandom(1).NextInt(6, 4));
}

public class EngineIsPureTests
{
    // Engine code may only import these namespaces.
    static readonly string[] Allowed = { "System", "VRageMath", "Scrapyard.Engine" };

    [Fact]
    public void EngineFilesImportOnlyAllowedNamespaces()
    {
        var bad = new List<string>();
        foreach (var file in Directory.GetFiles(RepositoryPaths.EngineSource, "*.cs", SearchOption.AllDirectories))
            foreach (var line in File.ReadAllLines(file))
            {
                var m = Regex.Match(line, @"^\s*using\s+(?:static\s+)?([\w.]+)\s*;");
                if (m.Success && !Allowed.Any(a => m.Groups[1].Value == a || m.Groups[1].Value.StartsWith(a + ".")))
                    bad.Add(Path.GetFileName(file) + ": " + m.Groups[1].Value);
            }
        Assert.Empty(bad);
    }

    [Fact]
    public void EngineFilesNeverNameTheGameGateway()
    {
        var bad = Directory.GetFiles(RepositoryPaths.EngineSource, "*.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\b(MyAPIGateway|Sandbox\.|SpaceEngineers\.)"))
            .Select(Path.GetFileName);
        Assert.Empty(bad);
    }
}
```

- [ ] **Step 3: Run the tests to see them fail**

Run: `dotnet test Scrapyard.sln`
Expected: compile error, `SeededRandom` not defined.

- [ ] **Step 4: Implement `IRandom` and `SeededRandom`**

`SeededRandom` wraps `System.Random`. `NextInt` throws `ArgumentException` when
`minInclusive > maxInclusive`.

- [ ] **Step 5: Run the tests**

Run: `dotnet test Scrapyard.sln`
Expected: all pass.

- [ ] **Step 6: Prove the purity test bites**

Temporarily add `using Sandbox.ModAPI;` to `SeededRandom.cs`. Run `dotnet test`: 
`EngineFilesImportOnlyAllowedNamespaces` fails naming `SeededRandom.cs`. Remove the line.

- [ ] **Step 7: Stop for review**

---

### Task 3: Ranges

Design §4.2: a count, gap or distance is a single number or a range `min-max`, and ranges
include both ends everywhere.

**Files:**
- Create: `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/IntRange.cs`
- Create: `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/FloatRange.cs`
- Test: `projects/ScrapyardUnitTests/IntRangeTests.cs`, `projects/ScrapyardUnitTests/FloatRangeTests.cs`

**Interfaces:**
- Consumes: `IRandom` (task 2).
- Produces, in `Scrapyard.Engine`:
  - `public struct IntRange { public readonly int Min; public readonly int Max; public IntRange(int min, int max); public static bool TryParse(string text, out IntRange range, out string error); public int Roll(IRandom random); }`
  - `public struct FloatRange` with the same members on `double`; `Roll` returns
    `Min + random.NextDouble() * (Max - Min)`.
  - `TryParse` never throws. On failure `error` is a short English sentence that names the
    text, for the loader's validation messages in phase 3.

- [ ] **Step 1: Write the failing tests**

```csharp
public class IntRangeTests
{
    [Theory]
    [InlineData("3", 3, 3)]
    [InlineData("4-6", 4, 6)]
    [InlineData(" 4 - 6 ", 4, 6)]
    [InlineData("0-0", 0, 0)]
    public void ParsesNumbersAndRanges(string text, int min, int max)
    {
        Assert.True(IntRange.TryParse(text, out var r, out var error));
        Assert.Null(error); Assert.Equal(min, r.Min); Assert.Equal(max, r.Max);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("a")] [InlineData("6-4")]
    [InlineData("-3")] [InlineData("1-2-3")] [InlineData("2.5")] [InlineData("4-")]
    public void RejectsEverythingElse(string text)
    {
        Assert.False(IntRange.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void RollIncludesBothEnds()
    {
        var range = new IntRange(4, 6); var r = new SeededRandom(3); var seen = new HashSet<int>();
        for (int i = 0; i < 1000; i++) seen.Add(range.Roll(r));
        Assert.Equal(new[] { 4, 5, 6 }, seen.OrderBy(x => x));
    }
}

public class FloatRangeTests
{
    [Theory]
    [InlineData("2.5-4", 2.5, 4.0)]
    [InlineData("10", 10.0, 10.0)]
    [InlineData("0.5 - 0.5", 0.5, 0.5)]
    public void ParsesNumbersAndRanges(string text, double min, double max)
    {
        Assert.True(FloatRange.TryParse(text, out var r, out _));
        Assert.Equal(min, r.Min); Assert.Equal(max, r.Max);
    }

    [Fact]
    public void ParsesWithDecimalPointOnAGermanSystem()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.True(FloatRange.TryParse("2.5-4", out var r, out _));
            Assert.Equal(2.5, r.Min);
            Assert.False(FloatRange.TryParse("2,5-4", out _, out _));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Theory]
    [InlineData("")] [InlineData("a")] [InlineData("6-4")] [InlineData("-3")]
    [InlineData("1-2-3")] [InlineData("NaN")] [InlineData("1e400")]
    public void RejectsEverythingElse(string text) =>
        Assert.False(FloatRange.TryParse(text, out _, out _));

    [Fact]
    public void RollStaysInsideTheRange()
    {
        var range = new FloatRange(2.5, 4); var r = new SeededRandom(5);
        for (int i = 0; i < 1000; i++) Assert.InRange(range.Roll(r), 2.5, 4.0);
    }
}
```

- [ ] **Step 2: Run to see them fail**

Run: `dotnet test Scrapyard.sln`
Expected: compile error, `IntRange` not defined.

- [ ] **Step 3: Implement `IntRange` and `FloatRange`**

Values are never negative, so `-` is always the separator. Parse numbers with
`NumberStyles.None` (int) and `NumberStyles.AllowDecimalPoint` (double) and
`CultureInfo.InvariantCulture`; reject infinities. The constructor throws `ArgumentException`
when `min > max` or `min < 0`. Remember C# 6 in these files: no `out var`, no tuples.

- [ ] **Step 4: Run the tests**

Run: `dotnet test Scrapyard.sln`
Expected: all pass, including the purity tests from task 2.

- [ ] **Step 5: Stop for review**

---

### Task 4: Mod folders and the link script

**Files:**
- Create: `mods/ScrapyardExample/metadata.mod`, `modinfo.sbmi`, `Scrapyard/Manifest.xml`
- Create: `mods/ScrapyardTests/metadata.mod`
- Create: `tools/Link-Mods.ps1`

**Interfaces:**
- Produces: `tools/Link-Mods.ps1 [-GameModsPath <path>] [-Remove]`. Default `GameModsPath` is
  `$env:APPDATA\SpaceEngineers\Mods`. It creates four directory junctions:

  | Link | Target |
  |------|--------|
  | `<GameModsPath>\ScrapyardCore` | `mods\ScrapyardCore` |
  | `<GameModsPath>\ScrapyardExample` | `mods\ScrapyardExample` |
  | `<GameModsPath>\ScrapyardTests` | `mods\ScrapyardTests` |
  | `mods\ScrapyardTests\Data\Scripts\ScrapyardTests\Core` | `mods\ScrapyardCore\Data\Scripts\Scrapyard` |

- [ ] **Step 1: Write the mod skeletons**

`Manifest.xml` is the placeholder
`<ScrapyardManifest SchemaVersion="1" Id="ScrapyardExample" />`.

- [ ] **Step 2: Write `Link-Mods.ps1`**

Rules, each one checked in step 3:
- A link that already points to the right target is left alone ("ok").
- A link that points elsewhere is replaced.
- A real folder or file in the way is never touched: print an error naming it and exit with
  code 1 after handling the other links.
- `GameModsPath` missing: error and exit code 1, create nothing.
- Removing or replacing a link deletes only the link, never the target's contents. Use
  `[System.IO.Directory]::Delete($path, $false)` on the junction; never `Remove-Item -Recurse`.
- `-Remove` deletes the four links, under the same rules.
- Create junctions with `New-Item -ItemType Junction`; they need no admin rights.

- [ ] **Step 3: Test the script against a scratch folder**

Run each, with `$t` a new empty folder under `$env:TEMP`:

| Run | Expected |
|-----|----------|
| `tools\Link-Mods.ps1 -GameModsPath $t` | three junctions in `$t`, the `Core` junction in the testing mod; exit code 0 |
| the same again | four lines "ok"; nothing changed; exit code 0 |
| `tools\Link-Mods.ps1 -GameModsPath $t -Remove` | links gone; `mods\ScrapyardCore\Data\Scripts\Scrapyard\Engine\IntRange.cs` still exists |
| create a real folder `$t\ScrapyardCore` holding a file, then link | error naming it; the file still exists; the other links created; exit code 1 |
| `-GameModsPath` pointing to a folder that doesn't exist | error; exit code 1 |

Then run `git status`: the `Core` junction's files are not listed (the `.gitignore` entry from
task 1 covers them).

- [ ] **Step 4: Link into the real game folder**

Run: `tools\Link-Mods.ps1`
Expected: exit code 0; `%AppData%\SpaceEngineers\Mods` lists the three mods.

- [ ] **Step 5: Stop for review**

---

### Task 5: In-game test runner

**Files:**
- Create: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/IGameTest.cs`
- Create: `.../Tests/GameTestRunner.cs`, `.../Tests/GameTestSession.cs`, `.../Tests/GameTestList.cs`
- Create: `.../Tests/Cases/CoreIsLinkedTest.cs`
- Create: `projects/ScrapyardTests/ScrapyardTests.csproj`, `projects/ScrapyardTests/mdk.ini`
- Test: `projects/ScrapyardUnitTests/GameTestRunnerTests.cs`

**Interfaces:**
- Consumes: `IntRange`, `SeededRandom` (tasks 2, 3); the `Core` junction (task 4).
- Produces, in `Scrapyard.Tests`:

```csharp
public enum GameTestStatus { Running, Passed, Failed }

public sealed class GameTestContext
{
    public int Tick;          // ticks since this test started, 0 on the first call
    public string Message;    // set by the test when it fails
}

public interface IGameTest
{
    string Name { get; }
    int TimeoutTicks { get; }
    GameTestStatus Update(GameTestContext context);   // called once per tick until not Running
}

// Pure: no game calls, so it is unit-tested.
public sealed class GameTestRunner
{
    public GameTestRunner(IList<IGameTest> tests);
    public bool IsDone { get; }
    public void Tick();                 // advances the current test by one tick
    public string Report(string runId); // the result file's text, complete or not
}

public static class GameTestList { public static IList<IGameTest> All(); }
```

  Result file `ScrapyardTestResults.txt`, one line each, `\n` endings:

```
RUN <runId>
PASS <name>
FAIL <name>: <message>
DONE passed=<n> failed=<m>
```

  The `DONE` line is present only when every test has finished.

- [ ] **Step 1: Write `ScrapyardTests.csproj`**

Like `ScrapyardCore.csproj` (MDK references and analyzers, C# 6, `net48`), with a project
reference to `ScrapyardCore` and these sources:

```xml
<Compile Include="..\..\mods\ScrapyardTests\Data\Scripts\ScrapyardTests\Tests\**\*.cs" LinkBase="Tests" />
```

Do not include the `Core` junction; the project reference stands in for it. Add the project to
the solution and reference it from `ScrapyardUnitTests`.

- [ ] **Step 2: Write the failing unit tests for the runner**

A small `FakeTest` in the test file returns a scripted list of statuses, or throws.

```csharp
public class GameTestRunnerTests
{
    [Fact] public void ReportBeforeTheEndHasNoDoneLine()
    {
        var runner = new GameTestRunner(new IGameTest[] { new FakeTest("a", 10, GameTestStatus.Running) });
        runner.Tick();
        Assert.Equal("RUN r1\n", runner.Report("r1"));
        Assert.False(runner.IsDone);
    }

    [Fact] public void PassAndFailAreReportedInOrder()
    {
        var runner = Run(new FakeTest("a", 10, GameTestStatus.Running, GameTestStatus.Passed),
                         new FakeTest("b", 10, GameTestStatus.Failed) { FailMessage = "height 3.2, expected 1.0" });
        Assert.Equal("RUN r1\nPASS a\nFAIL b: height 3.2, expected 1.0\nDONE passed=1 failed=1\n", runner.Report("r1"));
    }

    [Fact] public void AThrowingTestFailsAndTheRunGoesOn()
    {
        var runner = Run(new FakeTest("a", 10) { Throws = new InvalidOperationException("boom") },
                         new FakeTest("b", 10, GameTestStatus.Passed));
        Assert.Contains("FAIL a: InvalidOperationException: boom\n", runner.Report("r1"));
        Assert.Contains("PASS b\n", runner.Report("r1"));
    }

    [Fact] public void ATestThatNeverFinishesTimesOut()
    {
        var never = new FakeTest("a", 3, GameTestStatus.Running) { RepeatLast = true };
        var runner = Run(never, new FakeTest("b", 10, GameTestStatus.Passed));
        Assert.Contains("FAIL a: timed out after 3 ticks\n", runner.Report("r1"));
        Assert.Equal(3, never.Calls);
    }

    [Fact] public void ContextTickStartsAtZeroForEachTest()
    {
        var a = new FakeTest("a", 10, GameTestStatus.Running, GameTestStatus.Passed);
        var b = new FakeTest("b", 10, GameTestStatus.Passed);
        Run(a, b);
        Assert.Equal(new[] { 0, 1 }, a.SeenTicks); Assert.Equal(new[] { 0 }, b.SeenTicks);
    }

    [Fact] public void MessagesAreKeptOnOneLine()
    {
        var runner = Run(new FakeTest("a", 10, GameTestStatus.Failed) { FailMessage = "line1\r\nline2" });
        Assert.Contains("FAIL a: line1 line2\n", runner.Report("r1"));
    }

    [Fact] public void AnEmptyListIsDoneAtOnce()
    {
        var runner = new GameTestRunner(new IGameTest[0]);
        Assert.True(runner.IsDone);
        Assert.Equal("RUN r1\nDONE passed=0 failed=0\n", runner.Report("r1"));
    }

    static GameTestRunner Run(params IGameTest[] tests)
    {
        var runner = new GameTestRunner(tests);
        for (int i = 0; i < 1000 && !runner.IsDone; i++) runner.Tick();
        Assert.True(runner.IsDone);
        return runner;
    }
}
```

- [ ] **Step 3: Run to see them fail**

Run: `dotnet test Scrapyard.sln`
Expected: compile error, `GameTestRunner` not defined.

- [ ] **Step 4: Implement `IGameTest.cs` and `GameTestRunner`**

One test runs at a time, one `Update` per `Tick`. A test still `Running` when its `Tick` count
reaches `TimeoutTicks` fails with `timed out after <n> ticks`. An exception fails the test with
`<exception type name>: <message>`. A failure with no message reports `FAIL <name>: (no message)`.

- [ ] **Step 5: Run the unit tests**

Run: `dotnet test Scrapyard.sln`
Expected: all pass.

- [ ] **Step 6: Write the session component, the list and the first case**

- `GameTestSession`: a session component updated before simulation. It does nothing unless
  `MyAPIGateway.Session.IsServer`. On the first update it creates the runner from
  `GameTestList.All()` and writes the report (only the `RUN` line), so a stale file from an
  earlier run is replaced at once. It calls `Tick` every update, and when the runner is done it
  writes the report once more and logs `Scrapyard tests: passed=<n> failed=<m>` with
  `MyLog.Default.WriteLineAndConsole`. `runId` is `DateTime.UtcNow` in round-trip format.
  The file is written with
  `MyAPIGateway.Utilities.WriteFileInLocalStorage("ScrapyardTestResults.txt", typeof(GameTestSession))`.
- `CoreIsLinkedTest` (name `core-is-linked`, timeout 1): passes when
  `typeof(Scrapyard.Engine.IntRange).Assembly == typeof(CoreIsLinkedTest).Assembly` and
  `IntRange.TryParse("4-6", …)` gives 4 and 6. It proves the game compiled the core's sources
  into the testing mod's assembly through the link.
- `GameTestList.All()` returns that one case.

Before using `Type.Assembly` in a mod script, check that the whitelist analyzer accepts it. If
it doesn't, the case checks only `IntRange.TryParse`, and step 8 confirms the single assembly
from the game log instead.

- [ ] **Step 7: Build**

Run: `dotnet build Scrapyard.sln -c Debug` and `dotnet test Scrapyard.sln`
Expected: 0 errors, no analyzer diagnostics, all tests pass.

- [ ] **Step 8: Run in the game (manual, with Hendrik)**

1. In the game, create a new creative world named `SY Test` (any planet start) with the single
   local mod `ScrapyardTests`, and load it.
2. Find `ScrapyardTestResults.txt` under `%AppData%\SpaceEngineers\Storage` (the game puts it in
   a folder named after the mod).
   Expected content: `RUN <time>`, `PASS core-is-linked`, `DONE passed=1 failed=0`.
3. In the newest `%AppData%\SpaceEngineers\SpaceEngineers*.log`, expected: one line
   `Scrapyard: core loaded`, one line `Scrapyard tests: passed=1 failed=0`, and no compile
   errors for `ScrapyardTests`.
4. Create a second world with the single local mod `ScrapyardCore` and load it. Expected in the
   log: `Scrapyard: core loaded` and no compile errors.

If the game doesn't compile the files behind the `Core` junction (the log shows
`IntRange` unknown), stop and report. The fallback from the design is a copy step in the link
script, and that is Hendrik's decision.

- [ ] **Step 9: Record what the game did**

Add to `docs/Scrapyard-Implementation-Notes.md`, under *Testing and tooling*: whether the
script loader follows the junction, the exact folder the result file landed in, and that each
first-level folder under `Data\Scripts` becomes its own assembly.

- [ ] **Step 10: Stop for review**
