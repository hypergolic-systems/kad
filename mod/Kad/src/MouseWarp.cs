// Cursor-warp shim for the radial swap menu. The radial spawns at
// the viewport centre; without this, the OS cursor would be left
// wherever the player pressed T, and the cursor's angle from the
// (centred) ring would feel arbitrary. Warping the cursor to viewport
// centre on open puts the player's pointer exactly at the dial's
// origin so the angle math reflects natural cursor motion.
//
// Platform-specific: Unity's legacy Input API has no SetMousePosition,
// so we call directly into the OS:
//   • macOS — CoreGraphics CGWarpMouseCursorPosition (point coords,
//     top-left origin, global display space). KSP runs at 2× backing
//     scale on retina; divide physical pixels by the scale to get
//     points.
//   • Windows — user32 SetCursorPos (physical-pixel screen coords,
//     top-left origin). Backing scale doesn't apply.
//   • Other platforms — silent no-op; the radial still works, the
//     cursor just doesn't move.

using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Kad;

internal static class MouseWarp {
  [StructLayout(LayoutKind.Sequential)]
  private struct CGPoint {
    public double X;
    public double Y;
  }

  // CoreGraphics — used in three calls:
  //   • CGEventCreate(NULL) + CGEventGetLocation → read the OS
  //     cursor's *current* position in global display coordinates.
  //   • CGWarpMouseCursorPosition → warp the cursor to a point in
  //     global display coordinates.
  //   • CFRelease — drop the CGEventRef we just allocated.
  //
  // The framework lives at /System/Library/Frameworks; we link by
  // full path so mono's dlopen picks it up reliably.
  private const string CoreGraphics =
    "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

  [DllImport(CoreGraphics, EntryPoint = "CGWarpMouseCursorPosition")]
  private static extern int CGWarpMouseCursorPosition_native(CGPoint point);

  [DllImport(CoreGraphics, EntryPoint = "CGEventCreate")]
  private static extern IntPtr CGEventCreate_native(IntPtr source);

  [DllImport(CoreGraphics, EntryPoint = "CGEventGetLocation")]
  private static extern CGPoint CGEventGetLocation_native(IntPtr eventRef);

  [DllImport(
    "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
    EntryPoint = "CFRelease")]
  private static extern void CFRelease_native(IntPtr cf);

  [DllImport("user32.dll", EntryPoint = "SetCursorPos")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool SetCursorPos_native(int x, int y);

  // Saved pre-warp cursor position so the radial-menu close path can
  // restore the player to where they were before T-hold opened the
  // dial. macOS stores CG (global display) coords; Windows stores the
  // same Unity-space coords WarpToScreenCenter feeds to SetCursorPos,
  // so save/restore stay symmetric without re-deriving frames.
  private static bool _hasSavedPosition;
  private static CGPoint _savedCgPos;
  private static int _savedWinX;
  private static int _savedWinY;

  /// <summary>
  /// Move the OS cursor to the centre of the KSP window. Used when
  /// the radial swap menu opens so the dial's angle-from-centre math
  /// matches the player's pointer position without surprises. The
  /// pre-warp cursor position is snapshotted so <see
  /// cref="WarpToSavedPosition"/> can restore it on close.
  /// </summary>
  public static void WarpToScreenCenter() {
    // Window dimensions in *Unity* coordinate space — physical px
    // along the bottom-left-origin Y axis Unity uses for input.
    int w = Screen.width;
    int h = Screen.height;
    if (w <= 0 || h <= 0) return;

    switch (Application.platform) {
      case RuntimePlatform.OSXPlayer:
      case RuntimePlatform.OSXEditor:
        SaveMacosCursorPosition();
        WarpMacosToWindowCenter(w, h);
        break;

      case RuntimePlatform.WindowsPlayer:
      case RuntimePlatform.WindowsEditor:
        // Windows: SetCursorPos uses global desktop coords, not
        // window-local. We'd need to know the KSP window's origin
        // on the desktop to warp to its centre. For now, use Unity
        // values directly — this works in fullscreen / borderless
        // and is "approximately right" in windowed mode. A proper
        // GetWindowRect-based fix can follow if needed.
        Vector3 unityNow = Input.mousePosition;
        _savedWinX = (int)unityNow.x;
        _savedWinY = (int)unityNow.y;
        _hasSavedPosition = true;
        try {
          SetCursorPos_native(w / 2, h / 2);
        }
        catch (DllNotFoundException) { /* swallow */ }
        break;

      default:
        // Linux / other — no-op. The radial still functions; the
        // cursor just stays where the player left it.
        break;
    }
  }

  /// <summary>
  /// Warp the OS cursor back to wherever it was when
  /// <see cref="WarpToScreenCenter"/> was last called. Silent no-op
  /// if no save has happened yet, or on unsupported platforms.
  /// Consumes the saved position so back-to-back restores can't
  /// race the next open.
  /// </summary>
  public static void WarpToSavedPosition() {
    if (!_hasSavedPosition) return;
    _hasSavedPosition = false;

    switch (Application.platform) {
      case RuntimePlatform.OSXPlayer:
      case RuntimePlatform.OSXEditor:
        try {
          CGWarpMouseCursorPosition_native(_savedCgPos);
        }
        catch (DllNotFoundException) { /* swallow */ }
        break;

      case RuntimePlatform.WindowsPlayer:
      case RuntimePlatform.WindowsEditor:
        try {
          SetCursorPos_native(_savedWinX, _savedWinY);
        }
        catch (DllNotFoundException) { /* swallow */ }
        break;

      default:
        break;
    }
  }

  // Read the OS cursor's current position in CG (global display)
  // coordinates and stash it for a later restore. Mirrors the read
  // in WarpMacosToWindowCenter so save/restore round-trip in the same
  // coordinate space — no frame conversion at restore time means the
  // cursor lands exactly where it was, regardless of where on the
  // desktop KSP sits or what the backing scale is.
  private static void SaveMacosCursorPosition() {
    try {
      IntPtr evt = CGEventCreate_native(IntPtr.Zero);
      if (evt == IntPtr.Zero) return;
      try {
        _savedCgPos = CGEventGetLocation_native(evt);
        _hasSavedPosition = true;
      } finally {
        CFRelease_native(evt);
      }
    }
    catch (DllNotFoundException) {
      _hasSavedPosition = false;
    }
  }

  // Why delta-based on macOS. CGWarpMouseCursorPosition expects
  // GLOBAL display coordinates — origin at the top-left of the main
  // display, Y growing downward, units in points (so backing-scale
  // applies). When KSP is windowed inside a larger display, an
  // absolute target like ("window centre at point 480,300") lands
  // on the desktop, not inside the KSP window — there's no API
  // surface for "warp to window-local coordinates."
  //
  // Workaround: read the OS cursor's current position from CG, then
  // shift it by the same vector that takes Unity's current
  // Input.mousePosition to Unity's window centre. The OS and Unity
  // see the same cursor; they just describe it in different frames,
  // so adding a window-frame delta to the display-frame current
  // position gives the right display-frame target — regardless of
  // where on the desktop the KSP window sits or what the backing
  // scale is.
  //
  // Y axis flips: Unity Y is up-from-bottom, CG Y is down-from-top.
  private static void WarpMacosToWindowCenter(int w, int h) {
    // Backing scale heuristic (retina ≈ 220+ DPI, scaled externals
    // ≈ 96–110). Used to convert Unity's physical-pixel delta into
    // CG's point-space delta.
    double scale = Screen.dpi >= 144f ? 2.0 : 1.0;

    Vector3 unityNow = Input.mousePosition;
    double dxUnity = (w / 2.0) - unityNow.x;
    double dyUnity = (h / 2.0) - unityNow.y;

    // Convert physical-pixel delta → CG-point delta. Flip Y because
    // CG counts from the top while Unity counts from the bottom.
    double dxCg = dxUnity / scale;
    double dyCg = -dyUnity / scale;

    try {
      IntPtr evt = CGEventCreate_native(IntPtr.Zero);
      if (evt == IntPtr.Zero) return;
      CGPoint cgNow;
      try {
        cgNow = CGEventGetLocation_native(evt);
      } finally {
        CFRelease_native(evt);
      }
      var target = new CGPoint { X = cgNow.X + dxCg, Y = cgNow.Y + dyCg };
      CGWarpMouseCursorPosition_native(target);
    }
    catch (DllNotFoundException) {
      // CoreGraphics is in every macOS install — should never hit.
    }
  }
}
