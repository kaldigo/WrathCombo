using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.Networking.Http;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation.LegacyTaskManager;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using Lumina.Excel.Sheets;
using Newtonsoft.Json.Linq;
using PunishLib;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using WrathCombo.API.Enum;
using WrathCombo.AutoRotation;
using WrathCombo.Core;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Data;
using WrathCombo.Data.BattleData;
using WrathCombo.Data.Conflicts;
using WrathCombo.Native;
using WrathCombo.Resources.Localization.UI.MainWindow;
using WrathCombo.Services;
using WrathCombo.Services.ActionRequestIPC;
using WrathCombo.Services.IPC;
using WrathCombo.Services.IPC_Subscriber;
using WrathCombo.Window;
using WrathCombo.Window.Tabs;
using GenericHelpers = ECommons.GenericHelpers;

namespace WrathCombo;

/// <summary> Main plugin implementation. </summary>
public sealed partial class WrathCombo : IDalamudPlugin
{
    internal static TaskManager? TM;
    internal readonly ConfigWindow ConfigWindow;
    private readonly MajorChangesWindow _majorChangesWindow;
    internal readonly Engine.SettingsApi SettingsApi;
    private readonly Engine.TestingApi testingApi;
    private readonly FateStanceRestore fateStance = new();
    private readonly TargetHelper TargetHelper;
    internal static WrathCombo? P;
    private readonly WindowSystem ws;
    private static readonly SocketsHttpHandler httpHandler = new()
    {
        AutomaticDecompression = DecompressionMethods.All,
        ConnectCallback = new HappyEyeballsCallback().ConnectCallback,
    };
    internal readonly HttpClient HTTPClient = new(httpHandler) { Timeout = TimeSpan.FromSeconds(5) };
    internal Provider IPC;
    internal Search IPCSearch = null!;
    internal UIHelper UIHelper = null!;
    internal ActionRetargeting ActionRetargeting = null!;
    internal MovementHook MoveHook;
    internal CustomActionSetup CustomActions;
    //private readonly CustomActionListAddon _listAddon;

    internal static bool IsAprilFools => DateTime.UtcNow.Day == 1 && DateTime.UtcNow.Month == 4;

    private readonly TextPayload starterMotd = new("[Wrath Message of the Day] ");
    private static Job? jobID;
    private static bool EnteringInstancedContent
    {
        get
        {
            return field;
        }
        set
        {
            if (field != value)
            {
                if (Service.Configuration.RotationConfig.EnableInInstance && value)
                    Service.Configuration.RotationConfig.Enabled = true;

                if (Service.Configuration.RotationConfig.DisableAfterInstance && !value)
                    Service.Configuration.RotationConfig.Enabled = false;

                field = value;
            }
        }
    }

    public static readonly List<Job> DisabledJobsPVE =
    [
        //Job.ADV,
        //Job.AST,
        //Job.BLM,
        //Job.BLU,
        //Job.BRD,
        //Job.DNC,
        //Job.DOL,
        //Job.DRG,
        //Job.DRK,
        //Job.GNB,
        //Job.MCH,
        //Job.MNK,
        //Job.NIN,
        //Job.PCT,
        //Job.PLD,
        //Job.RDM,
        //Job.RPR,
        //Job.SAM,
        //Job.SCH,
        //Job.SGE,
        //Job.SMN,
        //Job.VPR,
        //Job.WAR,
        //Job.WHM
    ];

    public static readonly List<Job> DisabledJobsPVP = [];

    public static Job? JobID
    {
        get => jobID;
        private set
        {
            if (jobID != value && value != null)
                UpdateCaches(jobID != null, false, jobID == null);
            jobID = value;
        }
    }

    public static void UpdateCaches
        (bool onJobChange, bool onTerritoryChange, bool firstRun)
    {
        ActionRequestIPCProvider.ResetAllBlacklist();
        ActionRequestIPCProvider.ResetAllRequests();
        UpcomingPositionalHintService.Reset();
        CustomComboFunctions.CleanupExpiredLineOfSightCache();
        TM.DelayNext(1000);
        TM.Enqueue(() =>
        {
            if (!Player.Available)
                return false;

            P.ActionRetargeting.ClearCachedRetargets();
            if (onJobChange)
                PvEFeatures.OpenToCurrentJob(true);
            if (onJobChange || firstRun)
            {
                WrathOpener.CurrentOpener?.CacheReady = false;
                WrathOpener.CurrentOpener?.ResetOpener(); //Clears opener values, just in case
                WrathOpener.SelectOpener();
                Service.ActionReplacer.UpdateFilteredCombos();
                Svc.Framework.RunOnTick(Provider.BuildCachesAction());
                P.IPCSearch.UpdateActiveJobPresets();
                P.IPC.Leasing.SuspendLeases(CancellationReason.JobChanged);
            }

            if (onTerritoryChange || firstRun)
            {
                if (Content.InstanceContentRow?.RowId > 0)
                    EnteringInstancedContent = true;
                else if (Content.InstanceContentRow?.RowId == 0)
                    EnteringInstancedContent = false;

                BattleData.LoadCombatData(Content.TerritoryID);
            }

            return true;
        }, "UpdateCaches");
    }

    /// <summary> Initializes a new instance of the <see cref="WrathCombo"/> class. </summary>
    /// <param name="pluginInterface"> Dalamud plugin interface. </param>
    public WrathCombo(IDalamudPluginInterface pluginInterface)
    {
        if (pluginInterface.InstalledPlugins.Any(p => p.InternalName == "WrathFork"))
            throw new InvalidOperationException("Remove the legacy WrathFork installation, keeping its settings, before loading Wrath Combo.");
        var importedUpstream = Engine.ForkIdentityMigration.ImportOnce(pluginInterface.ConfigFile.FullName,
            json =>
            {
                // Validate using the same configuration model, without resolving source assembly metadata.
                if (Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(json,
                        new Newtonsoft.Json.JsonSerializerSettings { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.None }) is null)
                    throw new InvalidDataException("Legacy WrathFork configuration is empty.");
            });
        P = this;
        pluginInterface.Create<Service>();
        ECommonsMain.Init(pluginInterface, this, Module.All);
        if (importedUpstream) Svc.Log.Information("Migrated current WrathFork settings to WrathCombo; original settings were backed up.");
        PunishLibMain.Init(pluginInterface, "Wrath Combo");
        ActionRequestIPCProvider.Initialize();

        TM = new();
        RemoveNullAutos();
        Service.Configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Service.Address = new AddressResolver();
        Service.Address.Setup(Svc.SigScanner);
        MoveHook = new();
        CustomActions = new();
        PresetStorage.RemoveRedundantPresets();
        OpCodeConfigHelper.UpdateOpCodes();

        Service.ComboCache = new CustomComboCache();
        Service.ActionReplacer = new ActionReplacer();
        Service.AutoRotationController = new AutoRotationController();
        ActionRetargeting = new ActionRetargeting();
        ActionWatching.Enable();
        IPC = Provider.Init();
        PingPluginIPC.Init();
        ConflictingPluginsChecks.Begin();

        // Subscribe to language changes to update localized text if needed (Client != Selected UI)
        Svc.PluginInterface.LanguageChanged += Text.OnLanguageChanged;

        // Ensure startup culture matches Dalamud UI language
        var dalamudCulture = Svc.PluginInterface.UiLanguage.ToCulture();

        if (!Equals(CultureInfo.CurrentUICulture, dalamudCulture))
        {
            Text.OnLanguageChanged(Svc.PluginInterface.UiLanguage);
        }

        ConfigWindow = new ConfigWindow();
        Settings.SanitiseSettings();
        _majorChangesWindow = new MajorChangesWindow();
        ResetFeatures();
        SettingsApi = new Engine.SettingsApi();
        testingApi = new Engine.TestingApi(SettingsApi.Snapshot);
        TargetHelper = new();
        ws = new();
        ws.AddWindow(ConfigWindow);
        ws.AddWindow(_majorChangesWindow);
        ws.AddWindow(TargetHelper);

        Configuration.ConfigChanged += DebugFile.LoggingConfigChanges;

        Svc.PluginInterface.UiBuilder.Draw += ws.Draw;
        Svc.PluginInterface.UiBuilder.OpenMainUi += OnOpenMainUi;
        Svc.PluginInterface.UiBuilder.OpenConfigUi += OnOpenConfigUi;

        RegisterCommands();

        // Accord owns the server-bar automation control.

        Svc.ClientState.Login += PrintLoginMessage;

        Svc.Framework.Update += OnFrameworkUpdate;
        Svc.ClientState.TerritoryChanged += ClientState_TerritoryChanged;
        Svc.DutyState.DutyCompleted += Engine.PvpMatch.DutyCompleted;
        Svc.DutyState.DutyStarted += Engine.PvpMatch.DutyStarted;
        Svc.Toasts.ErrorToast += OnErrorToast;

        CustomComboFunctions.TimerSetup();

        // Starts Retarget list cleaning process after a delay
        Svc.Framework.RunOnTick(ActionRetargeting.ClearOldRetargets,
            TimeSpan.FromSeconds(60));

        Svc.Data.GameData.Options.PanicOnSheetChecksumMismatch = false; //Remove this once schema is stable

#if DEBUG
        VfxManager.Logging = true;
        ConfigWindow.IsOpen = true;
        Svc.Framework.RunOnTick(() =>
        {
            if (Service.Configuration.OpenToCurrentJob && Player.Available)
                HandleOpenCommand([""], forceOpen: true);
        });
#endif
    }

    private void OnErrorToast(ref SeString message, ref bool isHandled)
    {
        var txt = message.TextValue;
        if (Svc.Data.GetExcelSheet<LogMessage>().TryGetFirst(x => x.Text == txt, out var row))
        {
            if (row.RowId == 2288) //Aetherial Interference
            {
                if (AutoRotationController.cfg.Enabled)
                {
                    AutoRotationController.Paused = true;
                    DuoLog.Information($"Autorotation paused due to Aetherial Interference error. Will resume once party has left combat or autorotation is toggled off/on again.");
                }
            }
        }
    }

    private void RemoveNullAutos()
    {
        try
        {
            var save = false;
            if (!Svc.PluginInterface.ConfigFile.Exists) return;

            var json = JObject.Parse(File.ReadAllText(Svc.PluginInterface.ConfigFile.FullName));
            if (json["AutoActions"] is JObject autoActions)
            {
                var clone = autoActions.JSONClone();
                foreach (var a in clone)
                {
                    if (a.Key == "$type")
                        continue;

                    if (Enum.TryParse(typeof(Preset), a.Key, out _))
                        continue;

                    Svc.Log.Debug($"Couldn't find {a.Key}");
                    autoActions[a.Key].Parent.Remove();
                    save = true;
                }
            }
            if (save)
                File.WriteAllText(Svc.PluginInterface.ConfigFile.FullName, json.ToString());
        }
        catch (Exception e)
        {
            e.Log();
        }
    }

    private void ClientState_TerritoryChanged(uint territoryId)
    {
        ContentCheck.InvalidatePvP();
        Engine.PvpMatch.ResetExecution();
        fateStance.Reset();
        Engine.IntentRouting.Reset();
        UpdateCaches(false, true, false);
        Task.Run(StancePartner.CheckForIPCControl);
    }

    public const string OptionControlledByIPC =
        "(being overwritten by another plugin, check the setting in /wrath)";

    private void OnFrameworkUpdate(IFramework framework)
    {
        AccordDiagnostics.IntegrationTrace.Frame(() => new { Job = JobID, Territory = Svc.ClientState.TerritoryType,
            Combat = Svc.Condition[ConditionFlag.InCombat], Loading = Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51],
            Target = Svc.Targets.Target?.GameObjectId, Module = Engine.BossForecastProvider.Current?.Module });
        AccordDiagnostics.PerformanceTimings.Report();
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.Framework);
        try
        {
            #region Checks that don't require the Player to be loaded

            Configuration.ProcessSaveQueue();
            SettingsApi.Tick();
            testingApi.Tick();
            Engine.PvPIntentRouting.Tick();
            Engine.PvpMatch.Tick();

            //Hacky workaround to ensure it's always running
            CustomComboFunctions.IsMoving();

            #endregion

            // Skip Player-requiring code if not ready
            if (Player.Object is null ||
                !GenericHelpers.IsScreenReady() ||
                !Svc.ClientState.IsLoggedIn)
            {
                fateStance.Reset();
                return;
            }

            #region Checks and Updates that require the Player

            JobID = Player.Job;
            fateStance.Tick();

            PresetStorage.HandleCurrentConflicts();

            BlueMageService.PopulateBLUSpells();
            TargetHelper.Draw();

            ActionWatching.TickManualLimitBreak();
            if (!SettingsApi.HasConflict) AutoRotationController.Run();

            UpcomingPositionalHintService.Tick();

            if (Player.IsDead)
            {
                ActionRetargeting.ClearRetargetRecords();
                CustomComboFunctions.CleanupExpiredLineOfSightCache();
            }

            #endregion

            if (Service.Configuration.TankbusterTTS || Service.Configuration.TankbusterToast)
                CustomComboFunctions.PlayTankbusterAlert();

            if (Service.Configuration.AoEDamageTTS || Service.Configuration.AoEDamageToast)
                CustomComboFunctions.PlayGroupwideAlert();

            SimpleTargetState.ManageStateList();
        }
        catch (Exception ex)
        {
            ex.Log("Pls no crash game ty");
        }
    }

    private static void ResetFeatures()
    {
        // Enumerable.Range is a start and count, not a start and end.
        // Enumerable.Range(Start, Count)
        Service.Configuration.ResetFeatures("1.0.0.6_DNCRework", Enumerable.Range(4000, 150).ToArray());
        Service.Configuration.ResetFeatures("1.0.0.11_DRKRework", Enumerable.Range(5000, 200).ToArray());
        Service.Configuration.ResetFeatures("1.0.1.11_RDMRework", Enumerable.Range(13000, 999).ToArray());
        Service.Configuration.ResetFeatures("1.0.2.3_NINRework", Enumerable.Range(10000, 100).ToArray());
        Service.Configuration.ResetFeatures("1.0.4.21_SAMRework", Enumerable.Range(15000, 301).ToArray());
        Service.Configuration.ResetFeatures("1.0.4.21_SGERework", Enumerable.Range(14000, 100).ToArray());
    }

    private void DrawUI()
    {
        _majorChangesWindow.Draw();
        ConfigWindow.Draw();
    }

    private void PrintLoginMessage()
    {
        Svc.Framework.RunOnTick(ResetFeatures, TimeSpan.FromSeconds(5));

        if (!Service.Configuration.HideMessageOfTheDay)
            Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => PrintMotD());
    }

    private void PrintMotD()
    {
        try
        {
            var basicMessage = $"Welcome to WrathCombo v{GetType().Assembly
                .GetName().Version}!";
            using var motd =
                HTTPClient.GetAsync("https://raw.githubusercontent.com/PunishXIV/WrathCombo/main/res/motd.txt").Result;
            motd.EnsureSuccessStatusCode();
            var data = motd.Content.ReadAsStringAsync().Result;
            List<Payload> payloads =
            [
                starterMotd,
                EmphasisItalicPayload.ItalicsOn,
                string.IsNullOrEmpty(data) ? new TextPayload(basicMessage) : new TextPayload(data.Trim()),
                EmphasisItalicPayload.ItalicsOff
            ];

            Svc.Chat.Print(new XivChatEntry
            {
                Message = new SeString(payloads),
                Type = XivChatType.Echo
            });
        }

        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Unable to retrieve MotD");
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Used for non-static only window initialization")]
    public string Name => MainWindowUI.Wrath_Combo;

    /// <inheritdoc/>
    public void Dispose()
    {
        ActionRetargeting.Dispose();
        ConfigWindow.Dispose();
        Debug.Dispose();

        // Try to force a config save if there are some pending
        if (Configuration.SaveQueue.Count > 0)
            lock (Configuration.SaveQueue)
            {
                Configuration.SaveQueue.Clear();
                Service.Configuration.Save();
                Configuration.ProcessSaveQueue();
            }

        ws.RemoveAllWindows();
        SettingsApi.Dispose();
        testingApi.Dispose();
        Svc.DtrBar.Remove("Wrath Combo");
        Svc.DtrBar.Remove("Wrath Combo Opener");
        Configuration.ConfigChanged -= DebugFile.LoggingConfigChanges;
        Svc.Framework.Update -= OnFrameworkUpdate;
        Svc.ClientState.TerritoryChanged -= ClientState_TerritoryChanged;
        Svc.DutyState.DutyCompleted -= Engine.PvpMatch.DutyCompleted;
        Svc.DutyState.DutyStarted -= Engine.PvpMatch.DutyStarted;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= OnOpenConfigUi;
        Svc.PluginInterface.UiBuilder.Draw -= DrawUI;

        Service.ActionReplacer.Dispose();
        Service.ComboCache.Dispose();
        Service.AutoRotationController.Dispose();
        ActionWatching.Dispose();
        CustomComboFunctions.TimerDispose();
        IPC.Dispose();
        MoveHook.Dispose();
        CustomActions.Dispose();

        ConflictingPluginsChecks.Dispose();
        AllStaticIPCSubscriptions.Dispose();
        Svc.ClientState.Login -= PrintLoginMessage;
        ECommonsMain.Dispose();
        P = null;
    }

    private void OnOpenMainUi() =>
        HandleOpenCommand(forceOpen: true);

    internal void OnOpenConfigUi() =>
        HandleOpenCommand(tab: OpenWindow.Settings, forceOpen: true);
}
