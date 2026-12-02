// Test doubles run the production add-on outside Unity. SetScale intentionally
// reproduces the stale-cache branch verified in the installed KSP 1.12.5 IL.
using System;
using System.Collections.Generic;

[AttributeUsage(AttributeTargets.Assembly)]
public sealed class KSPAssembly : Attribute { public KSPAssembly(string name, int major, int minor, int patch) { } }
[AttributeUsage(AttributeTargets.Class)]
public sealed class KSPAddon : Attribute
{
    public enum Startup { Instantly }
    public KSPAddon(Startup startup, bool once) { }
}
public enum GameScenes { LOADING, LOADINGBUFFER, MAINMENU, SPACECENTER, EDITOR, FLIGHT }
public static class HighLogic { public static GameScenes LoadedScene = GameScenes.SPACECENTER; }
public static class KSPUtil { public static string ApplicationRootPath = "/test/"; }
public static class GameSettings
{
    public static float UI_SCALE = 1.1f, UI_SCALE_APPS = 1.3f;
    public static int SCREEN_RESOLUTION_WIDTH = 2560, SCREEN_RESOLUTION_HEIGHT = 1440;
    public static bool FULLSCREEN = true;
}
public sealed class ConfigNode
{
    public static ConfigNode Loaded;
    public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
    public static ConfigNode Load(string path) => Loaded;
    public ConfigNode GetNode(string name) => name == "UI_SCALE_RECOVERY" ? this : null;
    public string GetValue(string name) => Values.ContainsKey(name) ? Values[name] : null;
}
public sealed class EventVoid
{
    private event Action Handlers;
    public void Add(Action handler) { Handlers += handler; }
    public void Remove(Action handler) { Handlers -= handler; }
    public void Fire() { if (Handlers != null) Handlers(); }
    public int Count => Handlers == null ? 0 : Handlers.GetInvocationList().Length;
}
public sealed class EventData<T>
{
    private event Action<T> Handlers;
    public void Add(Action<T> handler) { Handlers += handler; }
    public void Remove(Action<T> handler) { Handlers -= handler; }
    public void Fire(T value) { if (Handlers != null) Handlers(value); }
    public int Count => Handlers == null ? 0 : Handlers.GetInvocationList().Length;
}
public sealed class EventData<T, U>
{
    private event Action<T, U> Handlers;
    public void Add(Action<T, U> handler) { Handlers += handler; }
    public void Remove(Action<T, U> handler) { Handlers -= handler; }
    public void Fire(T first, U second) { if (Handlers != null) Handlers(first, second); }
    public int Count => Handlers == null ? 0 : Handlers.GetInvocationList().Length;
}
public static class GameEvents
{
    public static readonly EventData<int, int> onScreenResolutionModified = new EventData<int, int>();
    public static readonly EventData<GameScenes> onLevelWasLoadedGUIReady = new EventData<GameScenes>();
    public static readonly EventVoid onGUIApplicationLauncherReady = new EventVoid();
    public static readonly EventVoid onGUIApplicationLauncherDestroyed = new EventVoid();
}
public enum ScreenMessageStyle { UPPER_CENTER }
public static class ScreenMessages
{
    public static readonly List<string> Messages = new List<string>();
    public static void PostScreenMessage(string text, float duration, ScreenMessageStyle style) { Messages.Add(text); }
}

namespace UnityEngine
{
    public class Object
    {
        public static void DontDestroyOnLoad(Object obj) { }
        public static void Destroy(Object obj) { }
    }
    public class GameObject : Object { }
    public class MonoBehaviour : Object { public GameObject gameObject = new GameObject(); }
    public class Canvas : Object
    {
        public float scaleFactor = 1;
        public UI.CanvasScaler Scaler;
        public static int Updates;
        public T GetComponent<T>() where T : class => Scaler as T;
        public static void ForceUpdateCanvases() { Updates++; }
    }
    public class Camera : Object { public bool orthographic = true; public float orthographicSize = 720; }
    public static class Screen
    {
        public static int width = 2560, height = 1440, ModeRequests;
        public static bool fullScreen = true, RejectRequests;
        private static Action queued;
        public static void SetResolution(int targetWidth, int targetHeight, bool fullscreen)
        {
            ModeRequests++;
            queued = () =>
            {
                if (RejectRequests) return;
                width = targetWidth;
                height = targetHeight;
                fullScreen = fullscreen;
                GameEvents.onScreenResolutionModified.Fire(width, height);
            };
        }
        public static void EndFrame()
        {
            var action = queued;
            queued = null;
            if (action != null) action();
        }
    }
    public static class Time { public static float realtimeSinceStartup; public static float timeScale = 1; }
    public static class Mathf
    {
        public static bool Approximately(float left, float right) => Math.Abs(left - right) < .00001f;
    }
    public static class Display
    {
        public static event Action onDisplaysUpdated;
        public static void Fire() { if (onDisplaysUpdated != null) onDisplaysUpdated(); }
        public static int Count => onDisplaysUpdated == null ? 0 : onDisplaysUpdated.GetInvocationList().Length;
    }
    public enum KeyCode { None, U, F8, LeftControl, RightControl, LeftAlt, RightAlt, LeftShift, RightShift }
    public static class Input
    {
        public static readonly HashSet<KeyCode> Held = new HashSet<KeyCode>();
        public static readonly HashSet<KeyCode> Down = new HashSet<KeyCode>();
        public static bool GetKey(KeyCode key) => Held.Contains(key);
        public static bool GetKeyDown(KeyCode key) => Down.Contains(key);
    }
    public static class Debug
    {
        public static readonly List<string> Logs = new List<string>();
        public static void Log(object value) { Logs.Add(value.ToString()); }
        public static void LogWarning(object value) { Logs.Add(value.ToString()); }
    }
    public class Texture : Object { }
    public enum TextureFormat { RGBA32 }
    public struct Color32 { public Color32(byte r, byte g, byte b, byte a) { } }
    public sealed class Texture2D : Texture
    {
        public Texture2D(int width, int height, TextureFormat format, bool mipmap) { }
        public void SetPixels32(Color32[] pixels) { }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { }
    }
}
namespace UnityEngine.UI
{
    public sealed class CanvasScaler : UnityEngine.Object
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public bool enabled = true;
        public ScaleMode uiScaleMode = ScaleMode.ConstantPixelSize;
        public float scaleFactor = 1;
    }
}
namespace KSP.Localization
{
    public static class Localizer
    {
        public static string Format(string key, params string[] args) => key + ":" + string.Join(",", args);
    }
}
namespace KSP.UI
{
    public sealed class UIMasterController : UnityEngine.Object
    {
        public static UIMasterController Instance;
        public UnityEngine.Canvas mainCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas actionCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas screenMessageCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas dialogCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas tooltipCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas tweeningCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas dragDropCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas debugCanvas = new UnityEngine.Canvas();
        public UnityEngine.Canvas appCanvas = new UnityEngine.Canvas();
        public UnityEngine.Camera uiCamera = new UnityEngine.Camera();
        public float uiScale = 1.1f;
        public int Calls;
        public bool Fail;
        public UnityEngine.Canvas[] Stock => new[] { mainCanvas, actionCanvas, screenMessageCanvas,
            dialogCanvas, tooltipCanvas, tweeningCanvas, dragDropCanvas, debugCanvas };
        public void SetScale(float scale)
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("Injected SetScale failure.");
            if (uiScale != scale)
            {
                uiScale = scale;
                foreach (var canvas in Stock) if (canvas != null) canvas.scaleFactor = scale;
                if (appCanvas != null) appCanvas.scaleFactor = scale * GameSettings.UI_SCALE_APPS;
                UnityEngine.Canvas.ForceUpdateCanvases();
            }
            if (appCanvas != null && appCanvas.scaleFactor != scale)
            {
                appCanvas.scaleFactor = scale * GameSettings.UI_SCALE_APPS;
                UnityEngine.Canvas.ForceUpdateCanvases();
            }
        }
    }
}
namespace KSP.UI.Screens
{
    public sealed class ApplicationLauncherButton : UnityEngine.Object
    {
        public Action Click;
        public bool Selected;
        public void SetFalse(bool invoke) { Selected = false; if (invoke) Click(); }
    }
    public sealed class ApplicationLauncher : UnityEngine.Object
    {
        public enum AppScenes { ALWAYS }
        public static ApplicationLauncher Instance = new ApplicationLauncher();
        public static bool Ready = true;
        public readonly List<ApplicationLauncherButton> Buttons = new List<ApplicationLauncherButton>();
        public ApplicationLauncherButton AddModApplication(Action on, Action off, Action hover, Action hoverOut,
            Action enable, Action disable, AppScenes scenes, UnityEngine.Texture texture)
        {
            var button = new ApplicationLauncherButton { Click = on };
            Buttons.Add(button);
            return button;
        }
        public void RemoveModApplication(ApplicationLauncherButton button) { Buttons.Remove(button); }
    }
}
