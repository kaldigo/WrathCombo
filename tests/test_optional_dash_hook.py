"""Production diagnostic hook failure must not abort engine initialization."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method


class OptionalDashHookTests(unittest.TestCase):
    def test_allocation_enable_and_cleanup_boundaries(self):
        root=Path(__file__).resolve().parents[1]
        source=(root/'WrathCombo/CustomCombo/Functions/Movement.cs').read_text(encoding='utf-8-sig')
        production=method(source,'internal unsafe class MovementHook')
        debug=(root/'WrathCombo/Window/Tabs/Debug.cs').read_text(encoding='utf-8-sig')
        self.assertIn('P.MoveHook.Available ? IsDashing().ToString() : "Unavailable (diagnostic hook)"',debug)
        # Gameplay movement must retain the pre-existing AgentMap/Player checks.
        moving=method(source,'    public static unsafe bool IsMoving(')
        self.assertIn('agentMap->IsPlayerMoving || Player.IsJumping',moving)
        self.assertNotIn('MovementHook',moving)
        harness=r'''
using System.Reflection;
class SignatureAttribute(string signature):Attribute {public string? DetourName{get;set;}}
class AllocationFailure:Exception{}
class EnableFailure:Exception{}
class CleanupFailure:Exception{}
static class Fixture {
 public static bool FailInit,FailEnable,FailCleanup;
 public static int Warnings,Disposed,Initializations;
 public static object? LastHook;
 public static void Reset(){FailInit=FailEnable=FailCleanup=false;Warnings=Disposed=Initializations=0;LastHook=null;}
}
class Hook<T> : IDisposable where T:Delegate {
 public bool IsDisposed{get;private set;}public bool IsEnabled{get;private set;}
 public T Original=>default!;
 public void Enable(){if(Fixture.FailEnable)throw new EnableFailure();IsEnabled=true;}
 public void Dispose(){if(Fixture.FailCleanup)throw new CleanupFailure();if(IsDisposed)return;IsDisposed=true;IsEnabled=false;Fixture.Disposed++;}
}
static class Svc {
 public static Provider Hook=new();public static Logger Log=new();
}
class Provider {
 public void InitializeFromAttributes(object target){
  Fixture.Initializations++;
  if(Fixture.FailInit)throw new AllocationFailure();
  var field=target.GetType().GetField("_rmiWalkHook",BindingFlags.NonPublic|BindingFlags.Instance)!;
  Fixture.LastHook=Activator.CreateInstance(field.FieldType);field.SetValue(target,Fixture.LastHook);
 }
}
class Logger {public void Warning(Exception ex,string text){Fixture.Warnings++;}}
struct MoveControllerSubMemberForMine {public byte Dashing;}
PRODUCTION
unsafe class Tests {
 static int checks;
 static void Check(bool x,string reason){checks++;if(!x)throw new Exception(reason);}
 static void Main(){
  Fixture.Reset();Fixture.FailInit=true;
  using(var optional=new MovementHook()){
   Check(Fixture.Initializations==0,"Engine construction must not allocate this debug-only hook");
   Check(!optional.Available,"Allocation failure must return an unavailable optional hook instead of aborting load");
   Check(Fixture.Warnings==1,"Loss of diagnostic capability must be reported");
   Check(MovementHook.Instance==null,"No stale movement pointer after initialization failure");
   Check(!optional.Available&&Fixture.Initializations==1,"A failed diagnostic does not retry on every debug frame");
  }
  Fixture.Reset();Fixture.FailEnable=true;
  using(var optional=new MovementHook()){
   Check(!optional.Available,"Enable failure must not leave an available diagnostic hook");
   Check(Fixture.Disposed==1,"Dispose a hook created before Enable failed");
  }
  Check(Fixture.Disposed==1,"Disposing the unavailable wrapper again is safe");
  Fixture.Reset();var healthy=new MovementHook();
  Check(healthy.Available&&Fixture.Warnings==0,"Healthy initialization retains the debug observation");
  MoveControllerSubMemberForMine state=new(){Dashing=1};MovementHook.Instance=&state;
  healthy.Dispose();Check(!healthy.Available&&MovementHook.Instance==null,"Unload clears native pointer and availability");
  Fixture.Reset();Fixture.FailEnable=Fixture.FailCleanup=true;
  bool propagated=false;try{_=new MovementHook().Available;}catch(CleanupFailure){propagated=true;}
  Check(propagated,"An unsafe cleanup failure must still abort rather than leaving a potentially active hook");
  Console.WriteLine($"Optional dash hook: {checks} production allocation and cleanup checks passed.");
 }
}
'''.replace('PRODUCTION',production)
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
