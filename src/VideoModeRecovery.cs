using UnityEngine;

namespace UiScaleRecovery
{
    internal enum VideoModeResult { Ready, Waiting, Failed }

    internal sealed class VideoModeRecovery
    {
        private const int MaxAttempts = 3;
        private const float VerifySeconds = 2;
        private int targetWidth, targetHeight, attempts;
        private bool targetFullscreen;
        private float verifyAfter;

        internal void ResetAttempts()
        {
            attempts = 0;
            verifyAfter = 0;
        }

        private void ObserveTarget()
        {
            if (targetWidth != GameSettings.SCREEN_RESOLUTION_WIDTH
                || targetHeight != GameSettings.SCREEN_RESOLUTION_HEIGHT || targetFullscreen != GameSettings.FULLSCREEN)
            {
                targetWidth = GameSettings.SCREEN_RESOLUTION_WIDTH;
                targetHeight = GameSettings.SCREEN_RESOLUTION_HEIGHT;
                targetFullscreen = GameSettings.FULLSCREEN;
                ResetAttempts();
            }
            if (Matches()) ResetAttempts();
        }

        private bool Matches() => Screen.width == targetWidth && Screen.height == targetHeight
            && Screen.fullScreen == targetFullscreen;

        private bool Valid() => targetWidth > 0 && targetHeight > 0 && Screen.width > 0 && Screen.height > 0;

        internal bool NeedsRecovery(bool includeWindowed)
        {
            ObserveTarget();
            return Valid() && (targetFullscreen || includeWindowed) && !Matches() && attempts < MaxAttempts;
        }

        internal VideoModeResult Restore(bool includeWindowed)
        {
            ObserveTarget();
            if (!Valid() || (!targetFullscreen && !includeWindowed) || Matches()) return VideoModeResult.Ready;
            // SetResolution applies after the frame ends. Do not report success or
            // resize the UI camera against the old viewport in the requesting frame.
            if (Time.realtimeSinceStartup < verifyAfter) return VideoModeResult.Waiting;
            if (attempts >= MaxAttempts) return VideoModeResult.Failed;
            attempts++;
            verifyAfter = Time.realtimeSinceStartup + VerifySeconds;
            Debug.Log("[UiScaleRecovery] Requesting configured video mode; actual=" + Screen.width + "x" + Screen.height
                + "; actualFullscreen=" + Screen.fullScreen + "; configured=" + targetWidth + "x" + targetHeight
                + "; configuredFullscreen=" + targetFullscreen + "; attempt=" + attempts + ".");
            // This is the resolution operation used by KSP GameSettings.ApplySettings,
            // without reapplying unrelated graphics, sound, or physics settings.
            Screen.SetResolution(targetWidth, targetHeight, targetFullscreen);
            return VideoModeResult.Waiting;
        }
    }
}
