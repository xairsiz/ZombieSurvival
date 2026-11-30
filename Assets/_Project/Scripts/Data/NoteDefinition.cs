using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A collectible (rework 2; Dead Island's ID cards, newspaper cuttings and tapes, made local): camp radio
    /// transcripts, notices and holiday-camp badges. Reading one adds it to the journal for good.
    /// </summary>
    [CreateAssetMenu(menuName = "Zombie Survival/Note", fileName = "Note")]
    public class NoteDefinition : ItemDefinition
    {
        [Tooltip("Journal group, e.g. \"Radio Heulwen\" or \"Camp badges\"")]
        public string collection = "Notes";
        [TextArea(4, 12)] public string body;

        public override string GetStatsText() => $"{collection}. Read it to keep it in your journal.";
    }
}
