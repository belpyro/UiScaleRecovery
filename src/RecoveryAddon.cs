using System;
using System.IO;
using KSP.Localization;
using KSP.UI;
using KSP.UI.Screens;
using UnityEngine;

namespace UiScaleRecovery
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class RecoveryAddon : MonoBehaviour
    {
        private const string LogPrefix = "[UiScaleRecovery] ";
        private const float SettleSeconds = .75f;
        private const float WatchSeconds = .5f;
        private bool automatic = true, hotkeyEnabled = true, restoreResolution = true;
        private readonly VideoModeRecovery videoMode = new VideoModeRecovery();
        private bool requireControl = true, requireAlt = true, requireShift;
        private KeyCode hotkey = KeyCode.U;
        private bool focused = true, suspended, notify;
        private int remainingPasses, width, height;
        private bool fullscreen;
        private float nextPass, nextWatch;
        private string reason = "Startup";
        private ApplicationLauncherButton button;
        private Texture2D icon;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            LoadOptions();
            GameEvents.onScreenResolutionModified.Add(ResolutionChanged);
            GameEvents.onLevelWasLoadedGUIReady.Add(SceneReady);
            GameEvents.onGUIApplicationLauncherReady.Add(CreateButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveButton);
            Display.onDisplaysUpdated += DisplaysChanged;
            width = Screen.width;
            height = Screen.height;
            fullscreen = Screen.fullScreen;
            ScheduleAutomatic("Startup");
            Debug.Log(LogPrefix + "Initialized v1.1.0; automatic=" + automatic + "; restoreResolution=" + restoreResolution
                + "; hotkey=" + hotkey + ".");
        }

        private void Start() => CreateButton();

        private void LoadOptions()
        {
            var path = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "UiScaleRecovery", "PluginData", "settings.cfg");
            try
            {
                var root = ConfigNode.Load(path);
                var node = root == null ? null : root.GetNode("UI_SCALE_RECOVERY");
                if (node == null) return;
                ReadBool(node, "automaticRecovery", ref automatic);
                ReadBool(node, "restoreResolution", ref restoreResolution);
                ReadBool(node, "hotkeyEnabled", ref hotkeyEnabled);
                ReadBool(node, "requireControl", ref requireControl);
                ReadBool(node, "requireAlt", ref requireAlt);
                ReadBool(node, "requireShift", ref requireShift);
                KeyCode parsed;
                if (Enum.TryParse(node.GetValue("hotkey"), true, out parsed)
                    && Enum.IsDefined(typeof(KeyCode), parsed) && parsed != KeyCode.None) hotkey = parsed;
            }
            catch (Exception ex) { Debug.LogWarning(LogPrefix + "Unable to read settings: " + ex); }
        }

        private static void ReadBool(ConfigNode node, string name, ref bool value)
        {
            bool parsed;
            if (bool.TryParse(node.GetValue(name), out parsed)) value = parsed;
        }

        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (value) ScheduleAutomatic("FocusReturned");
        }

        private void OnApplicationPause(bool value)
        {
            suspended = value;
            if (!value) ScheduleAutomatic("ApplicationResumed");
        }

        private void ResolutionChanged(int newWidth, int newHeight) => ScheduleAutomatic("ResolutionChanged");
        private void DisplaysChanged() => ScheduleAutomatic("DisplaysChanged");
        private void SceneReady(GameScenes scene) => ScheduleAutomatic("SceneReady");

        private void ScheduleAutomatic(string trigger)
        {
            if (!automatic) return;
            // Coalesce event storms; all delays use real time, including at pause.
            reason = trigger;
            remainingPasses = 3;
            nextPass = Time.realtimeSinceStartup + SettleSeconds;
        }

        private void RequestManual()
        {
            videoMode.ResetAttempts();
            reason = "Manual";
            remainingPasses = 3;
            nextPass = Time.realtimeSinceStartup;
            notify = true;
            if (button != null) button.SetFalse(false);
        }

        private void Update()
        {
            if (!focused || suspended) return;
            if (hotkeyEnabled && Input.GetKeyDown(hotkey)
                && (!requireControl || Pressed(KeyCode.LeftControl, KeyCode.RightControl))
                && (!requireAlt || Pressed(KeyCode.LeftAlt, KeyCode.RightAlt))
                && (!requireShift || Pressed(KeyCode.LeftShift, KeyCode.RightShift))) RequestManual();

            if (!automatic) return;
            if (Screen.width != width || Screen.height != height || Screen.fullScreen != fullscreen)
            {
                width = Screen.width;
                height = Screen.height;
                fullscreen = Screen.fullScreen;
                ScheduleAutomatic("ScreenChanged");
            }
            if (Time.realtimeSinceStartup < nextWatch) return;
            nextWatch = Time.realtimeSinceStartup + WatchSeconds;
            if (remainingPasses == 0 && Ready())
            {
                if (restoreResolution && videoMode.NeedsRecovery(false)) ScheduleAutomatic("VideoModeDrift");
                else if (ScaleRepair.NeedsRepair(UIMasterController.Instance)) ScheduleAutomatic("ScaleDrift");
            }
        }

        private static bool Pressed(KeyCode left, KeyCode right) => Input.GetKey(left) || Input.GetKey(right);

        private static bool Ready()
        {
            return HighLogic.LoadedScene != GameScenes.LOADING && HighLogic.LoadedScene != GameScenes.LOADINGBUFFER
                && ScaleRepair.CanRepair(UIMasterController.Instance);
        }

        private void LateUpdate()
        {
            if (!focused || suspended || remainingPasses == 0 || Time.realtimeSinceStartup < nextPass || !Ready()) return;
            try
            {
                var ui = UIMasterController.Instance;
                if (restoreResolution)
                {
                    var result = videoMode.Restore(notify);
                    if (result == VideoModeResult.Waiting)
                    {
                        nextPass = Time.realtimeSinceStartup + SettleSeconds;
                        return;
                    }
                    if (result == VideoModeResult.Failed)
                    {
                        Debug.LogWarning(LogPrefix + "Video mode recovery failed after three requests; actual="
                            + Screen.width + "x" + Screen.height + "; configured=" + GameSettings.SCREEN_RESOLUTION_WIDTH
                            + "x" + GameSettings.SCREEN_RESOLUTION_HEIGHT + ". Use manual recovery to retry.");
                        ScaleRepair.Apply(ui);
                        if (notify) ScreenMessages.PostScreenMessage(Localizer.Format("#UiScaleRecovery_VideoModeFailed"),
                            6f, ScreenMessageStyle.UPPER_CENTER);
                        notify = false;
                        remainingPasses = 0;
                        return;
                    }
                }
                var before = ui.mainCanvas.scaleFactor;
                ScaleRepair.Apply(ui);
                Debug.Log(LogPrefix + "Reapplied UI scale; trigger=" + reason + "; before=" + before
                    + "; target=" + GameSettings.UI_SCALE + "; apps=" + GameSettings.UI_SCALE_APPS
                    + "; screen=" + Screen.width + "x" + Screen.height + "; fullscreen=" + Screen.fullScreen
                    + "; configured=" + GameSettings.SCREEN_RESOLUTION_WIDTH + "x" + GameSettings.SCREEN_RESOLUTION_HEIGHT
                    + "; configuredFullscreen=" + GameSettings.FULLSCREEN + "; pass=" + (4 - remainingPasses) + ".");
                if (notify)
                {
                    ScreenMessages.PostScreenMessage(Localizer.Format("#UiScaleRecovery_Restored",
                        (GameSettings.UI_SCALE * 100).ToString("0")), 4f, ScreenMessageStyle.UPPER_CENTER);
                    notify = false;
                }
                remainingPasses--;
                nextPass = Time.realtimeSinceStartup + (remainingPasses == 2 ? .75f : 1.5f);
            }
            catch (Exception ex)
            {
                Debug.LogWarning(LogPrefix + "Recovery failed: " + ex);
                remainingPasses = 0;
                nextWatch = Time.realtimeSinceStartup + 5;
                if (notify) ScreenMessages.PostScreenMessage(Localizer.Format("#UiScaleRecovery_Failed"), 5f, ScreenMessageStyle.UPPER_CENTER);
                notify = false;
            }
        }

        private void CreateButton()
        {
            if (button != null || ApplicationLauncher.Instance == null || !ApplicationLauncher.Ready) return;
            if (icon == null) icon = CreateIcon();
            button = ApplicationLauncher.Instance.AddModApplication(RequestManual, RequestManual, ShowHint, null, null, null,
                ApplicationLauncher.AppScenes.ALWAYS, icon);
        }

        private void ShowHint() => ScreenMessages.PostScreenMessage(Localizer.Format("#UiScaleRecovery_Button"), 2f, ScreenMessageStyle.UPPER_CENTER);

        private void RemoveButton()
        {
            if (button != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;
        }

        private static Texture2D CreateIcon()
        {
            // A monitor and outward arrows remain recognizable at toolbar size.
            var texture = new Texture2D(38, 38, TextureFormat.RGBA32, false);
            var pixels = new Color32[38 * 38];
            var ink = new Color32(220, 240, 255, 255);
            for (var y = 0; y < 38; y++)
                for (var x = 0; x < 38; x++)
                {
                    var monitor = x >= 7 && x <= 30 && y >= 12 && y <= 29
                        && (x <= 8 || x >= 29 || y <= 13 || y >= 28);
                    var stand = (x >= 17 && x <= 20 && y >= 7 && y <= 11)
                        || (x >= 12 && x <= 25 && y >= 6 && y <= 7);
                    var arrows = y >= 19 && y <= 21 && (x >= 1 && x <= 6 || x >= 31 && x <= 36)
                        || x >= 1 && x <= 4 && Math.Abs(y - 20) == x - 1
                        || x >= 33 && x <= 36 && Math.Abs(y - 20) == 36 - x;
                    if (monitor || stand || arrows) pixels[y * 38 + x] = ink;
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            GameEvents.onScreenResolutionModified.Remove(ResolutionChanged);
            GameEvents.onLevelWasLoadedGUIReady.Remove(SceneReady);
            GameEvents.onGUIApplicationLauncherReady.Remove(CreateButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveButton);
            Display.onDisplaysUpdated -= DisplaysChanged;
            RemoveButton();
            if (icon != null) Destroy(icon);
        }
    }
}
