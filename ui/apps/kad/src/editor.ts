import { mount } from 'svelte';
import VabEditor from './VabEditor.svelte';

// Entry point loaded by Dragonglass's sidecar via the SceneMapTopic
// override registered in KadUiOverrideAddon.cs. The default-hud shell
// dynamic-imports this module when the active KSP scene is EDITOR,
// mounts the default export, then unmounts on scene exit.
mount(VabEditor, { target: document.getElementById('app') ?? document.body });

export default VabEditor;
