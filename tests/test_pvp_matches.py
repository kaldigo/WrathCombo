"""Replay match decisions against the production policy without loading Dalamud."""
import pathlib
import subprocess
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]


class MatchTests(unittest.TestCase):
    def test_job_movement_and_threshold_wiring(self):
        import re
        root = ROOT / "WrathCombo"
        jobs = [p for p in (root / "Combos/PvP").glob("*.cs") if p.stem.lower().endswith("pvp")]
        self.assertGreaterEqual(len(jobs), 21)
        keys = dict(pair for p in jobs for pair in re.findall(
            r'(\w+)\s*=\s*new\("([^"]+)"', p.read_text(encoding="utf-8-sig")))
        policy = (root / "Engine/Selection/PvpMatchPolicy.cs").read_text()
        for setting in ("DNCPvP_WaltzThreshold", "RPRPvP_ArcaneCircleThreshold",
                        "BRDPvP_HarmonicArrowCharges", "DRGPvP_LOTD_Duration"):
            self.assertIn(f'"{keys[setting]}"', policy)
        dancer = (root / "Combos/PvP/DNCPVP.cs").read_text(encoding="utf-8-sig")
        self.assertLess(dancer.index("return OriginalHook(CuringWaltz)"), dancer.index("PvpActionPolicy.Earned"))
        self.assertLess(dancer.index("PvpActionPolicy.Earned"), dancer.index("PvpMatch.DancerDash"))
        self.assertLess(dancer.index("PvpMatch.DancerDash"), dancer.index("return HoningDance;"))
        execution = (root / "Engine/PvpExecution.cs").read_text()
        self.assertIn("if (!SelectionRuntime.Automatic || !Active) return true;", execution)
        self.assertIn("SafeLanding(u,true)", execution)
        self.assertIn("execution.CanRun(DisplayActive)", execution)

    def test_match_replays(self):
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder)
            (path / "Match.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
</Project>""")
            (path / "Movement.cs").write_bytes((ROOT / "WrathCombo/Engine/Selection/PvpActionPolicy.cs").read_bytes())
            (path / "Policy.cs").write_bytes((ROOT / "WrathCombo/Engine/Selection/PvpMatchPolicy.cs").read_bytes())
            (path / "Program.cs").write_text("""
using System;
using WrathCombo.Engine.Selection;
using static WrathCombo.Engine.Selection.PvpMatchPolicy;
using static WrathCombo.Engine.Selection.MatchMode;
using static WrathCombo.Engine.Selection.PvpActionPolicy;
using System.Numerics;
static void Check(bool ok,string scenario) { if(!ok) throw new Exception(scenario); }
foreach(uint map in new uint[]{376,431,554,888,1273,1313}) Check(Mode(map)==Frontline,"FL map");
foreach(uint map in new uint[]{1032,1033,1034,1058,1059,1060,1116,1117,1138,1139,1293,1294,1357,1358})
    Check(Mode(map)==Conflict,"CC map");
foreach(uint map in new uint[]{0,250,791}) Check(Mode(map)==None,"unsupported");
Check(Objective(Conflict,11350) && !Objective(Frontline,11350) && Objective(Frontline,4822) &&
    !Objective(Frontline,4838) && !Objective(Conflict,4822),"mode-specific objective");
var sam = new Threat(39630,61500,10000,9450,1,0,2,3,false,false,false,false,false);
Check(Decide(Conflict,sam,true,true,true)==Rescue.Recover,"CC 80.796 recover before Chiten");
Check(Decide(Conflict,sam with {Hp=24930,Lost=24150},true,true,true)==Rescue.Guard,"CC 81.296 preempt collapse");
var miracle=sam with {Hp=18598,Focus=4,HardControl=true};
Check(Decide(Conflict,miracle,true,true,true)==Rescue.Purify,"CC 82.796 Miracle");
Check(Decide(Conflict,miracle with {Guarded=true},true,true,true)==Rescue.HoldGuard,"protect pending Guard");
Check(Decide(Conflict,miracle with {Mp=1999},true,true,true)==Rescue.None,"no invalid cleanse");
var second=sam with {Hp=32550,Focus=3,Lost=19500};
Check(Decide(Conflict,second,true,true,true)==Rescue.Recover,"CC 117.875");
Check(Decide(Conflict,second with {Hp=24150,Lost=27900},true,true,true)==Rescue.Guard,"CC 118.375");
Check(Decide(Frontline,second,true,true,true)==Rescue.Guard,"earlier FL guard");
Check(Decide(Frontline,second with {Snared=true},true,true,true)==Rescue.Purify,"break dangerous bind");
Check(Decide(Conflict,sam with {Snared=true},true,true,true)==Rescue.Recover,"do not burn Purify");
Check(Decide(Conflict,sam with {Mp=2000,Hp=10000},false,false,true)==Rescue.Recover,"last MP");
Check(Decide(Conflict,sam,false,false,false)==Rescue.None,"manual toggles");
Check(Decide(None,sam,true,true,true)==Rescue.None,"no unsupported rescue");
Check(Decide(Conflict,sam with {Immune=true},true,true,true)==Rescue.None,"immune");
Check(Threshold("GNBPvP_CorundumThreshold",0,true)==75 && Threshold("SCHPvP_AdloThreshold",0,false)==72 &&
    Threshold("NINPvP_ST_FumaShuriken_RangedCharges",0,true)==0 && Threshold("SCHPvP_AdloThreshold",60,true)==60,"scoped defaults");
Check(AllyHealth(.62f,3)<AllyHealth(.55f,0) && AllyHealth(.24f,0)<AllyHealth(.28f,4),"pressure with critical floor");
var target=new MatchTarget(5,.8f,5000,0,0,0,false,false,false,false,false,false,true);
foreach(var mode in new[]{Conflict,Frontline}) {
 double baseline=Score(mode,target);
 Check(Score(mode,target with {Marked=true})>baseline && Score(mode,target with {Stop=true})<baseline,"marks");
 Check(Score(mode,target with {Retained=true})>baseline && Score(mode,target with {Contested=true})>baseline,"retention and objective");
 Check(Score(mode,target with {Mp=0,GuardSpent=true})>baseline,"defenses exhausted");
 Check(!Commit(mode,7,4,second,false) && Commit(mode,2,0,sam,false),"movement");
 Check(!Burst(mode,.3f,4,true,4,true) && Burst(mode,.3f,0,false,0,false),"guard and execution");
}
Check(Score(Conflict,target with {Focus=2})>Score(Conflict,target with {Hits=3}),"CC focus");
Check(Score(Frontline,target with {Focus=2})<Score(Frontline,target with {Hits=3}),"FL cluster");
Check(!CanRetry(4,0,true,false,false) && CanRetry(4,0,true,false,true) && CanRetry(4,0,false,false,false)
    && !CanRetry(4,5,false,true,true) && !CanRetry(null,0,false,true,true),"bounded retry");
Check(Threshold("DNCWaltzThreshold",0,false)==55 && Threshold("DNCWaltzThreshold",0,true)==75 &&
    Threshold("DNCWaltzThreshold",43,true)==43,"saved Dancer keys");
Check(Threshold("RPRPvPArcaneCircleOption",0,false)==55 && Threshold("RPRPvPArcaneCircleOption",0,true)==75 &&
    Threshold("RPRPvPImmortalStackThreshold",0,true)==0,"Reaper recovery and stack reserve");
Check(Threshold("DRGPvP_LOTD_Duration",0,false)==2 && Threshold("BRDPvP_HarmonicArrowCharges",0,false)==1 &&
    Threshold("DRGPvP_LOTD_HPValue",0,true)==0,"floor only invalid values");
var runner=new MatchExecution();
Check(runner.CanRun(false),"started");
Check(!runner.CanRun(true) && runner.CanRun(false),"display blocks only while visible");
runner.Complete();
Check(!runner.CanRun(false),"completed despite combat flag");
runner.Reset();
Check(runner.CanRun(false),"next match can run");
runner.Result(29422,10,0,1000,false);
Check(!runner.Ready(29422,10,0,1100) && runner.Ready(29422,11,0,1100) && runner.Ready(29422,10,579,1100)
    && runner.Ready(29711,10,0,1100),"unchanged failures only");
Check(runner.Ready(29422,10,0,1350),"retry resumes");
runner.Result(29422,10,0,1350,false);
Check(!runner.Ready(29422,10,0,2000),"repeat backs off");
runner.Result(29422,10,0,2100,true);
Check(runner.Ready(29422,10,0,2101),"accepted resets delay");
int calls=0;
for(int i=0;i<76;i++) {
 long now=i*120;
 if(!runner.Ready(29422,10,0,now)) continue;
 calls++;
 runner.Result(29422,10,0,now,false);
}
Check(calls>1 && calls<=9,"repeated rejection stays bounded");
runner.ClearRetry();
Check(runner.Ready(29422,10,0,9100),"manual priority resets delay");
Check(Destination(Vector3.Zero,new(0,0,14),0,false,out var to) && to==new Vector3(0,0,10),"En Avant facing");
Check(!Destination(Vector3.Zero,new(0,0,14),MathF.PI,false,out _),"avoid leaving attack range");
Check(Destination(Vector3.Zero,new(5,0,0),0,true,out var back) && back==new Vector3(-15,0,0),"Displacement away from target");
Check(!Destination(Vector3.Zero,Vector3.Zero,0,true,out _),"ambiguous backstep");
Check(!Landing(Frontline,0,4,5,false) && Landing(Frontline,4,1,2,true) &&
      Landing(Conflict,0,2,2,false) && !Landing(Frontline,0,2,2,false),"mode pressure");
Check(SpendDash(2,0,false,false,false) && !SpendDash(1,0,false,false,false) &&
    SpendDash(1,0,false,false,true) && SpendDash(1,0,false,true,false) &&
    !SpendDash(1,1,false,true,true) && !SpendDash(4,0,true,true,true),"charges, burst and proc protection");
Check(Earned(true,true,true,true)==41472 && Earned(false,true,true,true)==29420 &&
    Earned(false,false,true,true)==29419 && Earned(false,false,false,true)==29418 &&
    Earned(false,false,false,false)==0,"Dancer enhanced priority");
var timer=System.Diagnostics.Stopwatch.StartNew();
double total=0;
for(int frame=0;frame<10000;frame++)
 for(int enemy=0;enemy<48;enemy++) total+=Score(Frontline,target with {Distance=enemy,Focus=frame%4});
Check(double.IsFinite(total),"stress");
Console.WriteLine($"480000 policy rankings in {timer.ElapsedMilliseconds}ms (no game calls)");
""")
            subprocess.run(["dotnet","run","--project",str(path / "Match.csproj"),"-c","Release"],
                           check=True, timeout=120)

    def test_live_selection_boundary(self):
        engine = ROOT / "WrathCombo/Engine"
        code = (engine / "PvpExecution.cs").read_text()
        method = code[code.index("    internal static TargetDecision Choose("):code.index("    internal static bool? PresetDecision(")]
        snapshot = (engine / "PvpMatch.cs").read_text()
        unit = snapshot[snapshot.index("    private sealed record Unit("):snapshot.index("    private static readonly List<Vector3>")]
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder)
            (path / "Replay.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
</Project>""")
            for file in ("PvpMatchPolicy.cs","TargetSelection.cs"):
                (path / file).write_bytes((engine / "Selection" / file).read_bytes())
            (path / "Program.cs").write_text("""
using System;
using System.Numerics;
using System.Collections.Generic;
using WrathCombo.Engine.Selection;
enum TimedPath { PvpRanking }
static class PerformanceTimings { public static IDisposable? Measure(TimedPath p)=>null; }
static class DiagnosticLog { public static void Event(string name,Func<object> data)=>data(); }
static class SelectionRuntime { public static bool Automatic; }
static class Fixture {
    static readonly Dictionary<ulong,Unit> units=new();
    static readonly Dictionary<ulong,long> guards=new();
    static ulong sticky,ownTarget,candidate,loggedTarget,excluded;
    static bool engaged=true,deliberate;
    static long acquired,lastTargetLog,stickyUntil;
    static MatchMode Mode=MatchMode.Conflict;
    static void Refresh() {}
""" + unit + method + """
    static void Main() {
        var a=new TargetActor(1,new(2,0,0),0,true,false,.9f);
        var b=new TargetActor(2,new(4,0,0),0,true,false,.5f);
        var view=new TargetSelectionInput(Vector3.Zero,0,new(10,0),new(true,false,false,false,true),[a,b],[a,b],[]);
        units[1]=new(1,a.Position,true,true,0,0,.9f,5000,false,false,false);
        units[2]=new(2,b.Position,true,true,0,0,.5f,5000,false,true,false);
        void Check(ulong? hard,ulong? expected) {
            var result=Choose(view,hard,100);
            if(result.Recipient!=expected)throw new Exception($"Expected {expected}, got {result.Recipient}");
        }
        Check(null,2);
        view=view with {Overrides=[new(TargetSource.Selected,1)]};
        Check(1,1);
        view=view with {Candidates=[a with {Eligible=false},b]};
        Check(1,null);
        SelectionRuntime.Automatic=true;
        Check(1,2);
        view=view with {Candidates=[a,b], Overrides=[]};
        Check(1,1);
        ownTarget=1;Check(1,2);
        excluded=2;Check(1,1);
        excluded=0;
        units[2]=units[2] with {Guarded=true};
        Check(null,1);
        units[1]=units[1] with {Stop=true};
        Check(null,null);
        Mode=MatchMode.Frontline;
        units[1]=units[1] with {Stop=false,Player=false};
        Check(null,null);Check(1,1);
    }
}
""")
            subprocess.run(["dotnet","run","--project",str(path / "Replay.csproj"),"-c","Release"],
                           check=True, timeout=120)
