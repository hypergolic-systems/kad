// Scene-scoped installer for KadEditorStateTopic. Mirrors
// KadPartCatalogInstaller: attaches the topic as a MonoBehaviour on
// DG's shared "Dragonglass.Telemetry" host GameObject so DG's
// TopicRegistry picks it up and its TopicBroadcaster flushes it
// through the same WebSocket as everything else.
//
// Editor-only because the topic's data source (EditorLogic.SelectedPart)
// only exists inside the editor scenes.

using Kad.Catalog;
using UnityEngine;

namespace Kad;

[KSPAddon(KSPAddon.Startup.EditorAny, once: false)]
public class KadEditorStateTopicInstaller : MonoBehaviour {
  private const string LogPrefix = "[KAD/EditorState] ";
  private const string HostName = "Dragonglass.Telemetry";

  private KadEditorStateTopic _attached;

  private void Start() {
    GameObject host = GameObject.Find(HostName);
    if (host == null) {
      Debug.LogWarning(LogPrefix + "no '" + HostName + "' host GameObject; KadEditorStateTopic will not be installed");
      return;
    }
    _attached = host.AddComponent<KadEditorStateTopic>();
  }

  private void OnDestroy() {
    if (_attached != null) {
      Destroy(_attached);
      _attached = null;
    }
  }
}
