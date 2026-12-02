using KSP.UI;
using UnityEngine;
using UnityEngine.UI;

namespace UiScaleRecovery
{
    internal static class ScaleRepair
    {
        internal static bool IsValid(float scale) => scale > 0 && !float.IsInfinity(scale);

        internal static bool CanRepair(UIMasterController ui)
        {
            return ui != null && ui.mainCanvas != null && Screen.width > 0 && Screen.height > 0
                && IsValid(GameSettings.UI_SCALE) && IsValid(GameSettings.UI_SCALE_APPS)
                && IsValid(GameSettings.UI_SCALE * GameSettings.UI_SCALE_APPS);
        }

        // These are exactly the canvases written by KSP 1.12.5 SetScale.
        // Child canvases and independent mod windows keep their own scale policies.
        private static Canvas[] StockCanvases(UIMasterController ui)
        {
            return new[] { ui.mainCanvas, ui.actionCanvas, ui.screenMessageCanvas, ui.dialogCanvas,
                ui.tooltipCanvas, ui.tweeningCanvas, ui.dragDropCanvas, ui.debugCanvas, ui.appCanvas };
        }

        internal static bool NeedsRepair(UIMasterController ui)
        {
            if (!CanRepair(ui)) return false;
            var scale = GameSettings.UI_SCALE;
            if (!Mathf.Approximately(ui.uiScale, scale)) return true;
            foreach (var canvas in StockCanvases(ui))
            {
                if (canvas == null) continue;
                var expected = canvas == ui.appCanvas ? scale * GameSettings.UI_SCALE_APPS : scale;
                if (!Mathf.Approximately(canvas.scaleFactor, expected)) return true;
                var scaler = canvas.GetComponent<CanvasScaler>();
                if (UsesConstantScale(scaler) && !Mathf.Approximately(scaler.scaleFactor, expected)) return true;
            }
            return ui.uiCamera != null && ui.uiCamera.orthographic
                && !Mathf.Approximately(ui.uiCamera.orthographicSize, Screen.height * .5f);
        }

        internal static void Apply(UIMasterController ui)
        {
            var scale = GameSettings.UI_SCALE;
            foreach (var canvas in StockCanvases(ui))
            {
                if (canvas == null) continue;
                var scaler = canvas.GetComponent<CanvasScaler>();
                // A constant-pixel scaler must agree with the canvas, otherwise its
                // next Update/OnEnable can overwrite the recovered value again.
                if (UsesConstantScale(scaler))
                    scaler.scaleFactor = canvas == ui.appCanvas ? scale * GameSettings.UI_SCALE_APPS : scale;
            }

            // SetScale skips eight stock canvases when uiScale already equals the
            // requested value. Invalidate only its public cache, not GameSettings.
            var previousScale = ui.uiScale;
            ui.uiScale = 0;
            try { ui.SetScale(scale); }
            catch { ui.uiScale = previousScale; throw; }

            // Match KSP's SetupCameraAndScale, which normally runs only in Awake.
            if (ui.uiCamera != null && ui.uiCamera.orthographic)
                ui.uiCamera.orthographicSize = Screen.height * .5f;
            Canvas.ForceUpdateCanvases();
        }

        private static bool UsesConstantScale(CanvasScaler scaler)
        {
            return scaler != null && scaler.enabled
                && scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize;
        }
    }
}
