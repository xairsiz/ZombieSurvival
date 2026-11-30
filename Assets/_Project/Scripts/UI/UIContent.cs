using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Words the menus and loading screens show: loading tips, the five sections' title cards, the key list and the
    /// credits roll (built from every CREDITS.md at build time by the editor's CreditsBuilder).
    /// </summary>
    public static class UIContent
    {
        // ------------------------------------------------------------------ loading tips (original)
        public static readonly string[] Tips =
        {
            "Gunfire carries for streets. Every shot you fire is an invitation; a bat or a crowbar keeps the conversation private.",
            "Bleeding does not stop on its own. Bandage it before you do anything else.",
            "Night is longer than it looks on the clock. The dead are quicker after dark, and there are more of them.",
            "Your torch shows you the way, and shows them where you are.",
            "Crouch to move quietly. The blind ones in the chapels hunt by ear alone.",
            "Hold E to search cupboards, car boots and bodies. Somebody always kept a tin of beans at the back.",
            "Every weapon learns with you. Hits and kills raise its mastery: it wears more slowly and repairs better.",
            "A workbench turns rubbish into bandages, nails and weapon parts. Build one, or find one in a garage.",
            "Fuel and engine parts will get an abandoned car running. Driving is fast, loud and very good at drawing a crowd.",
            "Manual gearboxes need the clutch: hold C, shift, then ease off. Stall it on a busy street and you will learn quickly.",
            "Hunger and thirst creep up on you. A full stomach is the only thing that lets your wounds knit.",
            "A rush can come at any hour. When the moaning swells, find a doorway and make them come to you one at a time.",
            "Horde nights are counted down under the clock. Spend the day before one stocking up.",
            "Dropped everything when you died? It is still where you fell. Go and get it back.",
            "Suppressors make gunshots little more than a cough. The dead at the end of the street will not hear a thing.",
            "Broken weapons still swing, but barely. Duct tape and scrap metal keep melee weapons in one piece.",
            "Doorways, stairwells and narrow alleys are your friends. Open ground belongs to them.",
            "The wind off the bay carries sound. On the seafront, they hear you before they see you.",
            "Crymlyn Bog swallows footsteps and bodies alike. Keep to the boardwalks.",
            "Alarms and generators bring every corpse in earshot. Switch one on only when you are ready to hold your ground.",
        };

        /// <summary>A random tip for the section being loaded: tips that name another section are left out.</summary>
        public static int TipFor(int section)
        {
            var ok = new List<int>();
            for (int i = 0; i < Tips.Length; i++)
            {
                bool other = false;
                for (int s = 0; s < Sections.Length; s++)
                    if (s != section && (Tips[i].Contains(Sections[s].name) || (s == 4 && Tips[i].Contains("seafront")) || (s == 2 && Tips[i].Contains("Crymlyn")))) other = true;
                if (!other) ok.Add(i);
            }
            return ok.Count > 0 ? ok[Random.Range(0, ok.Count)] : 0;
        }

        // ------------------------------------------------------------------ sections
        public struct Section
        {
            public string id, name, welsh, line;
            public Vector2Int tile;
        }

        /// <summary>The five sections of the open world, by their 1024 m tile (see the editor's WorldLayout). Names here
        /// are what the title cards show; keep them in step with each IRegionBuilder.DisplayName.</summary>
        public static readonly Section[] Sections =
        {
            // taglines from the remaster research (original wording)
            new Section { id = "morriston", tile = new Vector2Int(0, 0), name = "Morriston", welsh = "Treforys", line = "Closing time came early." },
            new Section { id = "riverside", tile = new Vector2Int(0, 1), name = "Pont-yr-Alcan", welsh = "Cwm Tawe", line = "The chapel doors are barred from the inside." },
            new Section { id = "bog", tile = new Vector2Int(1, 0), name = "Crymlyn Bog", welsh = "Cors Crymlyn", line = "Stay on the boardwalk." },
            new Section { id = "city", tile = new Vector2Int(0, -1), name = "Swansea City Centre", welsh = "Canol y Ddinas", line = "Everything must go." },
            new Section { id = "funfair", tile = new Vector2Int(-1, -1), name = "Heulwen Pleasure Beach", welsh = "Traeth Heulwen", line = "Last ride of the season." },
        };

        public const float Tile = 1024f;

        /// <summary>The section a world position lies in, or -1 for the open country between them.</summary>
        public static int SectionAt(Vector3 p)
        {
            var t = new Vector2Int(Mathf.RoundToInt(p.x / Tile), Mathf.RoundToInt(p.z / Tile));
            for (int i = 0; i < Sections.Length; i++) if (Sections[i].tile == t) return i;
            return -1;
        }

        // ------------------------------------------------------------------ key bindings (the game's fixed keys)
        public static readonly (string group, string action, string keys)[] Keys =
        {
            ("On foot", "Move", "W A S D"),
            ("On foot", "Sprint", "SHIFT"),
            ("On foot", "Crouch", "CTRL / C"),
            ("On foot", "Jump", "SPACE"),
            ("On foot", "Fire / swing", "LMB"),
            ("On foot", "Aim down sights", "RMB"),
            ("On foot", "Reload / clear a jam", "R"),
            ("On foot", "Use, pick up, open", "E"),
            ("On foot", "Search (hold)", "E"),
            ("On foot", "Torch", "F"),
            ("On foot", "Quick slots", "1 2 3 4 5"),
            ("On foot", "Next / previous weapon", "WHEEL"),
            ("On foot", "Holster", "Q"),
            ("On foot", "Drop held item", "G"),
            ("Menus", "Inventory", "TAB / I"),
            ("Menus", "Pause", "ESC"),
            ("Menus", "Controls card", "F1"),
            ("Driving", "Accelerate / brake", "W / S"),
            ("Driving", "Steer", "A / D"),
            ("Driving", "Handbrake", "SPACE"),
            ("Driving", "Clutch", "C"),
            ("Driving", "Gear up / down", "SHIFT / CTRL"),
            ("Driving", "Start the engine", "R"),
            ("Driving", "Cockpit / chase view", "V"),
            ("Driving", "Get out", "E"),
        };

        // ------------------------------------------------------------------ credits
        public struct CreditLine { public int kind; public string a, b; }   // kind 0 = heading, 1 = entry, 2 = note

        static List<CreditLine> credits;

        /// <summary>The credits roll, parsed from Resources/UIRemaster/Credits.txt (written by the editor's
        /// CreditsBuilder from Credits/*.md and SourceAssets/**/CREDITS.md before every player build).
        /// Format: "# Heading", "Name|Detail", "&gt; note".</summary>
        public static List<CreditLine> Credits
        {
            get
            {
                if (credits != null) return credits;
                credits = new List<CreditLine>();
                var ta = Resources.Load<TextAsset>("UIRemaster/Credits");
                string text = ta ? ta.text : "# Credits\nCredits file missing|Run Zombie Survival / Build Credits";
                foreach (var raw in text.Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    if (line.Length == 0) continue;
                    if (line.StartsWith("# "))
                    {
                        // a heading straight after another heading (a file's title over its first section) gives way
                        if (credits.Count > 0 && credits[credits.Count - 1].kind == 0) credits.RemoveAt(credits.Count - 1);
                        credits.Add(new CreditLine { kind = 0, a = line.Substring(2) });
                    }
                    else if (line.StartsWith("> ")) credits.Add(new CreditLine { kind = 2, a = line.Substring(2) });
                    else
                    {
                        int bar = line.IndexOf('|');
                        credits.Add(new CreditLine { kind = 1, a = bar >= 0 ? line.Substring(0, bar) : line, b = bar >= 0 ? line.Substring(bar + 1) : "" });
                    }
                }
                return credits;
            }
        }
    }
}
