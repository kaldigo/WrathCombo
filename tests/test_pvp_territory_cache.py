"""Exercise the production content check with independently advancing territory and frame."""
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1] / "WrathCombo"


class PvPTerritoryTests(unittest.TestCase):
    def test_transition_before_next_frame_and_late_native_flags(self):
        source = (ROOT / "Data/ContentCheck.cs").read_text(encoding="utf-8-sig")
        start = source.index("    private static uint? pvpTerritory;")
        end = source.index("    /// <summary>", start)
        handler = (ROOT / "WrathCombo.cs").read_text(encoding="utf-8-sig")
        callback = handler.split("private void ClientState_TerritoryChanged(", 1)[1].split("\n    }", 1)[0]
        self.assertLess(callback.index("ContentCheck.InvalidatePvP()"), callback.index("UpdateCaches("))
        program = """
using System;
static class Svc {
    public static class ClientState { public static uint TerritoryType; }
    public static class Framework { public static DateTime LastUpdateUTC; }
}
enum ContentType { PVP, Other }
static class Content {
    public static int Reads;
    public static ContentType ContentType {
        get {
            Reads++;
            return Svc.ClientState.TerritoryType is 1032 or 554 ? global::ContentType.PVP : global::ContentType.Other;
        }
    }
}
static class GameMain {
    public static bool Area, Instance, Fail;
    public static int Reads;
    public static bool IsInPvPArea() {
        Reads++;
        if (Fail) throw new InvalidOperationException();
        return Area;
    }
    public static bool IsInPvPInstance() => Instance;
}
static class ContentCheck {
""" + source[start:end] + """
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    static void Main() {
        Svc.ClientState.TerritoryType = 1032;
        Check(IsInPVPContent, "CC on initial load");
        Svc.ClientState.TerritoryType = 641;
        Check(!IsInPVPContent, "CC to housing before callback");
        for (int i=0;i<1000;i++) Check(!IsInPVPContent, "stable housing");
        Check(Content.Reads==2 && GameMain.Reads==1, "hot path reused per-frame checks");
        Svc.ClientState.TerritoryType = 554;
        Check(IsInPVPContent, "Frontline in same frame");
        Svc.ClientState.TerritoryType = 641;
        GameMain.Area = true;
        Check(IsInPVPContent, "game still reporting PvP");
        GameMain.Area = false;
        Svc.Framework.LastUpdateUTC = Svc.Framework.LastUpdateUTC.AddMilliseconds(16);
        Check(!IsInPVPContent && Content.Reads==4, "late exit flag cleared next frame");
        GameMain.Instance = true;
        InvalidatePvP();
        Check(IsInPVPContent, "same territory reload invalidates both caches");
        GameMain.Instance = false;
        Svc.ClientState.TerritoryType = 0;
        GameMain.Fail = true;
        Check(!IsInPVPContent, "loading probe failure");
        GameMain.Fail = false;
        GameMain.Area = true;
        Check(IsInPVPContent, "retry failed probe in same frame");
        GameMain.Area = false;
        Svc.ClientState.TerritoryType = 641;
        Check(!IsInPVPContent, "no stale native flag after loading");
    }
}
"""
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            project = folder / "Transition.csproj"
            project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                               '<TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
            (folder / "Program.cs").write_text(program, encoding="utf-8")
            subprocess.run(["dotnet", "run", "--project", str(project), "-c", "Release"],
                           check=True, timeout=120)
