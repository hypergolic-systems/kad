// Oracle that decides how each AvailablePart slots into KAD's part
// browser: category bucket (Command, Tanks, Engines, SRBs, …), an
// optional major subgroup ("Liquid Fuel + Oxidizer", "Nuclear Engine",
// "Probe Core", …), a minor subgroup keyed off bulkhead size, the
// numeric diameter, and the part's owning mod folder.
//
// Pure — no Unity-frame deps, no caching — so the catalog topic can
// call it once per part during its one-shot WriteData and discard the
// result. Stock KSP's PartCategories enum is the seed, but it's coarse
// (everything with thrust lands in `Engine`, regardless of whether it
// burns solid, liquid, xenon, or LH2), so we look at the prefab's
// PartModules + Resources to derive the real classification.
//
// Rules deliberately fail open ("Other" major, "Other" minor) rather
// than throwing — a single weird mod part shouldn't take the topic
// down. Loose ends accumulate in those buckets and get fixed in
// follow-up iteration.

using System.Collections.Generic;
using System.Linq;

namespace Kad.Catalog;

public static class PartClassifier {
  public struct Classification {
    public string Category;     // see Categories.*
    public string MajorGroup;   // "" when the category has no meaningful split
    public string MinorGroup;   // size label or "Radial" / "Other"
    public float? DiameterM;    // numeric meters from primary stack size, else null
    public string SourceMod;    // "Stock" / "Making History" / mod folder name
  }

  public static class Categories {
    public const string Command          = "Command";
    public const string Tanks            = "Tanks";
    public const string Engines          = "Engines";
    public const string SRBs             = "Solid Rocket Boosters";
    public const string Structural       = "Structural";
    public const string Aerodynamic      = "Aerodynamic";
    public const string Control          = "Control";
    public const string Power            = "Power";
    public const string Communications   = "Communications";
    public const string Science          = "Science";
    public const string GroundAndLights  = "Ground & Lights";
    public const string Other            = "Other";
  }

  public static Classification Classify(AvailablePart ap) {
    var c = new Classification {
      Category = MapCategory(ap),
      MajorGroup = "",
      MinorGroup = "Other",
      DiameterM = null,
      SourceMod = MapSourceMod(ap.partUrl),
    };

    (c.MinorGroup, c.DiameterM) = MapSize(ap.bulkheadProfiles);

    // SRBs are a slice of the stock `Engine` bucket — promote them so
    // they sort and group separately in the browser.
    if (c.Category == Categories.Engines && IsSolidBooster(ap)) {
      c.Category = Categories.SRBs;
    }

    c.MajorGroup = MapMajorGroup(ap, c.Category);
    return c;
  }

  // ── category ────────────────────────────────────────────────────────

  private static string MapCategory(AvailablePart ap) {
    switch (ap.category) {
      case PartCategories.Pods:          return ClassifyPod(ap);
      case PartCategories.FuelTank:      return Categories.Tanks;
      case PartCategories.Engine:        return Categories.Engines;
      case PartCategories.Propulsion:    return Categories.Engines;
      case PartCategories.Structural:    return Categories.Structural;
      case PartCategories.Coupling:      return Categories.Structural;
      case PartCategories.Aero:          return Categories.Aerodynamic;
      case PartCategories.Control:       return Categories.Control;
      case PartCategories.Electrical:    return Categories.Power;
      case PartCategories.Communication: return Categories.Communications;
      case PartCategories.Science:       return Categories.Science;
      case PartCategories.Ground:        return Categories.GroundAndLights;
      case PartCategories.Thermal:       return Categories.Structural;
      case PartCategories.Cargo:         return Categories.Structural;
      case PartCategories.Payload:       return Categories.Structural;
      case PartCategories.Robotics:      return Categories.Control;
      // Stock's `Utility` bucket is a catch-all: ladders, lights,
      // parachutes, docking ports, RCS tanks, cargo bays, monoprop
      // tanks, ISRU converters, crew cabins, etc. Dispatch on
      // PartModule presence so each lands in the right KAD category.
      case PartCategories.Utility:       return ClassifyUtility(ap);
      // PartCategories.none (= -1) is the placeholder for parts that
      // never set a category — fall through to module-based sniffing
      // so they don't all pile up in "Other".
      default:                           return ClassifyUtility(ap);
    }
  }

  // Stock Pods may be either crewed command pods or uncrewed probe
  // cores. KAD splits them at the major-group level (Command Pod /
  // Probe Core), so just return Command here. The split happens in
  // MapMajorGroup via IsCrewed.
  private static string ClassifyPod(AvailablePart ap) {
    return Categories.Command;
  }

  // Decode a stock-Utility (or uncategorised) part into a more useful
  // KAD bucket by looking at which PartModule it carries. Order
  // matters: a docking port that happens to carry MonoPropellant
  // (some stock parts do) reads to the player as "docking port", not
  // "tank" — so check distinctive structural / aero modules first;
  // fall through to a resource sniff for tanks last.
  private static string ClassifyUtility(AvailablePart ap) {
    if (ap.partPrefab == null) return Categories.Other;
    Part p = ap.partPrefab;

    if (p.GetComponent<RetractableLadder>() != null)          return Categories.Structural;
    if (p.GetComponent<ModuleDockingNode>() != null)          return Categories.Structural;
    if (p.GetComponent<ModuleCargoBay>() != null)             return Categories.Structural;
    // ModuleAblator covers stock heat shields (Mk1, 1.25m, 2.5m, etc.);
    // KSP doesn't ship a ModuleHeatShield class — Squad models the
    // ablating shield on ModuleAblator with thermal properties.
    if (p.GetComponent<ModuleAblator>() != null)              return Categories.Structural;
    if (p.GetComponent<ModuleProceduralFairing>() != null)    return Categories.Aerodynamic;
    if (p.GetComponent<ModuleParachute>() != null)            return Categories.Aerodynamic;
    if (p.GetComponent<ModuleLight>() != null)                return Categories.GroundAndLights;
    if (p.GetComponent<ModuleDeployableSolarPanel>() != null) return Categories.Power;
    if (p.GetComponent<ModuleGenerator>() != null)            return Categories.Power;
    if (p.GetComponent<ModuleResourceConverter>() != null)    return Categories.Power;
    if (p.GetComponent<ModuleResourceHarvester>() != null)    return Categories.Power;
    if (p.GetComponent<ModuleRCS>() != null)                  return Categories.Control;
    if (p.GetComponent<ModuleReactionWheel>() != null)        return Categories.Control;
    if (p.GetComponent<ModuleDataTransmitter>() != null)      return Categories.Communications;
    if (p.GetComponent<ModuleScienceExperiment>() != null)    return Categories.Science;
    if (p.GetComponent<ModuleScienceContainer>() != null)     return Categories.Science;
    if (p.GetComponent<ModuleEngines>() != null)              return Categories.Engines;
    // Crew cabin / passenger seat — has CrewCapacity but no
    // ModuleCommand. Treat as Command so it lands near the pods.
    if (p.GetComponent<ModuleCommand>() != null)              return Categories.Command;
    if (p.CrewCapacity > 0)                                   return Categories.Command;

    if (HasFluidResource(p))                                  return Categories.Tanks;

    return Categories.Other;
  }

  private static bool HasFluidResource(Part p) {
    if (p.Resources == null) return false;
    foreach (PartResource r in p.Resources) {
      if (r == null || r.maxAmount <= 0.0) continue;
      switch (r.resourceName) {
        case "LiquidFuel":
        case "Oxidizer":
        case "MonoPropellant":
        case "XenonGas":
        case "Ore":
          return true;
      }
    }
    return false;
  }

  // ── major group (category-specific) ─────────────────────────────────

  private static string MapMajorGroup(AvailablePart ap, string category) {
    if (category == Categories.Tanks)   return TankResourceLabel(ap);
    if (category == Categories.Engines) return EngineTypeLabel(ap);
    if (category == Categories.SRBs)    return "Solid Rocket Booster";
    if (category == Categories.Command) return IsCrewed(ap) ? "Crewed Pod" : "Probe Core";
    return "";
  }

  private static bool IsCrewed(AvailablePart ap) {
    return ap.partPrefab != null && ap.partPrefab.CrewCapacity > 0;
  }

  // Tank's primary resource set, ignoring zero-capacity decoratives.
  // The combinations we care about happen to be small — almost every
  // stock tank is one of LF+Ox / LF / Ox / Mono / Xenon / Ore — so a
  // string-keyed switch is clearer than a flags enum.
  private static string TankResourceLabel(AvailablePart ap) {
    if (ap.partPrefab == null) return "Other Resources";

    bool lf = false, ox = false, mono = false, xenon = false, ore = false, other = false;
    foreach (PartResource r in ap.partPrefab.Resources) {
      if (r == null || r.maxAmount <= 0.0) continue;
      switch (r.resourceName) {
        case "LiquidFuel":     lf = true; break;
        case "Oxidizer":       ox = true; break;
        case "MonoPropellant": mono = true; break;
        case "XenonGas":       xenon = true; break;
        case "Ore":            ore = true; break;
        // ElectricCharge / Ablator / etc. show up on tanks as side
        // resources — don't let them push the part into "Other".
        case "ElectricCharge":
        case "Ablator":
        case "IntakeAir":
        case "IntakeAtm":
          break;
        default:               other = true; break;
      }
    }

    if (lf && ox)    return "Liquid Fuel + Oxidizer";
    if (lf)          return "Liquid Fuel";
    if (ox)          return "Oxidizer";
    if (mono)        return "Monopropellant";
    if (xenon)       return "Xenon";
    if (ore)         return "Ore";
    if (other)       return "Other Resources";
    return "Empty";  // structural/decorative tank with no resources
  }

  // Engine major-group from propellant set + engineType. We trust
  // engineType when it's set to anything specific (Nuclear, Electric,
  // MonoProp); otherwise inspect propellants — most stock engines leave
  // engineType=Generic and rely on the player to read the tooltip.
  private static string EngineTypeLabel(AvailablePart ap) {
    ModuleEngines me = FindEngineModule(ap);
    if (me == null) return "Other";

    switch (me.engineType) {
      case EngineType.Nuclear:   return "Nuclear Engine";
      case EngineType.Electric:  return "Ion Engine";
      case EngineType.MonoProp:  return "Monoprop Thruster";
      case EngineType.Turbine:   return "Air-breathing (Turbine)";
      case EngineType.ScramJet:  return "Air-breathing (Scramjet)";
      case EngineType.Piston:    return "Air-breathing (Piston)";
    }

    bool lf = HasPropellant(me, "LiquidFuel");
    bool ox = HasPropellant(me, "Oxidizer");
    bool intake = HasPropellant(me, "IntakeAir") || HasPropellant(me, "IntakeAtm");
    bool mono = HasPropellant(me, "MonoPropellant");
    bool xenon = HasPropellant(me, "XenonGas");

    if (intake && lf)       return "Air-breathing (Jet)";
    if (lf && ox)           return "Liquid Engine";
    if (lf)                 return "Nuclear Engine";  // LV-N pattern
    if (mono)               return "Monoprop Thruster";
    if (xenon)              return "Ion Engine";
    return "Other";
  }

  private static ModuleEngines FindEngineModule(AvailablePart ap) {
    if (ap.partPrefab == null) return null;
    // GetComponent finds derived types too, so this also catches
    // ModuleEnginesFX (which inherits ModuleEngines).
    return ap.partPrefab.GetComponent<ModuleEngines>();
  }

  private static bool HasPropellant(ModuleEngines me, string name) {
    if (me?.propellants == null) return false;
    for (int i = 0; i < me.propellants.Count; i++) {
      Propellant p = me.propellants[i];
      if (p != null && p.name == name) return true;
    }
    return false;
  }

  private static bool IsSolidBooster(AvailablePart ap) {
    ModuleEngines me = FindEngineModule(ap);
    if (me == null) return false;
    if (me.engineType == EngineType.SolidBooster) return true;
    return HasPropellant(me, "SolidFuel");
  }

  // ── minor group (size) ─────────────────────────────────────────────

  // Stock's `bulkheadProfiles` is a CSV like "size1,size2,srf". We pick
  // the largest stack profile (so a 1.25↔2.5 adapter sorts as 2.5 Large
  // rather than 1.25 Small) and fall through to "Radial" / "Other" when
  // no recognisable stack node is present.
  private static (string label, float? diameter) MapSize(string bulkheadProfiles) {
    if (string.IsNullOrEmpty(bulkheadProfiles)) return ("Other", null);

    string[] profiles = bulkheadProfiles.Split(',');
    (string label, float diameter) best = (null, -1f);
    bool sawRadial = false;
    bool sawMk2 = false, sawMk3 = false;

    foreach (string raw in profiles) {
      string p = raw.Trim();
      if (p.Length == 0) continue;
      if (p == "srf") { sawRadial = true; continue; }
      if (p == "mk2") { sawMk2 = true; continue; }
      if (p == "mk3") { sawMk3 = true; continue; }

      (string label, float diameter)? size = SizeFromProfile(p);
      if (size.HasValue && size.Value.diameter > best.diameter) {
        best = size.Value;
      }
    }

    if (best.label != null)   return (best.label, best.diameter);
    if (sawMk3)               return ("Mk3", null);
    if (sawMk2)               return ("Mk2", null);
    if (sawRadial)            return ("Radial", null);
    return ("Other", null);
  }

  private static (string label, float diameter)? SizeFromProfile(string profile) {
    switch (profile) {
      case "size0":   return ("0.625m Tiny",    0.625f);
      case "size1":   return ("1.25m Small",    1.25f);
      case "size1p5": return ("1.875m Med-S",   1.875f);
      case "size2":   return ("2.5m Large",     2.5f);
      case "size3":   return ("3.75m X-Large",  3.75f);
      case "size4":   return ("5m Huge",        5f);
      case "size5":   return ("7.5m Mega",      7.5f);
      default:        return null;
    }
  }

  // ── source mod ─────────────────────────────────────────────────────

  // partUrl is the path under GameData with the .cfg filename stripped,
  // e.g. "Squad/Parts/Engine/liquidEngineLV-T30/liquidEngineLV-T30".
  // First segment is the mod folder; the two SquadExpansion subfolders
  // map to the friendlier "Making History" / "Breaking Ground" labels.
  private static string MapSourceMod(string partUrl) {
    if (string.IsNullOrEmpty(partUrl)) return "Unknown";

    string[] parts = partUrl.Split('/');
    if (parts.Length == 0) return "Unknown";

    string root = parts[0];
    if (root == "Squad") return "Stock";
    if (root == "SquadExpansion" && parts.Length >= 2) {
      if (parts[1] == "MakingHistory") return "Making History";
      if (parts[1] == "Serenity")       return "Breaking Ground";
    }
    return root;
  }
}
