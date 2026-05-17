// One-shot capture of AvailablePart.iconPrefab into a base64 PNG for
// the part-browser catalog. Stock KSP keeps these prefabs spinning on
// a PartListTooltipMasterController camera in 2D-UI space; we don't
// stream those live frames (saturates a 10 Hz WebSocket), so we render
// one still per part at editor entry and cache the bytes for the
// process lifetime.
//
// Camera setup mirrors stock's PartListTooltipMasterController
// (Assembly-CSharp/KSP.UI.Screens.Editor/PartListTooltipMasterController.cs):
//   - orthographic, size 34
//   - position (0, -2000, -300), looking down +Z
//   - culls to the UIAdditional layer (stock's editor-icon layer)
//   - far clip 295
// Combined with parenting the icon at localPosition (0,0,50) and
// localScale 50, the rendered framing matches stock's tooltip
// pixel-for-pixel — same lighting, same 3/4 view, same scale.
//
// (DG's Dragonglass.Telemetry has the same routine but marked
// `internal`. Cloning it into KAD's namespace keeps the catalog topic
// fully self-contained; if DG ever exposes it as public we can collapse
// to a single shared impl.)

using System.Collections.Generic;
using UnityEngine;

namespace Kad.Catalog;

internal static class KadPartIconCapture {
  private const string LogPrefix = "[KAD/Catalog] ";

  // 256 square supports KAD's largest current consumer — the 104px
  // hotbar slot (88px icon), and leaves headroom for the right-pane
  // inspector preview and any future zoom/rotate UI. Wire cost: per
  // icon ~6-12 KB (PNG, alpha-heavy), ~2-4 MB total for the stock
  // catalog (~300 parts). Cheap for a one-shot emission, and the
  // browser/Chromium downsamples cleanly to whatever size the CSS
  // asks for so consumers don't have to think about it.
  //
  // Previous value (64) matched DG's catalog but visibly pixelated at
  // the hotbar's >1.3× display scale. Bumping here trades wire bytes
  // for crisp icons everywhere.
  private const int IconSize = 256;
  private const int IconDepth = 24;

  // Stock tooltip camera parameters — see header comment.
  private const float CamOrthoSize = 34f;
  private static readonly Vector3 CamPosition = new Vector3(0f, -2000f, -300f);
  private const float CamFarClip = 295f;
  private const float IconScale = 50f;
  private const float IconLocalZ = 50f;

  // PartLoader runs to completion before EDITOR enters, so we capture
  // lazily on first request and reuse forever. Key by ap.name (stable
  // internal id — stock loader rejects collisions).
  private static readonly Dictionary<string, string> _cache = new Dictionary<string, string>();
  private static Camera _cam;
  private static RenderTexture _rt;
  private static Texture2D _readback;
  private static int _layerId = -1;

  public static string GetOrCapture(AvailablePart ap) {
    if (ap == null || ap.iconPrefab == null) return "";
    if (_cache.TryGetValue(ap.name, out string cached)) return cached;

    string b64 = Capture(ap);
    _cache[ap.name] = b64 ?? "";
    return b64 ?? "";
  }

  private static string Capture(AvailablePart ap) {
    if (!EnsureCamera()) return null;

    GameObject iconGo = null;
    try {
      iconGo = Object.Instantiate(ap.iconPrefab);
      SetLayerRecursive(iconGo, _layerId);

      // Parent under the camera so the icon sits at a known local +Z
      // in front of it — matches PartListTooltipController's setup
      // line-for-line and avoids any magic world-Z offset.
      iconGo.transform.SetParent(_cam.transform, worldPositionStays: false);
      iconGo.transform.localPosition = new Vector3(0f, 0f, IconLocalZ);
      iconGo.transform.localScale = Vector3.one * IconScale;

      // Stock's 3/4 view: world pitch -15° then a local yaw -30° around
      // the tilted Y axis. The product below is equivalent to
      // Euler(-15,0,0) followed by Rotate(0,-30,0) in Space.Self.
      iconGo.transform.rotation =
        Quaternion.Euler(-15f, 0f, 0f) * Quaternion.Euler(0f, -30f, 0f);

      // SetActive last so Awake/OnEnable on the prefab's behaviours
      // fires with the transform already in render pose — same order
      // as stock's tooltip controller.
      iconGo.SetActive(true);

      RenderTexture prev = RenderTexture.active;
      _cam.Render();
      RenderTexture.active = _rt;
      _readback.ReadPixels(new Rect(0, 0, IconSize, IconSize), 0, 0);
      _readback.Apply();
      RenderTexture.active = prev;

      byte[] png = ImageConversion.EncodeToPNG(_readback);
      return png != null ? System.Convert.ToBase64String(png) : null;
    }
    catch (System.Exception e) {
      Debug.LogWarning(LogPrefix + "icon capture failed for '" + ap.name + "': " + e.Message);
      return null;
    }
    finally {
      // DestroyImmediate, not Destroy: the whole catalog capture runs
      // inside a single WriteData call on one Unity frame, so deferred
      // destroys would leave every clone alive and parented under the
      // camera until end-of-frame. With all clones at the same local
      // pose, they'd overlap and the camera's next Render would pick
      // a winner from the pileup by submission order — later captures
      // would come out byte-identical to some earlier part's render.
      // Synchronous destroy keeps the hierarchy clean iteration-to-
      // iteration. Safe because the clone is private with no external
      // refs or physics callbacks.
      if (iconGo != null) Object.DestroyImmediate(iconGo);
    }
  }

  private static bool EnsureCamera() {
    if (_cam != null) return true;

    // Stock uses the UIAdditional layer for editor icons. If it's
    // missing on a very old build, fall back to UI so the cull mask
    // doesn't return a black frame.
    _layerId = LayerMask.NameToLayer("UIAdditional");
    if (_layerId < 0) _layerId = LayerMask.NameToLayer("UI");
    if (_layerId < 0) {
      Debug.LogWarning(LogPrefix + "no UIAdditional/UI layer; icon capture disabled");
      return false;
    }

    _rt = new RenderTexture(IconSize, IconSize, IconDepth, RenderTextureFormat.ARGB32);
    _rt.Create();
    _readback = new Texture2D(IconSize, IconSize, TextureFormat.ARGB32, false);

    GameObject go = new GameObject("Kad.IconCaptureCam");
    Object.DontDestroyOnLoad(go);
    _cam = go.AddComponent<Camera>();
    _cam.orthographic = true;
    _cam.orthographicSize = CamOrthoSize;
    _cam.cullingMask = 1 << _layerId;
    _cam.clearFlags = CameraClearFlags.Color;
    // Transparent background — PNG alpha carries through so the UI
    // can compose the icon over its own panel fill.
    _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
    _cam.transform.position = CamPosition;
    _cam.transform.rotation = Quaternion.identity;
    _cam.nearClipPlane = 0.1f;
    _cam.farClipPlane = CamFarClip;
    _cam.enabled = false;  // manual Render() only
    _cam.targetTexture = _rt;
    _cam.allowHDR = false;

    return true;
  }

  private static void SetLayerRecursive(GameObject go, int layer) {
    go.layer = layer;
    for (int i = 0; i < go.transform.childCount; i++) {
      SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
    }
  }
}
