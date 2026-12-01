# UI and front end (remaster, 2026-11-30)

Textures behind the title wordmark and the menu grime. Downloaded from ambientCG; processed by a one-off
System.Drawing script (see the vault note) into `Assets/_Project/Art/Remaster/ui/Resources/UIRemaster/`
(Title_DeadValley.png, Grunge_Panel.png).

| Asset | Used for | Author | Page | Licence | Files |
|---|---|---|---|---|---|
| Rust 009 | Displacement map: the worn edges of the title letters | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Rust009 | CC0 | SourceAssets/Remaster/ui/Rust009/files/ (Displacement, Roughness, Color 2K JPG, preview PNG) |
| Scratches 005 | Opacity map: scratches through the title | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=Scratches005 | CC0 | SourceAssets/Remaster/ui/Scratches005/files/ (Opacity, Color 2K JPG, preview PNG) |
| Surface Imperfections 003 | Opacity map: panel grime and film grain | ambientCG (Lennart Demes) | https://ambientcg.com/view?id=SurfaceImperfections003 | CC0 | SourceAssets/Remaster/ui/SurfaceImperfections003/files/ (Opacity, Color 2K JPG, preview PNG) |

The typeface is Barlow Condensed (The Barlow Project Authors, SIL OFL 1.1), already in the project under
`Assets/_Project/Resources/Fonts` with its OFL.txt. No font was downloaded.

# In-game UI (rework 2, 2026-11-30)

Two more type families, downloaded from the official google/fonts repository on GitHub (OFL licence files kept next
to the fonts). Barlow Semi Condensed sets list rows and stat labels; Atkinson Hyperlegible, designed by the Braille
Institute for low-vision readers, sets sentences and tooltips.

| Asset | Used for | Author | Page | Licence | Files |
|---|---|---|---|---|---|
| Barlow Semi Condensed (Regular, Medium, SemiBold, Bold) | Item list rows, stat labels, crafting rows | The Barlow Project Authors (Jeremy Tribby) | https://github.com/google/fonts/tree/main/ofl/barlowsemicondensed | SIL OFL 1.1 | SourceAssets/Rework2/ui/fonts/BarlowSemiCondensed/ (4 TTF, OFL.txt); copied to Assets/_Project/Art/Rework2/ui/Resources/Fonts/ |
| Atkinson Hyperlegible (Regular, Bold) | Descriptions, tooltips, help text | Braille Institute of America | https://github.com/google/fonts/tree/main/ofl/atkinsonhyperlegible | SIL OFL 1.1 | SourceAssets/Rework2/ui/fonts/AtkinsonHyperlegible/ (2 TTF, OFL.txt); copied to Assets/_Project/Art/Rework2/ui/Resources/Fonts/ |

The status icons, container and equipment glyphs are original drawings made for this game in code
(`Assets/_Project/Scripts/UI/Glyphs.cs`), not taken from an icon set. The item icons are renders of the game's own
item models (`Assets/_Project/Editor/UI/IconBaker.cs`).
