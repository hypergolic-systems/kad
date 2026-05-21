// Decoder for the kadPartCatalog wire frame. Mirrors the positional
// layout in mod/Kad/src/Catalog/KadPartCatalogTopic.cs; any change on
// one side has to land on both.
//
// Allocates a fresh array per frame (rather than reusing a scratch
// instance like DG's flight-rate decoders) because the catalog is a
// one-shot emission, not a 10 Hz stream — the savings wouldn't matter.

import type {
  KadPartCatalogEntry,
  KadPartCatalogResource,
  KadPartModuleInfo,
  KadPartCatalogWire,
} from './topic';

const enum F {
  Name = 0,
  Title = 1,
  Category = 2,
  MajorGroup = 3,
  MinorGroup = 4,
  Manufacturer = 5,
  SourceMod = 6,
  Cost = 7,
  Mass = 8,
  DiameterM = 9,
  Resources = 10,
  Description = 11,
  TechRequired = 12,
  Tags = 13,
  IconBase64 = 14,
  BulkheadProfiles = 15,
  ModuleInfos = 16,
}

export function decodeKadPartCatalog(
  raw: KadPartCatalogWire,
): readonly KadPartCatalogEntry[] {
  if (!Array.isArray(raw)) return [];
  const out: KadPartCatalogEntry[] = [];
  for (const row of raw) {
    if (!Array.isArray(row)) continue;
    out.push({
      name: str(row[F.Name]),
      title: str(row[F.Title]),
      category: str(row[F.Category]),
      majorGroup: str(row[F.MajorGroup]),
      minorGroup: str(row[F.MinorGroup]),
      manufacturer: str(row[F.Manufacturer]),
      sourceMod: str(row[F.SourceMod]),
      cost: num(row[F.Cost]),
      mass: num(row[F.Mass]),
      diameterM: row[F.DiameterM] == null ? null : num(row[F.DiameterM]),
      resources: decodeResources(row[F.Resources]),
      description: str(row[F.Description]),
      techRequired: str(row[F.TechRequired]),
      tags: str(row[F.Tags]),
      iconBase64: str(row[F.IconBase64]),
      bulkheadProfiles: str(row[F.BulkheadProfiles]),
      moduleInfos: decodeModuleInfos(row[F.ModuleInfos]),
    });
  }
  return out;
}

function decodeResources(raw: unknown): readonly KadPartCatalogResource[] {
  if (!Array.isArray(raw)) return [];
  const out: KadPartCatalogResource[] = [];
  for (const entry of raw) {
    if (!Array.isArray(entry) || entry.length < 2) continue;
    out.push([str(entry[0]), num(entry[1])]);
  }
  return out;
}

function decodeModuleInfos(raw: unknown): readonly KadPartModuleInfo[] {
  if (!Array.isArray(raw)) return [];
  const out: KadPartModuleInfo[] = [];
  for (const entry of raw) {
    if (!Array.isArray(entry) || entry.length < 2) continue;
    out.push({ displayName: str(entry[0]), info: str(entry[1]) });
  }
  return out;
}

function str(v: unknown): string {
  return typeof v === 'string' ? v : '';
}

function num(v: unknown): number {
  return typeof v === 'number' ? v : 0;
}
