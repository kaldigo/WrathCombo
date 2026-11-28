using ECommons.DalamudServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RotationInterop;

// Identical adapter in both engines. No caller discovery, stack walks or configuration writes.
internal static class AccordAutomationRequests
{
    private static readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, string> Api =
        Svc.PluginInterface.GetIpcSubscriber<string, string>("Accord.ExternalAutomation.v1");
    internal static bool Available
    {
        get { try { return Api.HasFunction; } catch { return false; } }
    }

    internal static JObject? Send(string engine, string command, string source = "", bool enabled = false)
    {
        if (!Available) return null;
        try
        {
            var message = new JObject { ["Command"] = command, ["Engine"] = engine, ["Source"] = source, ["Enabled"] = enabled };
            var result = JObject.Parse(Api.InvokeFunc(message.ToString(Formatting.None)));
            return result.Value<int>("Version") == 1 && result.Value<bool>("Success") ? result : new JObject();
        }
        catch (System.Exception ex)
        {
            AccordDiagnostics.DiagnosticLog.Event("Automation.ExternalBridgeError",
                () => new { Engine = engine, Command = command, Source = source, Error = ex.Message }, engine + ":" + source);
            // A present controller must never fall through into independent engine execution.
            return new JObject();
        }
    }
}

