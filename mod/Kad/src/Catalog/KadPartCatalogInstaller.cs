// Scene-scoped installer for KadPartCatalogTopic. Editor-only, mirroring
// the shape of Dragonglass.Telemetry's own PartCatalogInstaller. Parts
// only matter in the VAB/SPH; attaching in Flight would be wasted bytes
// (the browser only mounts inside the editor scene).
//
// The host GameObject "Dragonglass.Telemetry" is created by DG's
// TelemetryAddon at MainMenu and lives for the rest of the process —
// adding KadPartCatalogTopic as a MonoBehaviour on the same host means
// DG's TopicRegistry picks it up (via Topic.OnEnable) and its
// TopicBroadcaster flushes it through the existing WebSocket. No
// separate transport plumbing needed.

using Kad.Catalog;
using UnityEngine;

namespace Kad;

[KSPAddon(KSPAddon.Startup.EditorAny, once: false)]
public class KadPartCatalogInstaller : MonoBehaviour {
  private const string LogPrefix = "[KAD/Catalog] ";
  private const string HostName = "Dragonglass.Telemetry";

  private KadPartCatalogTopic _attached;

  private void Start() {
    GameObject host = GameObject.Find(HostName);
    if (host == null) {
      Debug.LogWarning(LogPrefix + "no '" + HostName + "' host GameObject; KadPartCatalogTopic will not be installed");
      return;
    }
    _attached = host.AddComponent<KadPartCatalogTopic>();
  }

  private void OnDestroy() {
    if (_attached != null) {
      Destroy(_attached);
      _attached = null;
    }
  }
}
