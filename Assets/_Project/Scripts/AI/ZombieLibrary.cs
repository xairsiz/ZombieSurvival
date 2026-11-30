using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>Which zombie prefabs spawn for each variant. Drag new zombie prefabs in here to add looks.</summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Zombie Library", fileName = "ZombieLibrary")]
    public class ZombieLibrary : ScriptableObject
    {
        public List<GameObject> walkers = new List<GameObject>();
        public List<GameObject> runners = new List<GameObject>();
        public List<GameObject> brutes = new List<GameObject>();
        public List<GameObject> soldiers = new List<GameObject>();
        public List<GameObject> police = new List<GameObject>();
        public List<GameObject> firefighters = new List<GameObject>();
        public List<GameObject> crawlers = new List<GameObject>();
        public List<GameObject> blind = new List<GameObject>();
        public List<GameObject> giants = new List<GameObject>();
        public List<GameObject> hounds = new List<GameObject>();

        [Header("Gore (remaster; built by MixamoZombies so the shaders ship with the game)")]
        public Material goreDrops;
        public Material goreMist;
        public Material goreFlesh;
        public Material goreWound;
        public Material gorePool;
        public Material goreStump;

        public GameObject Pick(ZombieVariant v)
        {
            List<GameObject> list;
            switch (v)
            {
                case ZombieVariant.Runner: list = runners; break;
                case ZombieVariant.Brute: list = brutes; break;
                case ZombieVariant.Soldier: list = soldiers; break;
                case ZombieVariant.Police: list = police; break;
                case ZombieVariant.Firefighter: list = firefighters; break;
                case ZombieVariant.Crawler: list = crawlers; break;
                case ZombieVariant.Blind: list = blind; break;
                case ZombieVariant.Giant: list = giants.Count > 0 ? giants : brutes; break;
                case ZombieVariant.Hound: list = hounds.Count > 0 ? hounds : runners; break;
                default: list = walkers; break;
            }
            if (list == null || list.Count == 0) list = walkers;
            return list != null && list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
        }
    }
}
