# Mixamo downloads for Dead Valley

Free with an Adobe account at https://www.mixamo.com. Mixamo characters and animations may be used in commercial games; they must not be redistributed as standalone files (shipping them inside the game is fine).

**Every name below was checked on Mixamo's own search on 2026-11-28** (searches "zombie", "zombie crawl", "crawl", "injured"). Search exactly these words.

## Settings
- Packs and single animations: **Download** → Format **FBX for Unity (.fbx)**, Skin **Without Skin**, Frames per Second **30**, Keyframe Reduction **none**.
- Walks, runs and crawls: tick **In Place** where the box exists (the game moves the zombie itself).
- Save everything into `SourceAssets/Mixamo/Animations` (packs come as a zip: unzip it there). Keep Mixamo's file names.

## 1. The two zombie packs (search "zombie", one download each)
- [ ] **Not So Scary Zombie Pack** (24 animations)
- [ ] **Scary Zombie Pack** (12 animations)

Together they hold most of the zombie set: walks ("Zombie Walk", "Walking" creeping zombie walk), "Zombie Running"/"Zombie Run", "Zombie Crawl", idles (alert, looking around, twitching, scratching, upright twitching), "Zombie Scream", attacks ("Zombie Attack" overhead two-hand and swipe, "Zombie Punching" right hand and jab, "Zombie Headbutt" with hand grab, "Zombie Kicking" snap and thrust), "Zombie Biting" (victim on the ground, standing to biting), "Zombie Neck Bite", hit reactions (flinch, stumble back), "Zombie Stumbling" (stumble right and fall), "Zombie Agonizing", deaths ("Zombie Death" onto back, "Zombie Dying" forward), three "Zombie Stand Up" (from stomach, side, back), "Zombie Transition" (ready to alert, alert to ready), "Zombie Turn".
If any of these is missing from the packs, download it on its own by the name in quotes.

## 2. Crawlers (search "crawl")
- [ ] **Zombie Crawl**: "Zombie Crawling Forward" (main crawler movement; tick In Place)
- [ ] **Low Crawl**: "Super Low Crawl, Or Crawling Up A Wall" (flat, pulling with the arms: the legless crawler)
- [ ] **Male Action Pose**: "Crawling Forward Reaching With Left Hand" (the crawler's grab / attack)
- [ ] **Running Crawl**: "Running On All Fours" (fast crawler)
- [ ] **Getting Up**: "Getting Up From Stomach" (a crawler or knocked-down zombie standing up)
Mixamo has no dedicated "crawl attack"; the game layers "Zombie Biting" on the upper body over the crawl as well.

## 3. Limpers and limb-holders (search "injured")
- [ ] **Male Injured Pack** (20 animations), or at least these singles:
- [ ] **Injured Walk**: "Injury On Right Leg And Arm" (drags a leg)
- [ ] **Injured Walking**: "Walking With Arm Injury" (holds its arm)
- [ ] **Injured Hurting Idle**: "Injured Holding Hurt Leg Idle"
- [ ] **Injured Stumble Idle**: "Injured Stumbling Idle"
- [ ] **Injured Run**: "Injured Running"

## 4. Characters (optional, human-shaped zombies)
In the **Characters** tab search "zombie" and "mutant". Take the ones that look right (research found "Warzombie F Pedroso"; possibly "Copzombie L Actisdato", "Zombiegirl W Kurniawan", "Parasite L Starkie", "Mutant"). Download: Format **FBX for Unity**, Pose **T-pose**, into `SourceAssets/Mixamo/Characters`.

Tell Claude when the files are in. The zombies move to Unity's Animator with Humanoid retargeting, so these play on the current zombies and on any new model.

## Downloaded (2026-11-29)
Downloaded by Claude in the app's browser pane after the owner signed in to Mixamo. Settings: FBX for Unity, 30 fps,
no keyframe reduction; single animations without skin and In Place where Mixamo offers it; packs and characters with
the character in T-pose.
- `Animations/ScaryZombiePack` (12 animations + X Bot) and `Animations/NotSoScaryZombiePack` (24 + X Bot): walks, runs,
  idles, scream, attacks, punches, headbutt, kicks, biting, neck bite, hit reactions, stumbling, agonizing, deaths,
  stand-ups, transitions, turn, crawl and running crawl.
- `Animations/MaleInjuredPack` (20 + X Bot): injured walk, run, idles (hurting, stumbling), turns, backwards.
- `Animations/Crawl`: Zombie Crawl (in place), Low Crawl (in place, the legless crawler), Running Crawl (in place),
  Crawl Reach Left Hand ("Male Action Pose", the crawler's grab), Getting Up From Stomach.
- `Characters` (T-pose, skinned, textures embedded): Zombiegirl W Kurniawan, Copzombie L Actisdato, Warzombie F Pedroso,
  Parasite L Starkie, Romero (file Ch10_nonPBR, 110 MB, high-poly: decimate on import), Skeletonzombie T Avelange,
  Prisoner B Styperek.
Not taken: "Walking With Arm Injury" as a single (the injured pack covers the limp); the clown, pumpkin, girl scout and
other off-theme characters.
