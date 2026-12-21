using System.Linq;
using UnityEngine;

namespace MouseGame
{
    public class KitchenMap : MonoBehaviour
    {
        public static KitchenMap Instance { get; private set; }

        [SerializeField] SpawnPoint[] spawns;
        [SerializeField] MouseHole[] holes;
        [SerializeField] FoodSpawnPoint[] foodPoints;
        [SerializeField] CatZone[] catZones;
        [SerializeField] CatSpot catSpot;
        [SerializeField] float waterLevel = -100f;

        public SpawnPoint[] Spawns => spawns;
        public MouseHole[] Holes => holes;
        public FoodSpawnPoint[] FoodPoints => foodPoints;
        public CatZone[] CatZones => catZones;
        public CatSpot CatSpot => catSpot;
        public bool HasWater => waterLevel > -50f;
        public float WaterLevel => waterLevel;
        public bool InWater(Vector3 p) => HasWater && p.y < waterLevel - 0.06f;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        public SpawnPoint GetSpawn(int slot) => spawns.Length == 0 ? null : spawns[(Mathf.Max(1, slot) - 1) % spawns.Length];
        public MouseHole GetHole(int slot) => holes.FirstOrDefault(h => h.index == slot);

#if UNITY_EDITOR
        public void SetWater(float level) => waterLevel = level;

        public void Collect()
        {
            spawns = GetComponentsInChildren<SpawnPoint>(true).OrderBy(s => s.index).ToArray();
            holes = GetComponentsInChildren<MouseHole>(true).OrderBy(h => h.index).ToArray();
            foodPoints = GetComponentsInChildren<FoodSpawnPoint>(true).ToArray();
            catZones = GetComponentsInChildren<CatZone>(true).OrderBy(z => z.index).ToArray();
            catSpot = GetComponentInChildren<CatSpot>(true);
        }
#endif
    }
}
