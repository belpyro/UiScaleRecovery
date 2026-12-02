# UI Scale Recovery 1.1.0 — KSP 1.12.5

A standalone mod that reapplies UI scale after switching monitor inputs, losing
focus or changing resolution. Harmony is not required.

Version 1.1 fixes a video-mode reset observed in the real game: the selected
2560×1440 resolution changed to 3840×2160 while UI_SCALE remained 1.1. The mod
now restores the resolution selected in KSP before reapplying UI scale.

## Usage

- **Ctrl+Alt+U** restores the selected video mode and reapplies UI scale.
- The monitor-and-arrows button on the stock application launcher does the same.
- Automatic recovery is enabled by default. After display events, focus changes,
  application resume or scene loading, the mod waits 0.75 seconds and performs
  three passes: 0.75, 1.5 and 3 seconds after the last event.
- Every 0.5 seconds, it checks fullscreen resolution, the scale of the eight main
  KSP layers and application launcher, the controller cache and UI camera
  orthographic size. This detects resets even without resolution/focus events.
- Timing is independent of game pause and time warp.

The mod uses the current `GameSettings.UI_SCALE`, `UI_SCALE_APPS`,
`SCREEN_RESOLUTION_WIDTH`, `SCREEN_RESOLUTION_HEIGHT` and `FULLSCREEN` values.
It restores the resolution and fullscreen mode selected in the game settings.
Automatic video-mode checks apply when KSP is configured for fullscreen; ordinary
window resizing is preserved. Manual recovery also restores windowed mode if
that is what the settings specify. The mod does not write the game's
`settings.cfg`, change saves, or alter individual navball, staging or other UI
settings. Independent mod windows with their own scaling are not handled.

Settings: `GameData/UiScaleRecovery/PluginData/settings.cfg`.
`automaticRecovery = False` leaves only manual recovery.
`restoreResolution = False` disables video-mode restoration while retaining scale
recovery. If the key is absent from a version 1.0 configuration, it defaults to
True. Reinstallation preserves existing settings. `hotkeyEnabled`, `hotkey`
(a Unity `KeyCode` name), `requireControl`, `requireAlt` and `requireShift` define
the shortcut. Settings are read at game startup. The manual button works even
when the hotkey is disabled. UI messages are localized in English and Russian;
`KSP.log` diagnostics use the `[UiScaleRecovery]` prefix.

## Cause and solution

**Evidence from the real session on November 30, 2026:** the bridge confirmed
KSP 1.12.5 running in SPACECENTER, the Training_Game save, and UiScaleRecovery
1.0.0.0 loaded. At 10:51:10, `KSP.log` still reported 2560×1440. From 10:51:33,
after `trigger=ScreenChanged`, the resolution was 3840×2160. The main Canvas
scale before each call and the target scale both remained 1.1. Manual calls from
10:51:40 to 10:51:51 did not change resolution. The game `settings.cfg` still
selected 2560×1440 and FULLSCREEN=True. The excerpt is saved in
`diagnostics/20261130-resolution-drift.json`.

The initial hypothesis that Canvas scale reset to 1.0 was not supported by this
session. At 2160p, elements with the same pixel height occupy 2/3 of the screen
fraction they occupied at 1440p. The first version reapplied 110%, so it did not
restore the apparent size. The cache issue described below exists in KSP code,
but alone does not explain the observed failure.

In 1.1, `Screen.SetResolution()` is called using the current KSP settings, in the
same way as `GameSettings.ApplySettings()`. Other graphics, physics and audio
settings are not reapplied. Resolution changes are asynchronous, so the result
is checked in later frames. No success message is shown until the video mode is
confirmed. If the driver rejects the request, at most three requests are made,
at least two seconds apart. After those attempts, a new request is allowed
manually, when target settings change, or after the correct mode is confirmed
again. Focus events caused by the mod's own mode change do not reset the counter.

Verified from the installed KSP 1.12.5
`KSP_x64_Data/Managed/Assembly-CSharp.dll` IL:

1. `KSP.UI.UIMasterController.SetScale(float)` compares its argument with the
   public `uiScale` field. If equal, it skips updating the eight main
   `Canvas.scaleFactor` values. The application launcher has a separate check.
2. `UIMasterController.Update()` calls `SetScale(uiScale)` every frame. Reset
   Canvas values are therefore not restored if the cache survives.
3. `CheckScreenResolution()` sends `onScreenResolutionModified` only when width
   or height changes. Returning to the same video mode does not guarantee an
   event. Unity reports focus separately from resolution changes.
4. `SetupCameraAndScale()` sets `uiCamera.orthographicSize = Screen.height / 2`
   when creating the controller; normal Update outside the Unity editor does
   not repeat this setup.

The log does not establish whether Unity, the driver or Windows initiated the
mode change. The confirmed result is that actual resolution differs from the
KSP setting. Neither 1.1 nor 2560×1440 is hardcoded in the mod.

Recovery temporarily clears only the `uiScale` cache and calls stock `SetScale()`
with the current setting. All nine stock layers receive their appropriate scale;
the application launcher also receives the `UI_SCALE_APPS` multiplier. If an
enabled `CanvasScaler` uses `ConstantPixelSize`, its setting is synchronized so
the next Update cannot restore the old value. The mod repeats the stock
orthographic-camera setup and forces a Canvas update. Delays and periodic checks
account for late resets after the monitor returns. The existing DirectQuickStart
handler can remain installed: it applies the same values and does not replace
this mod's manual recovery or periodic checks.

Unity documentation: [OnApplicationFocus](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/MonoBehaviour.OnApplicationFocus.html),
[Canvas Scaler](https://docs.unity3d.com/2019.4/Documentation/Manual/script-CanvasScaler.html).
Video-mode application: [Screen.SetResolution](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/Screen.SetResolution.html).

## Building and installation

Requirements: Mono (`mcs`, `mono`), Python 3 and your own KSP 1.12.5 installation.

```sh
python3 build.py --ksp-root /path/to/KSP --install
```

The script runs regression checks against the actual mod source with Unity/KSP
test substitutes, then compiles the DLL against the installed game's real API
with `-warnaserror`. Package: `dist/GameData/UiScaleRecovery`. Reinstallation
preserves user configuration, backs up replaced files into `install-backups`
and checks installed-file SHA-256 hashes. Game DLLs are not distributed.

After installing a new DLL, **restart KSP once** to load the mod. Recovery then
works without restarting. To uninstall, remove `GameData/UiScaleRecovery`.

## Checks on the gaming PC

1. Confirm `[UiScaleRecovery] Initialized` appears in a fresh `KSP.log`.
2. In the Space Center, editor and flight, switch the monitor input away and
   back. The selected resolution and scale should return. Log fields `screen`
   and `configured` should match; recovery requests are marked
   `Requesting configured video mode`.
3. Press Ctrl+Alt+U and the mod button; a recovery message should appear.
   Repeat while the game is paused.
4. If the issue persists, find `[UiScaleRecovery] Reapplied UI scale` entries:
   they include the original and target scale, actual and selected resolution,
   fullscreen mode, trigger and pass number. Also identify which windows still
   have the wrong size.

Physical monitor-input switching and rendering in a running Windows game are
not covered by the test harness; check them on the gaming PC.

## Release packages and CKAN metadata

`release.json` defines version 1.1.0, KSP 1.12.5 compatibility, dependencies
and the exact list of packaged files. A successful build automatically runs
`scripts/package.py`. Its outputs are:

- `dist/UiScaleRecovery-1.1.0.zip`
- `dist/UiScaleRecovery-1.1.0.zip.sha256`
- `dist/UiScaleRecovery-1.1.0.ckan`
- `dist/UiScaleRecovery.version`

CKAN installs only `GameData/UiScaleRecovery` from the ZIP. It contains this mod's DLLs,
resources, version file, README and MIT license. Game and third-party mod
libraries, working settings, saves and backups are excluded.
`NetKAN/UiScaleRecovery.netkan` is prepared for GitHub Releases; its presence alone
does not add the mod to the public CKAN catalog. Metadata URLs use the
`v1.1.0` release tag and are available once that release is published.

After changing `release.json`, synchronize source metadata before building:

```sh
python3 scripts/package.py --sync-metadata
```

The working `PluginData/settings.cfg` is excluded so CKAN updates do not replace
user settings. For manual configuration, copy `PluginData/settings.example.cfg`
to `PluginData/settings.cfg` and edit the copy.

## CI/CD

`.github/workflows/ci.yml` runs on pushes, pull requests and manual workflow
runs. It uses GitHub-hosted Ubuntu 24.04, Python 3.12 and Mono/.NET Framework
4.8 references. Official Actions are pinned to verified commit SHAs. Public KSP
API archives, mod dependencies and CKAN schemas are pinned by SHA-256 in `ci.json`.
No private game DLLs or personal access token are required for the build.

To run the same pipeline locally, install Mono (`mcs`, `mono`, `monodis`) and run:

```sh
python3 -m pip install -r requirements-ci.txt
python3 scripts/ci.py check
```

The pipeline recreates `dist/`, runs checks that do not require a live game,
validates metadata and ZIP contents, and writes `dist/ci-report.json`. The report
separately lists integration checks that require real KSP/Unity. The Actions
artifact contains the ZIP, SHA-256 file, `.ckan`, `.version` and report.

To release, update `release.json` and assembly versions, synchronize metadata
with `python3 scripts/package.py --sync-metadata`, commit the changes and push
a matching `vX.Y.Z` tag. The tag must exactly match the manifest version.
Publication requires a successful build triggered by a tag push to this mod's
`belpyro` repository; PRs, forks and manual checks do not publish releases.
A draft is created first, all uploaded file hashes are checked, and only then
is the release made public. Retries may repair a draft but never replace files
in an existing public release.
