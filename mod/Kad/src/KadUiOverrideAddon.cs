using Dragonglass.Telemetry.Topics;
using UnityEngine;

namespace Kad;

// Tells Dragonglass's CEF sidecar to mount @kad/vab-editor in place of
// the default-hud renderer for the EDITOR scene. SceneMapTopic is a
// live-updated dict consumed by the JS shell each frame; setting an
// override here propagates over the telemetry WebSocket and triggers a
// dynamic import of the @kad/* module on the sidecar side.
//
// MainMenu startup fires before any EDITOR transition, and the topic
// state persists across scene changes, so this single one-shot call
// is enough — no per-EDITOR-load wiring needed.
[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class KadUiOverrideAddon : MonoBehaviour {
  void Awake() {
    var topic = SceneMapTopic.Instance;
    if (topic == null) {
      Debug.LogWarning("[KAD] SceneMapTopic.Instance is null — is Dragonglass.Telemetry loaded?");
      return;
    }
    topic.SetOverride("EDITOR", "@kad/vab-editor");
    Debug.Log("[KAD] UI override registered: EDITOR → @kad/vab-editor");
  }
}
