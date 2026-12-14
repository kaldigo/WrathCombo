"""Replay production icon registration with shared-ID aliases and async fallbacks."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method


class CustomIconRegistrationTests(unittest.TestCase):
    def test_shared_aliases_preserve_explicit_images(self):
        root = Path(__file__).resolve().parents[1]
        source = (root/'WrathCombo/Native/CustomActionManager.cs').read_text(encoding='utf-8-sig')
        register = method(source, '    public void Register(CustomAction action)')
        harness = r'''
record Texture(string Name);
class CustomAction(uint id, uint icon, string? path = null, Texture? texture = null) {
 public uint Id=id, IconId=icon; public string? CustomIconPath=path; public Texture? TextureForItems=texture;
}
class GameIconLookup { public uint IconId; public bool HiRes; }
class Provider {
 public int Lookups; public bool Missing;
 public Texture GetFromFileAbsolute(string path)=>new(path);
 public bool TryGetFromGameIcon(GameIconLookup lookup,out Texture texture){Lookups++;texture=new("game-"+lookup.IconId);return !Missing;}
}
class Logger {public void Debug(string message){}}
static class Svc {public static Logger Log=new();}
class Manager {
 public Dictionary<uint,CustomAction> _actions=new();
 public Dictionary<uint,Texture> _iconTextures=new();
 public Provider _texProv=new();
 PRODUCTION
}
class Tests {
 static int checks;
 static void Check(bool value,string reason){checks++;if(!value)throw new Exception(reason);}
 static void Main(){
  var m=new Manager();
  // Production order: ST/AoE images, PvP aliases, backup images, Pull/adaptive aliases.
  m.Register(new(1,1504,"SingleTargetDPS.png"));m.Register(new(2,1505,"AoEDPS.png"));
  m.Register(new(3,1504));m.Register(new(4,1505));
  Check(m._iconTextures[1504].Name=="SingleTargetDPS.png"&&m._iconTextures[1505].Name=="AoEDPS.png","PvP aliases preserve ST and AoE images");
  Check(m._texProv.Lookups==0,"Aliases do not request irrelevant native fallback textures");
  m.Register(new(5,1504,"SingleTargetDPS.png"));m.Register(new(6,1504));m.Register(new(7,1504));
  Check(m._iconTextures[1504].Name=="SingleTargetDPS.png","Pull and adaptive aliases preserve the backup image");
  Check(m._actions.Count==7,"Every alias still registers an action");
  m.Register(new(8,2000));Check(m._iconTextures[2000].Name=="game-2000","A native-only icon gets its fallback");
  m.Register(new(9,2000,"explicit.png"));Check(m._iconTextures[2000].Name=="explicit.png","An explicit image replaces a fallback");
  var item=new Texture("item");m.Register(new(10,2000,texture:item));m.Register(new(11,2000));
  Check(ReferenceEquals(m._iconTextures[2000],item),"Explicit item textures retain precedence over aliases");
  var missing=new Manager();missing._texProv.Missing=true;missing.Register(new(1,1504));
  Check(!missing._iconTextures.ContainsKey(1504),"A failed lookup does not reserve the icon key");
  missing.Register(new(2,1504,"late.png"));missing.Register(new(3,1504));
  Check(missing._iconTextures[1504].Name=="late.png","Late explicit image survives subsequent aliases");
  Console.WriteLine($"Custom icons: {checks} production registration checks passed.");
 }
}
'''.replace('PRODUCTION', register)
        with tempfile.TemporaryDirectory() as directory:
            p = Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
