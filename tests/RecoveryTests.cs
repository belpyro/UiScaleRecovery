using System;
using System.Reflection;
using KSP.UI;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.UI;
using UiScaleRecovery;

internal static class RecoveryTests
{
    private static int passed;
    private static RecoveryAddon addon;
    private static UIMasterController Ui => UIMasterController.Instance;

    private static void Main()
    {
        Run("Reproduce stock stale-cache failure and restore all stock layers", CachedScale);
        Run("Synchronize constant scalers and preserve other scaling modes", Scalers);
        Run("Detect silent drift without focus or resolution notification", SilentDrift);
        Run("Recover a delayed second reset after focus returns", FocusAndLateReset);
        Run("Coalesce display event storms and wait for stable dimensions", Coalescing);
        Run("Restore on real time while gameplay is paused", PausedGame);
        Run("Wait for loading, a valid viewport, and an available UI", Loading);
        Run("Apply current settings rather than hard-coded startup values", ChangedSettings);
        Run("Support manual hotkey with automatic mode disabled", ManualHotkey);
        Run("Support toolbar with automatic mode and hotkey disabled", ManualToolbar);
        Run("Wait for application resume and focus", Suspended);
        Run("Reject invalid scale values without corrupting the cache", InvalidScales);
        Run("Restore cache after stock API failure and retry with backoff", FailedRepair);
        Run("Remove event handlers and recreate toolbar without duplicates", Lifecycle);
        Run("Recover observed 1440p to 4K drift before reporting success", ResolutionDrift);
        Run("Stop repeated mode requests when the driver rejects the target", RejectedResolution);
        Run("Honor new video settings without a hard-coded resolution", ChangedVideoSettings);
        Run("Leave intentional window resizing alone in automatic mode", WindowedResize);
        Run("Support manual video recovery in windowed mode", ManualWindowed);
        Run("Allow video mode recovery to be disabled independently", DisabledVideoRecovery);
        Console.WriteLine("PASS: " + passed + " UI scale regression scenarios.");
    }

    private static void Run(string name, Action test)
    {
        Reset();
        try { test(); passed++; Console.WriteLine("PASS: " + name); }
        finally { if (addon != null) Call("OnDestroy"); addon = null; }
    }

    private static void Reset()
    {
        Time.realtimeSinceStartup = 0;
        Time.timeScale = 1;
        Screen.width = 2560;
        Screen.height = 1440;
        Screen.fullScreen = true;
        Screen.ModeRequests = 0;
        Screen.RejectRequests = false;
        GameSettings.SCREEN_RESOLUTION_WIDTH = 2560;
        GameSettings.SCREEN_RESOLUTION_HEIGHT = 1440;
        GameSettings.FULLSCREEN = true;
        GameSettings.UI_SCALE = 1.1f;
        GameSettings.UI_SCALE_APPS = 1.3f;
        HighLogic.LoadedScene = GameScenes.SPACECENTER;
        UIMasterController.Instance = new UIMasterController();
        ConfigNode.Loaded = null;
        ApplicationLauncher.Instance = new ApplicationLauncher();
        ApplicationLauncher.Ready = true;
        Input.Held.Clear();
        Input.Down.Clear();
        ScreenMessages.Messages.Clear();
        Debug.Logs.Clear();
    }

    private static void Boot()
    {
        addon = new RecoveryAddon();
        Call("Awake");
        Call("Start");
    }

    private static void Call(string name, params object[] args)
    {
        typeof(RecoveryAddon).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(addon, args);
    }

    private static void Tick(float now)
    {
        Time.realtimeSinceStartup = now;
        Call("Update");
        Call("LateUpdate");
        Screen.EndFrame();
        Input.Down.Clear();
    }

    private static void Settled()
    {
        Tick(.8f);
        Tick(1.6f);
        Tick(3.2f);
    }

    private static void Equal(float expected, float actual, string message)
    {
        if (!Mathf.Approximately(expected, actual)) throw new Exception(message + ": expected=" + expected + ", actual=" + actual);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Restored()
    {
        foreach (var canvas in Ui.Stock) if (canvas != null) Equal(GameSettings.UI_SCALE, canvas.scaleFactor, "Stock canvas scale");
        if (Ui.appCanvas != null) Equal(GameSettings.UI_SCALE * GameSettings.UI_SCALE_APPS, Ui.appCanvas.scaleFactor, "App canvas scale");
        Equal(GameSettings.UI_SCALE, Ui.uiScale, "Controller cache");
    }

    private static void CachedScale()
    {
        Ui.SetScale(GameSettings.UI_SCALE);
        Equal(1, Ui.mainCanvas.scaleFactor, "Stock API reproduces stale cache");
        Check(ScaleRepair.NeedsRepair(Ui), "Cached scale must not hide drift");
        var independent = new Canvas { scaleFactor = 2.3f };
        Ui.uiCamera.orthographicSize = 540;
        ScaleRepair.Apply(Ui);
        Restored();
        Equal(720, Ui.uiCamera.orthographicSize, "UI camera projection");
        Equal(2.3f, independent.scaleFactor, "Independent mod canvas");
        Equal(1.1f, GameSettings.UI_SCALE, "Persisted UI setting");
        Equal(1.3f, GameSettings.UI_SCALE_APPS, "App multiplier");
        Check(!ScaleRepair.NeedsRepair(Ui), "A repaired UI should stop triggering repairs");
        Ui.debugCanvas = null;
        Ui.appCanvas = null;
        Ui.uiCamera = null;
        ScaleRepair.Apply(Ui);
        Restored();
    }

    private static void Scalers()
    {
        Ui.mainCanvas.Scaler = new CanvasScaler();
        Ui.appCanvas.Scaler = new CanvasScaler();
        Ui.tooltipCanvas.Scaler = new CanvasScaler { uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize, scaleFactor = 2 };
        Ui.dialogCanvas.Scaler = new CanvasScaler { enabled = false, scaleFactor = 3 };
        ScaleRepair.Apply(Ui);
        Equal(1.1f, Ui.mainCanvas.Scaler.scaleFactor, "Main scaler");
        Equal(1.43f, Ui.appCanvas.Scaler.scaleFactor, "App scaler multiplier");
        Equal(2, Ui.tooltipCanvas.Scaler.scaleFactor, "Resolution scaler policy");
        Equal(3, Ui.dialogCanvas.Scaler.scaleFactor, "Disabled scaler policy");
        Ui.mainCanvas.Scaler.scaleFactor = 1;
        Check(ScaleRepair.NeedsRepair(Ui), "Detect stale scaler even when canvas is correct");
    }

    private static void SilentDrift()
    {
        Boot();
        Settled();
        Ui.tooltipCanvas.scaleFactor = 1;
        Tick(4);
        Equal(1, Ui.tooltipCanvas.scaleFactor, "Allow the screen to settle first");
        Tick(4.8f);
        Restored();
        Tick(5.6f);
        Tick(7.2f);
        var calls = Ui.Calls;
        Tick(20);
        Check(Ui.Calls == calls, "Healthy UI should not be rebuilt on every poll");
    }

    private static void FocusAndLateReset()
    {
        Boot();
        Settled();
        Call("OnApplicationFocus", false);
        Ui.mainCanvas.scaleFactor = 1;
        Tick(10);
        Equal(1, Ui.mainCanvas.scaleFactor, "No repair in background");
        Call("OnApplicationFocus", true);
        Tick(10.8f);
        Restored();
        Ui.mainCanvas.scaleFactor = 1;
        Tick(11.6f);
        Restored();
        Tick(13.2f);
        Ui.mainCanvas.scaleFactor = 1;
        Tick(17);
        Tick(17.8f);
        Restored();
    }

    private static void Coalescing()
    {
        Boot();
        Tick(.5f);
        Display.Fire();
        Tick(.8f);
        GameEvents.onScreenResolutionModified.Fire(1920, 1080);
        Tick(1.2f);
        Check(Ui.Calls == 0, "Display events should postpone repair until stable");
        Screen.width = 1920;
        Screen.height = 1080;
        GameSettings.SCREEN_RESOLUTION_WIDTH = 1920;
        GameSettings.SCREEN_RESOLUTION_HEIGHT = 1080;
        Tick(1.5f);
        Tick(2.2f);
        Check(Ui.Calls == 0, "Dimension observation should also settle");
        Tick(2.3f);
        Restored();
        Equal(540, Ui.uiCamera.orthographicSize, "Resized camera");
    }

    private static void PausedGame()
    {
        Boot();
        Time.timeScale = 0;
        Settled();
        Restored();
        Check(Ui.Calls == 3, "All three passes should run while gameplay is paused");
    }

    private static void Loading()
    {
        Boot();
        HighLogic.LoadedScene = GameScenes.LOADING;
        Tick(10);
        Check(Ui.Calls == 0, "Do not repair loading UI");
        HighLogic.LoadedScene = GameScenes.LOADINGBUFFER;
        Tick(11);
        Check(Ui.Calls == 0, "Do not repair loading buffer");
        var savedUi = Ui;
        UIMasterController.Instance = null;
        HighLogic.LoadedScene = GameScenes.EDITOR;
        Tick(12);
        UIMasterController.Instance = savedUi;
        Screen.height = 0;
        Tick(13);
        Check(Ui.Calls == 0, "Do not apply a minimized viewport");
        Screen.height = 1440;
        Tick(14);
        Tick(14.8f);
        Restored();
    }

    private static void ChangedSettings()
    {
        Boot();
        Settled();
        GameSettings.UI_SCALE = 1.6f;
        GameSettings.UI_SCALE_APPS = .8f;
        GameEvents.onLevelWasLoadedGUIReady.Fire(GameScenes.FLIGHT);
        Tick(4);
        Restored();
        Equal(1.28f, Ui.appCanvas.scaleFactor, "Use current app multiplier");
    }

    private static void ConfigureManual(bool hotkeyEnabled)
    {
        ConfigNode.Loaded = new ConfigNode();
        ConfigNode.Loaded.Values["automaticRecovery"] = "False";
        ConfigNode.Loaded.Values["hotkeyEnabled"] = hotkeyEnabled.ToString();
    }

    private static void ManualHotkey()
    {
        ConfigureManual(true);
        Boot();
        Tick(1);
        Input.Down.Add(KeyCode.U);
        Tick(2);
        Check(Ui.Calls == 0, "Modifiers are required");
        Input.Held.Add(KeyCode.RightControl);
        Input.Held.Add(KeyCode.RightAlt);
        Input.Down.Add(KeyCode.U);
        Tick(3);
        Restored();
        Check(ScreenMessages.Messages.Count == 1, "Manual operation reports success once");
        Tick(4);
        Tick(6);
        Check(Ui.Calls == 3 && ScreenMessages.Messages.Count == 1, "Manual follow-up passes remain enabled");
        Ui.mainCanvas.scaleFactor = 1;
        Display.Fire();
        Tick(10);
        Tick(12);
        Equal(1, Ui.mainCanvas.scaleFactor, "Disabled automatic mode must stay disabled");
    }

    private static void ManualToolbar()
    {
        ConfigureManual(false);
        Boot();
        var button = ApplicationLauncher.Instance.Buttons[0];
        button.Selected = true;
        button.Click();
        Tick(0);
        Restored();
        Check(!button.Selected, "Toolbar action returns to unselected state");
    }

    private static void Suspended()
    {
        Boot();
        Call("OnApplicationPause", true);
        Tick(5);
        Check(Ui.Calls == 0, "Do not repair a suspended application");
        Call("OnApplicationPause", false);
        Tick(5.8f);
        Restored();
    }

    private static void InvalidScales()
    {
        Boot();
        foreach (var value in new[] { 0, -1, float.NaN, float.PositiveInfinity })
        {
            GameSettings.UI_SCALE = value;
            Tick(Time.realtimeSinceStartup + 1);
            Check(Ui.Calls == 0, "Invalid global scale must not reach stock API");
        }
        GameSettings.UI_SCALE = 1.1f;
        GameSettings.UI_SCALE_APPS = float.NaN;
        Tick(10);
        Check(Ui.Calls == 0, "Invalid app scale must not reach stock API");
        GameSettings.UI_SCALE_APPS = 1;
        Tick(11);
        Restored();
    }

    private static void FailedRepair()
    {
        Boot();
        Ui.Fail = true;
        Tick(.8f);
        Equal(1.1f, Ui.uiScale, "Restore cache after API exception");
        Check(Ui.Calls == 1, "Only one failing attempt");
        Tick(1);
        Check(Ui.Calls == 1, "Failure backoff");
        Ui.Fail = false;
        Tick(6);
        Tick(6.8f);
        Restored();
    }

    private static void Lifecycle()
    {
        Boot();
        Check(ApplicationLauncher.Instance.Buttons.Count == 1, "One toolbar button");
        GameEvents.onGUIApplicationLauncherReady.Fire();
        Check(ApplicationLauncher.Instance.Buttons.Count == 1, "No duplicate button");
        GameEvents.onGUIApplicationLauncherDestroyed.Fire();
        Check(ApplicationLauncher.Instance.Buttons.Count == 0, "Remove button when launcher is destroyed");
        GameEvents.onGUIApplicationLauncherReady.Fire();
        Check(ApplicationLauncher.Instance.Buttons.Count == 1, "Recreate button");
        Call("OnDestroy");
        addon = null;
        Check(ApplicationLauncher.Instance.Buttons.Count == 0, "Remove button on add-on destruction");
        Check(Display.Count == 0 && GameEvents.onScreenResolutionModified.Count == 0
            && GameEvents.onLevelWasLoadedGUIReady.Count == 0
            && GameEvents.onGUIApplicationLauncherReady.Count == 0
            && GameEvents.onGUIApplicationLauncherDestroyed.Count == 0, "Unsubscribe every event");
    }

    private static void ResolutionDrift()
    {
        ConfigureManual(true);
        Boot();
        ScaleRepair.Apply(Ui);
        Screen.width = 3840;
        Screen.height = 2160;
        Ui.uiCamera.orthographicSize = 1080;
        Check(!ScaleRepair.NeedsRepair(Ui), "Observed failure: scale cache and canvas are healthy at 4K");
        var calls = Ui.Calls;
        ApplicationLauncher.Instance.Buttons[0].Click();
        Tick(1);
        Equal(2560, Screen.width, "Restore configured width after frame ends");
        Equal(1440, Screen.height, "Restore configured height after frame ends");
        Check(Ui.Calls == calls && ScreenMessages.Messages.Count == 0, "Do not claim success in request frame");
        Tick(1.8f);
        Restored();
        Equal(720, Ui.uiCamera.orthographicSize, "Rebuild camera after mode transition");
        Check(ScreenMessages.Messages.Count == 1 && Screen.ModeRequests == 1, "Verify before success; one mode request");
        Equal(1.1f, GameSettings.UI_SCALE, "Do not compensate by changing global UI scale");

        // A later physical monitor switch must start a new recovery episode.
        Tick(3);
        Tick(5);
        ConfigNode.Loaded = null;
        typeof(RecoveryAddon).GetField("automatic", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(addon, true);
        Screen.width = 3840;
        Screen.height = 2160;
        Tick(7);
        Tick(7.8f);
        Tick(8.6f);
        Tick(9.4f);
        Equal(2560, Screen.width, "Automatic recovery of a later monitor switch");
        Restored();
        Check(Screen.ModeRequests == 2, "A successful episode resets its retry budget");
    }

    private static void RejectedResolution()
    {
        Boot();
        Screen.width = 3840;
        Screen.height = 2160;
        Screen.RejectRequests = true;
        ApplicationLauncher.Instance.Buttons[0].Click();
        Tick(0);
        Tick(.8f);
        Tick(3f);
        Tick(5.2f);
        Tick(7.4f);
        Check(Screen.ModeRequests == 3, "Bounded requests for an unsupported video mode");
        Check(ScreenMessages.Messages.Count == 1 && ScreenMessages.Messages[0].Contains("VideoModeFailed"),
            "Report failure instead of a misleading scale success");
        Tick(20);
        Call("OnApplicationFocus", false);
        Call("OnApplicationFocus", true);
        Tick(21);
        GameEvents.onLevelWasLoadedGUIReady.Fire(GameScenes.FLIGHT);
        Tick(30);
        Check(Screen.ModeRequests == 3, "Focus and scene callbacks must not create a retry loop");
        Screen.RejectRequests = false;
        ApplicationLauncher.Instance.Buttons[0].Click();
        Tick(31);
        Tick(31.8f);
        Equal(2560, Screen.width, "Explicit manual request resets exhausted budget");
        Check(Screen.ModeRequests == 4, "One fresh request after manual retry");
        Tick(32.6f);
        Restored();
    }

    private static void ChangedVideoSettings()
    {
        Boot();
        Settled();
        GameSettings.SCREEN_RESOLUTION_WIDTH = 1920;
        GameSettings.SCREEN_RESOLUTION_HEIGHT = 1080;
        Tick(4);
        Tick(4.8f);
        Tick(5.6f);
        Tick(6.4f);
        Equal(1920, Screen.width, "Read current configured width");
        Equal(1080, Screen.height, "Read current configured height");
        Equal(540, Ui.uiCamera.orthographicSize, "Projection for newly selected mode");
        Check(Screen.ModeRequests == 1, "Apply newly configured mode once");
    }

    private static void WindowedResize()
    {
        GameSettings.FULLSCREEN = false;
        Screen.fullScreen = false;
        Boot();
        Settled();
        Screen.width = 1920;
        Screen.height = 1080;
        Tick(4);
        Tick(4.8f);
        Check(Screen.ModeRequests == 0, "Do not fight window dragging or resizing");
        Equal(1920, Screen.width, "Preserve intentional window size");
        Equal(540, Ui.uiCamera.orthographicSize, "Still repair window UI camera");
    }

    private static void ManualWindowed()
    {
        ConfigureManual(false);
        GameSettings.FULLSCREEN = false;
        Screen.fullScreen = true;
        Screen.width = 3840;
        Screen.height = 2160;
        Boot();
        ApplicationLauncher.Instance.Buttons[0].Click();
        Tick(1);
        Check(!Screen.fullScreen, "Manual recovery applies configured windowed mode");
        Tick(1.8f);
        Equal(2560, Screen.width, "Manual recovery applies configured window size");
        Restored();
    }

    private static void DisabledVideoRecovery()
    {
        ConfigureManual(false);
        ConfigNode.Loaded.Values["restoreResolution"] = "False";
        Screen.width = 3840;
        Screen.height = 2160;
        Boot();
        ApplicationLauncher.Instance.Buttons[0].Click();
        Tick(1);
        Check(Screen.ModeRequests == 0, "Opt out of video mode changes");
        Equal(3840, Screen.width, "Preserve actual resolution when opted out");
        Equal(1080, Ui.uiCamera.orthographicSize, "Scale-only mode keeps current viewport");
        Restored();
    }
}
