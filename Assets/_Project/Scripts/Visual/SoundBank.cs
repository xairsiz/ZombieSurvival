using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Named groups of real sound recordings (Resources/SoundBank). AudioFX picks a random clip from a group.
    /// Anything missing here falls back to the synthesized sounds in ProceduralAudio.
    /// Rebuilt by "Zombie Survival → Import Sounds"; you can also drag clips in by hand.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Sound Bank", fileName = "SoundBank")]
    public class SoundBank : ScriptableObject
    {
        [Serializable]
        public class Group
        {
            public string name;
            [Range(0f, 2f)] public float volume = 1f;
            public List<AudioClip> clips = new List<AudioClip>();
        }

        public List<Group> groups = new List<Group>();
        Dictionary<string, Group> map;

        public Group Find(string name)
        {
            if (map == null || map.Count != groups.Count)
            {
                map = new Dictionary<string, Group>();
                foreach (var g in groups) if (g != null && !string.IsNullOrEmpty(g.name)) map[g.name] = g;
            }
            return name != null && map.TryGetValue(name, out var gr) && gr.clips.Count > 0 ? gr : null;
        }
    }
}
