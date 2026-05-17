import { defineConfig } from 'vite';
import { svelte } from '@sveltejs/vite-plugin-svelte';
import { resolve } from 'path';

// Library-mode build emitting ESM modules into dist/, deployed by
// `just install` to GameData/Kad/UI/. Dragonglass's sidecar serves
// these as `/Kad/<file>` and exposes them as `@kad/<entry-name>`
// in the import map — so the entry name must match what we register
// via SceneMapTopic ("vab-editor"), or the dynamic import 404s.
//
// All shared-runtime specifiers (svelte, every @dragonglass/* package)
// are externalized so the bundle never bakes in its own copy — the
// importmap routes them to Dragonglass's emitted runtime, giving KAD
// a single shared Svelte instance with stock and any other UI mod.
//
// Deterministic filenames mirror Dragonglass's runtime config: hashes
// would force a sidecar restart on every UI rebuild.
export default defineConfig({
  // emitCss=false makes svelte-plugin inject component styles via
  // runtime <style> tags rather than emitting a sibling .css file,
  // because Dragonglass deliberately doesn't auto-link mod CSS.
  // When the real UI grows shared sheets, switch to CSS modules +
  // document.adoptedStyleSheets.
  plugins: [svelte({ emitCss: false })],
  build: {
    lib: {
      entry: { 'vab-editor': resolve(__dirname, 'src/editor.ts') },
      formats: ['es'],
    },
    rollupOptions: {
      external: [
        'svelte',
        /^svelte\//,
        /^@dragonglass\//,
      ],
      output: {
        entryFileNames: '[name].js',
        chunkFileNames: 'chunks/[name]-[hash].js',
        assetFileNames: '[name][extname]',
      },
    },
    minify: false,
    modulePreload: false,
    outDir: 'dist',
    emptyOutDir: true,
  },
});
