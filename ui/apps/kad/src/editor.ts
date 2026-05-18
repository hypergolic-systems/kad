import VabEditor from './VabEditor.svelte';

// Entry point loaded by Dragonglass's sidecar via the SceneMapTopic
// override registered in KadUiOverrideAddon.cs. The default-hud shell
// dynamic-imports this module when the active KSP scene is EDITOR,
// mounts the default export itself, then unmounts on scene exit —
// don't ALSO call `mount()` at module load or VabEditor mounts twice,
// each instance attaching its own keydown listener and scheduling its
// own T-hold timer (yielding the duplicate-op symptom we chased
// through the WS layer for three rounds).
export default VabEditor;
