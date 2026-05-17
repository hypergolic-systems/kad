// CraftStage — KAD-owned wrapper around a single loaded ShipConstruct
// and its world-space placement in the editor scene.
//
// KAD wants to render multiple in-progress crafts in the VAB
// simultaneously. Stock KSP only tracks one craft under construction
// via EditorLogic.fetch.ship; every CraftStage we hold is a *separate*
// ShipConstruct that sits outside that singleton, so the stock editor
// FSM ignores its parts (Update/LateUpdate only iterate
// EditorLogic.fetch.ship.parts).
//
// Each stage owns an empty wrapper GameObject placed at our chosen
// world origin; the loaded ShipConstruct's root part transform is
// reparented under it. Destroying the wrapper destroys every Part
// GameObject in the construct; their OnDestroy handlers remove
// themselves from Part.allParts.

using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Kad
{
    public sealed class CraftStage
    {
        public static readonly List<CraftStage> All = new List<CraftStage>();

        public string SourcePath { get; }
        public ShipConstruct Ship { get; }
        public GameObject Root { get; }
        public Vector3 Origin { get; }

        private CraftStage(string sourcePath, ShipConstruct ship, GameObject root, Vector3 origin)
        {
            SourcePath = sourcePath;
            Ship = ship;
            Root = root;
            Origin = origin;
        }

        public static CraftStage Load(string filePath, Vector3 origin)
        {
            if (!File.Exists(filePath))
            {
                Debug.LogWarning($"[KAD] CraftStage.Load: file not found: {filePath}");
                return null;
            }

            ShipConstruct ship;
            try
            {
                ship = ShipConstruction.LoadShip(filePath);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[KAD] CraftStage.Load: ShipConstruction.LoadShip threw for {filePath}: {e}");
                return null;
            }

            if (ship == null || ship.parts == null || ship.parts.Count == 0)
            {
                Debug.LogWarning($"[KAD] CraftStage.Load: LoadShip returned empty for {filePath}");
                return null;
            }

            string name = $"KAD_CraftStage:{Path.GetFileNameWithoutExtension(filePath)}:{All.Count}";
            GameObject root = new GameObject(name);
            root.transform.position = origin;
            root.transform.rotation = Quaternion.identity;

            Transform localRoot = ship.parts[0].localRoot.transform;
            localRoot.SetParent(root.transform, worldPositionStays: false);

            CraftStage stage = new CraftStage(filePath, ship, root, origin);
            All.Add(stage);
            Debug.Log($"[KAD] CraftStage.Load loaded: {filePath} at {origin} ({ship.parts.Count} parts)");
            return stage;
        }

        public void Destroy()
        {
            All.Remove(this);
            if (Root != null) Object.Destroy(Root);
        }
    }
}
