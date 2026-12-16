"""Replay delayed native HP and ambiguous helper casts through production models."""
from pathlib import Path
import subprocess
import tempfile
import unittest


class SurvivalEvidenceTests(unittest.TestCase):
    def test_confirmed_health_and_cast_evidence(self):
        root = Path(__file__).resolve().parents[1]
        models = '\n'.join((root/('WrathCombo/Engine/Selection/'+name+'.cs')).read_text().split('namespace WrathCombo.Engine.Selection;')[1]
                           for name in ['ConfirmedHealth','CastDamageAttribution','HealthTrend'])
        harness = r'''
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
MODELS
class Tests {
 static int checks;static void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
 static void Main(){
  var hp=new ConfirmedHealth();hp.Read(2,282230,282230,1000);
  Check(hp.Observe(1,0,2,-132049,282230,282230,1100),"First confirmed damage is accepted");
  Check(hp.Read(2,282230,282230,1100)==150181,"Captured 132049 hit is visible immediately, before delayed native HP");
  Check(!hp.Observe(1,0,2,-132049,282230,282230,1101)&&hp.Read(2,282230,282230,1101)==150181,"Duplicate effect cannot double-count damage");
  Check(hp.Read(2,150181,282230,1785)==150181,"Native HP catching up does not apply damage twice");
  hp.Acknowledge(1,2,150181,150181,282230,1800);Check(hp.Read(2,150181,282230,1801)==150181,"Late already-reconciled acknowledgement does not rewind HP");
  hp.Observe(2,0,2,39967,150181,282230,1900);Check(hp.Read(2,150181,282230,1900)==190148,"Confirmed healing is immediate too");
  hp.Acknowledge(2,2,190148,150181,282230,1910);Check(hp.Read(2,150181,282230,1920)==190148,"Authoritative acknowledgement stays effective while native HP lags");
  Check(hp.Read(2,190148,282230,2200)==190148,"Healing acknowledgement reconciles when native HP catches up");
  hp.Reset();hp.Read(1,100,100,1000);hp.Observe(1,0,1,-20,100,100,1100);hp.Observe(2,0,1,-20,60,100,1200);
  Check(hp.Read(1,60,100,1201)==60,"A native update containing both old and current effects is not double counted");
  hp.Reset();hp.Read(1,100,100,1000);hp.Observe(1,0,1,-20,80,100,1100);Check(hp.Read(1,80,100,1101)==80,"Native HP already updated at receipt is not decremented again");
  hp.Reset();hp.Read(1,100,100,1000);hp.Observe(1,0,1,-20,100,100,1100);hp.Observe(2,0,1,-30,100,100,1200);Check(hp.Read(1,80,100,1300)==50,"Partial native catch-up preserves later pending damage");
  hp.Reset();hp.Read(1,100,100,1000);hp.Observe(1,0,1,-20,100,100,1100);hp.Observe(2,0,1,10,100,100,1200);Check(hp.Read(1,80,100,1300)==90,"Damage and healing reconcile in sequence");
  hp.Reset();hp.Read(1,10,100,1000);hp.Observe(1,0,1,-1000,10,100,1100);Check(hp.Read(1,10,100,1100)==0,"Lethal damage clamps rather than unsigned underflow");
  hp.Reset();hp.Read(1,95,100,1000);hp.Observe(1,0,1,100,95,100,1100);Check(hp.Read(1,95,100,1100)==100,"Overhealing clamps at maximum HP");
  Check(hp.Read(1,95,100,2700)==95,"Lost confirmations expire rather than keeping phantom HP forever");
  hp.Reset();hp.Read(1,447103,447103,1000);Check(hp.Set(77,0,1,1,447103,447103,1100)&&hp.Read(1,447103,447103,1100)==1,"Actual HP-to-one effect is immediate");
  Check(!hp.Set(77,0,1,1,447103,447103,1101),"Scripted HP update is idempotent");
  Check(hp.Read(1,1,447103,1800)==1,"Scripted HP reconciles without another loss");
  hp.Observe(78,0,1,100000,1,447103,1900);Check(hp.Read(1,1,447103,1900)==100001,"Recovery after scripted HP-to-one remains effective");
  hp.Reset();hp.Observe(1,0,1,-20,80,100,1000);Check(hp.Read(1,80,100,1001)==80,"No baseline means no speculative second decrement on engine reload");
  var trend=new HealthTrend();trend.Observe(100,1000);trend.Observe(50,1050,force:true);Check(trend.ExpectedLoss(3,1050)==50,"Confirmed damage bypasses the ordinary 250 ms sampling delay");
  trend.Reset();trend.Observe(.001f,1100,force:true);Check(trend.ExpectedLoss(3,1100)==0,"Scripted HP reset is not extrapolated as continued damage");

  var a=new CastDamageAttribution();
  void Complete(long start,uint warning=1000){a.Frame([new(10,warning,0,start,start+6000,Vector3.Zero)],start+2000);a.Frame([],start+6050);}
  Complete(10000);Check(a.Observe(20,9020,true,Vector3.Zero,2000,2,132049,0,16600)!=null,"Captured boss/helper/action mismatch can be associated when unique and nearby");
  Check(a.Predict(10,1000,2,17000).Count==0,"One coincidence is insufficient for helper prediction");
  Complete(20000);a.Observe(21,9020,true,Vector3.Zero,2000,2,132049,0,26600);
  Check(a.Predict(10,1000,2,27000).Single().Damage==132049,"Second independent matching cast validates the helper pattern");
  Check(a.Predict(10,1000,3,27000).Count==0,"Damage does not transfer to an unobserved victim");
  Check(a.Predict(11,1000,2,27000).Count==0,"A different boss cannot inherit the mapping");
  Check(a.Predict(10,1001,2,27000).Count==0,"A different visible cast cannot inherit the mapping");
  Check(a.Predict(10,1000,2,150000).Count==0,"Old evidence expires");
  Complete(30000);Check(a.Predict(10,1000,2,37000).Count==0,"A completed cast without the expected damage invalidates the consecutive pattern");
  a.Reset();a.Frame([new(10,1000,0,10000,16000,Vector3.Zero),new(11,1001,0,10000,16000,Vector3.Zero)],12000);a.Frame([],16050);
  Check(a.Observe(20,9020,true,Vector3.Zero,2000,2,100,0,16600)==null,"Simultaneous plausible casts are not guessed");
  a.Reset();Complete(10000);Check(a.Observe(20,9020,true,new(30,0,0),2000,2,100,0,16600)==null,"Distant helper does not attach to the visible boss");
  Check(a.Observe(20,0,true,Vector3.Zero,2000,2,100,0,16600)==null,"An unknown helper type cannot provide association evidence");
  Check(a.Observe(20,9020,false,Vector3.Zero,2000,2,100,0,16600)==null,"An unrelated targetable actor is not treated as a helper");
  Check(a.Observe(20,9020,true,Vector3.Zero,7,2,100,0,16600)==null,"Auto-attacks cannot be mistaken for a cast result");
  a.Reset();a.Frame([new(10,1000,0,10000,16000,Vector3.Zero)],12000);a.Frame([],13000);
  Check(a.Observe(20,9020,true,Vector3.Zero,2000,2,100,0,16600)==null,"An interrupted cast cannot train a damage mapping");
  a.Reset();a.Frame([new(10,1000,0,10000,16000,Vector3.Zero)],12000);a.Frame([new(10,1000,0,16300-6000,16300,Vector3.Zero)],16300);
  Check(a.Observe(20,9020,true,Vector3.Zero,2000,2,100,0,16600)!=null,"A finished cast whose native timer briefly remains at zero is not duplicated");
  a.Reset();Complete(10000);a.Observe(20,9020,true,Vector3.Zero,2000,2,100,0,16600);Complete(20000);a.Observe(20,9021,true,Vector3.Zero,2001,2,100,0,26600);Complete(30000);a.Observe(20,9020,true,Vector3.Zero,2000,2,100,0,36600);
  Check(a.Predict(10,1000,2,37000).Count==0,"Alternating outcomes cannot be combined into a fictitious guaranteed double hit");
  a.Reset();Check(a.Predict(10,1000,2,37000).Count==0,"Duty/combat reset clears learned mappings");
  Console.WriteLine($"Survival evidence: {checks} production reconciliation and attribution checks passed.");
 }
}
'''.replace('MODELS', models)
        with tempfile.TemporaryDirectory() as directory:
            p = Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
