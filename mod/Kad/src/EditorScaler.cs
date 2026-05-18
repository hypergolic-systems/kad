// EditorScaler — scales up the editor's camera limits and
// construction bounds in step with InteriorScaler's mesh scaling.
//
// EditorBounds holds the volume the editor camera and the
// part-placement system are allowed to live inside; VABCamera /
// SPHCamera hold per-camera distance/height ranges. Stock values
// are sized for the stock VAB/SPH. With the interior at
// InteriorScaler.Scale× stock, the camera otherwise can't pull
// back far enough to see the building and parts can't be moved
// to the new corners of the interior — so we multiply each
// distance / extent / center by the same factor.

using System.Reflection;
using UnityEngine;

namespace Kad
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class EditorScaler : MonoBehaviour
    {
        // Stock's 3 m min × 5 m scale = 15 m, which is way too far
        // out for inspecting an attach node or a small radial part.
        // Override the floor with a small absolute value so the player
        // can pull in to fender-bender range. Anything below ~1 m has
        // the near clip plane (0.5 m) starting to slice through parts;
        // 1.5 m keeps the whole part visible at minimum zoom.
        private const float CameraMinDistanceM = 1.5f;

        private void Start()
        {
            float s = InteriorScaler.Scale;

            EditorBounds eb = EditorBounds.Instance;
            if (eb != null)
            {
                eb.cameraStartDistance *= s;
                eb.cameraMaxDistance *= s;
                eb.cameraMinDistance = CameraMinDistanceM;
                eb.cameraOffsetBounds = Scale(eb.cameraOffsetBounds, s);
                eb.constructionBounds = Scale(eb.constructionBounds, s);
            }

            foreach (VABCamera c in FindObjectsOfType<VABCamera>()) ScaleVab(c, s);
            foreach (SPHCamera c in FindObjectsOfType<SPHCamera>()) ScaleSph(c, s);
        }

        private static Bounds Scale(Bounds b, float s)
        {
            return new Bounds(b.center * s, b.size * s);
        }

        // VABCamera and SPHCamera both initialize `distance =
        // startDistance` in their own IEnumerator Start(), which
        // has already run by the time our Start() executes
        // (camera Start yields a frame after assignment). So we
        // also reach into the private `distance` field to keep
        // the live zoom level in sync with the new startDistance
        // — otherwise the player starts at stock zoom on a 5×
        // building and has to scroll out a long way.
        private static readonly FieldInfo VabDistance =
            typeof(VABCamera).GetField("distance", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SphDistance =
            typeof(SPHCamera).GetField("distance", BindingFlags.Instance | BindingFlags.NonPublic);

        // Head-on default orientation. Stock's `initialHeading` ≈
        // 1.27 rad (73°) points the camera at the spawn point from a
        // SW-ish angle so the parts-panel-shaped left margin and the
        // rocket together look balanced. With the panel gone (KAD's
        // overlay replaces it) the diagonal pose just makes zoom
        // feel like it's panning. Head-on (heading = 0, pitch = 0)
        // points the camera straight down -Z at the rocket; the
        // player can still right-click-drag to orbit.
        //
        // Both the `initial*` and the live `camHdg` / `camPitch`
        // need writing — the camera's own `IEnumerator Start()` has
        // already initialised the live fields from the stock initial
        // values by the time we land, so just changing `initial*`
        // wouldn't take effect until the next ResetCamera call.
        //
        // Note: this fixes the orientation but does NOT eliminate
        // the lateral-shift-during-zoom phenomenon — see kad#1.
        private static void ZeroAngles(VABCamera c)
        {
            c.initialHeading = 0f;
            c.initialPitch = 0f;
            c.camHdg = 0f;
            c.camPitch = 0f;
        }

        private static void ZeroAngles(SPHCamera c)
        {
            c.initialHeading = 0f;
            c.initialPitch = 0f;
            c.camHdg = 0f;
            c.camPitch = 0f;
        }

        private static void ScaleVab(VABCamera c, float s)
        {
            c.minHeight *= s;
            c.maxHeight *= s;
            c.minDistance = CameraMinDistanceM;
            c.maxDistance *= s;
            c.startDistance *= s;
            c.initialHeight *= s;
            c.scrollHeight *= s;
            c.camInitialMinDistance *= s;
            ZeroAngles(c);
            if (VabDistance != null)
            {
                float d = (float)VabDistance.GetValue(c);
                VabDistance.SetValue(c, d * s);
            }
        }

        private static void ScaleSph(SPHCamera c, float s)
        {
            c.minHeight *= s;
            c.maxHeight *= s;
            c.minDistance = CameraMinDistanceM;
            c.maxDistance *= s;
            c.startDistance *= s;
            c.initialHeight *= s;
            c.scrollHeight *= s;
            c.camInitialMinDistance *= s;
            // SPH pan range is clamped against these directly
            // (VABCamera uses EditorBounds.cameraOffsetBounds
            // instead, which we've already scaled above).
            c.maxDisplaceX *= s;
            c.maxDisplaceZ *= s;
            ZeroAngles(c);
            if (SphDistance != null)
            {
                float d = (float)SphDistance.GetValue(c);
                SphDistance.SetValue(c, d * s);
            }
        }
    }
}
