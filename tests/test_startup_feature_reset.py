"""Replay the real startup migration with live-state access forbidden."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method


class StartupFeatureResetTests(unittest.TestCase):
    def test_fresh_install_and_saved_migrations_off_thread(self):
        root=Path(__file__).resolve().parents[1]
        helper=(root/'WrathCombo/Core/ConfigurationHelper.cs').read_text(encoding='utf-8-sig')
        reset=helper[helper.index('    [JsonProperty]\n    private static Dictionary<string, bool> ResetFeatureCatalog'):
                     helper.index('    #endregion',helper.index('    public void ResetFeatures('))]
        plugin=(root/'WrathCombo/WrathCombo.cs').read_text(encoding='utf-8-sig')
        startup=method(plugin,'    private static void ResetFeatures()')
        self.assertIn('Svc.Framework.RunOnTick(ResetFeatures, TimeSpan.FromSeconds(5));',plugin)
        self.assertNotIn('ContinueWith(_ => ResetFeatures())',plugin)
        harness=r'''
using System.Threading;
enum Preset {Dancer=4001,DarkKnight=5001,RedMage=13001,Ninja=10001,Samurai=15001,Sage=14001,Unrelated=22000}
record JobInfo(string JobName="Test");
record PresetData(string Name="Feature") {public JobInfo JobInfo=new();}
static class PresetStorage {
 public static int RuntimeCalls;
 public static Dictionary<Preset,PresetData> AllPresets=Enum.GetValues<Preset>().ToDictionary(p=>p,p=>new PresetData());
 public static bool IsEnabled(Preset p){RuntimeCalls++;throw new InvalidOperationException("Not on main thread!");}
}
class JsonPropertyAttribute:Attribute{}
static class Svc {public static Log Log=new();}class Log{public void Debug(string m){}}
static class DuoLog {public static List<string> Messages=new();public static void Error(string m)=>Messages.Add(m);}
class Configuration {
 public HashSet<Preset> EnabledActions=new();public int Saves;
 public void Save()=>Saves++;
 RESET
 public static void ClearCatalog()=>ResetFeatureCatalog.Clear();
}
static class Service {public static Configuration Configuration=new();}
class PluginStartup {
 STARTUP
 public static void Run()=>ResetFeatures();
}
class Tests {
 static int checks;
 static void Check(bool x,string why){checks++;if(!x)throw new Exception(why);}
 static async Task Main(){
  Configuration.ClearCatalog();
  await Task.Run(PluginStartup.Run);
  Check(Service.Configuration.Saves==6,"Fresh install completes every startup reset");
  Check(DuoLog.Messages.Count==0,"Fresh install does not report disabled features that were never enabled");
  Check(PresetStorage.RuntimeCalls==0,"Startup never enters live job/activity evaluation");
  Configuration.ClearCatalog();DuoLog.Messages.Clear();Service.Configuration=new();
  Service.Configuration.EnabledActions=new(){Preset.Dancer,Preset.RedMage,Preset.Unrelated};
  await Task.Run(PluginStartup.Run);
  Check(Service.Configuration.EnabledActions.SetEquals(new[]{Preset.Unrelated}),"Only saved features in the known migration ranges are reset");
  Check(DuoLog.Messages.Count(m=>m.StartsWith("- "))==2,"Only the two saved enabled features produce migration messages");
  Check(PresetStorage.RuntimeCalls==0,"Saved migrations do not read live overrides either");
  Service.Configuration.EnabledActions.Add(Preset.Dancer);DuoLog.Messages.Clear();
  await Task.Run(PluginStartup.Run);
  Check(Service.Configuration.EnabledActions.Contains(Preset.Dancer),"Completed reset markers preserve later user choices on reload/login");
  Check(DuoLog.Messages.Count==0,"Completed migrations do not repeat warnings");
  Console.WriteLine($"Startup feature reset: {checks} production migration checks passed.");
 }
}
'''.replace('RESET',reset).replace('STARTUP',startup)
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
