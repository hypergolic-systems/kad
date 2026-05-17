// Reactive subscription to the kadPartCatalog topic. Mirrors DG's
// usePartCatalog: the topic is a one-shot emission on EDITOR scene
// entry, so the hook caches the first frame and re-emits on
// re-subscription. Editor re-entry spawns a fresh server-side topic
// instance (KadPartCatalogInstaller is `once: false`), so this never
// risks serving stale data after a KSP scene round-trip.

import { getKsp } from '@dragonglass/telemetry/svelte';
import { KadPartCatalogTopic } from './topic';
import { decodeKadPartCatalog } from './decode';
import type { KadPartCatalogEntry } from './topic';

export interface KadPartCatalogData {
  readonly entries: readonly KadPartCatalogEntry[];
}

/**
 * Subscribe to the KAD part catalog. Returns a reactive proxy whose
 * `entries` flips from `[]` to the full catalog on first server frame.
 *
 * Must be called during component initialization — needs Svelte's
 * `$effect` for cleanup.
 */
export function useKadPartCatalog(): KadPartCatalogData {
  const telemetry = getKsp();
  const data = $state<KadPartCatalogData>({ entries: [] });

  $effect(() => {
    return telemetry.subscribe(KadPartCatalogTopic, (raw) => {
      const entries = decodeKadPartCatalog(raw);
      (data as { entries: readonly KadPartCatalogEntry[] }).entries = entries;
    });
  });

  return data;
}
