// The game's sound keys and how each plays (rework 2 audio). Every key the code asks for is here; each points at clip
// sets made by the sourcing helpers (D:\DV-assets\audio\processed\<set>) or at specific files of a set.
// Fields: sets, files (set/file.wav), db, pitch (+- fraction), vvar (+- volume fraction), voices, bus, min, max (m),
// ctx ("firearm": only while a gun is held), layers [[key, chance, delay s, dB]], fixedPitch, duck [dB, release s],
// loop, gunRank (dB under the pump at 400 ms short-term), note (stand-ins and gaps, said plainly).
const W = 'PlayerWeapons', F = 'PlayerFoley', H = 'PlayerHurt', PV = 'PlayerVoice', I = 'Impacts', G = 'Gore', V = 'Vehicles',
  ZV = 'ZombieVocals', ZF = 'ZombieFoley', B = 'AmbienceBeds', S = 'AmbienceSpots', M = 'Music', U = 'UI';
const k = {};
const add = (key, o) => { k[key] = o; };

// ---------------------------------------------------------------- guns: reports, mechanics, tails (AUD5)
add('shot_pistol', { sets: ['shot_glock_fp'], bus: W, pitch: 0.03, voices: 3, gunRank: -4 });
add('shot_deagle', { sets: ['shot_magnum50_fp'], bus: W, pitch: 0.03, voices: 3, gunRank: -0.5 });
add('shot_revolver', { sets: ['shot_revolver357_fp'], bus: W, pitch: 0.03, voices: 3, gunRank: -1.5 });
add('shot_smg', { sets: ['shot_uzi_fp'], bus: W, pitch: 0.03, voices: 4, gunRank: -5 });
add('shot_rifle', { sets: ['shot_ak47_fp'], bus: W, pitch: 0.03, voices: 4, gunRank: -2.5 });
add('shot_shotgun', { sets: ['shot_shotgun12_fp'], bus: W, pitch: 0.03, voices: 3, gunRank: 0 });
add('shot_suppressed', { sets: ['shot_suppressed_9mm'], bus: W, pitch: 0.03, voices: 3, db: -3 });
add('mech_pistol', { sets: ['mech_pistol_slide'], bus: W, pitch: 0.05, voices: 2 });
add('mech_deagle', { sets: ['mech_pistol_slide'], bus: W, pitch: 0.05, voices: 2, note: 'shares the 9 mm slide recordings (no .50 AE slide recording)' });
add('mech_revolver', { sets: ['mech_revolver'], bus: W, pitch: 0.05, voices: 2 });
add('mech_rifle', { sets: ['mech_rifle_bolt'], bus: W, pitch: 0.05, voices: 3 });
add('mech_smg', { sets: ['mech_smg_bolt'], bus: W, pitch: 0.05, voices: 3 });
add('mech_shotgun', { sets: ['shotgun_pump'], bus: W, pitch: 0.04, voices: 1 });
// Left out of the tails: the AKM heard from 55 m (a short distant report, 0.74 s, not an echo tail) and the AK burst in
// stone catacombs (a vault, not the terrace rooms the game's interiors are); AUD12: outdoor street 1.2-1.8 s, rooms shorter
const TAIL_OUT = ['tail_out_rifle/tail_out_rifle_01.wav'], TAIL_IN = ['tail_in_rifle/tail_in_rifle_02.wav'];
for (const [ctx, out, inn] of [['pistol', 'tail_out_handgun', 'tail_in_handgun'], ['smg', 'tail_out_handgun', 'tail_in_handgun'],
  ['revolver', 'tail_out_magnum', 'tail_in_handgun'], ['deagle', 'tail_out_magnum', 'tail_in_handgun'],
  ['rifle', 'tail_out_rifle', 'tail_in_rifle'], ['shotgun', 'tail_out_shotgun', 'tail_in_shotgun']]) {
  // rework 3 (AUD007): the player's own shot gets a near-field street answer and a short room slap, never a distant
  // perspective (the old outdoor tails were shots heard 55-75 m away or over a hill: "it sounds like shooting far
  // away"). The old sets stay on disk for distant NPC gunfire later.
  add('tail_out_' + ctx, { sets: ['tail_out_near'], bus: W, pitch: 0.015, voices: 2, note: `rework 3: near-field reflections; was ${out}` });
  add('tail_in_' + ctx, { sets: ['tail_in_room'], bus: W, pitch: 0.015, voices: 2, note: `rework 3: a short room slap; was ${inn}` });
  // the close shot's body: the gun's own report below 150 Hz, played under the report
  add('punch_' + ctx, { sets: ['punch_' + ctx], bus: W, pitch: 0.0, voices: 3, note: 'rework 3: the report\'s own low end' });
}
// dry fire, jams, handling, reloads (per gun through "@context")
add('dry', { sets: ['dry_fire'], bus: F, pitch: 0.05, voices: 2 });
add('jam', { sets: ['jam'], bus: F, pitch: 0.05, voices: 1 });
add('equip', { sets: ['weapon_draw'], bus: F, pitch: 0.05, voices: 2 });
for (const c of ['fists', 'blade', 'blunt', 'metal']) add('equip@' + c, { sets: ['pickup'], bus: F, pitch: 0.05, voices: 2 });
add('rl_click', { sets: ['dry_fire'], bus: F, pitch: 0.05, voices: 2, note: 'the magazine-release button: a trigger click recording' });
add('rl_mag_out', { sets: ['pistol_mag_out'], bus: F, pitch: 0.04, voices: 2 });
add('rl_mag_in', { sets: ['pistol_mag_in'], bus: F, pitch: 0.04, voices: 2 });
add('rl_slide', { sets: ['pistol_slide_release'], bus: F, pitch: 0.04, voices: 2 });
add('rl_bolt', { sets: ['rifle_charge'], bus: F, pitch: 0.04, voices: 2 });
add('rl_mag_out@rifle', { sets: ['rifle_mag_out'], bus: F, pitch: 0.04, voices: 2 });
add('rl_mag_in@rifle', { sets: ['rifle_mag_in'], bus: F, pitch: 0.04, voices: 2 });
add('rl_bolt@rifle', { sets: ['rifle_charge'], bus: F, pitch: 0.04, voices: 2 });
add('rl_mag_out@smg', { sets: ['smg_mag_out', 'pistol_mag_out'], bus: F, pitch: 0.04, voices: 2 });
add('rl_mag_in@smg', { sets: ['smg_mag_in', 'pistol_mag_in'], bus: F, pitch: 0.04, voices: 2 });
add('rl_bolt@smg', { sets: ['smg_bolt'], bus: F, pitch: 0.04, voices: 2 });
add('rl_click@revolver', { sets: ['revolver_open'], bus: F, pitch: 0.04, voices: 2 });
add('rl_eject', { sets: ['revolver_eject'], bus: F, pitch: 0.05, voices: 3 });
add('rl_round', { sets: ['revolver_round_in'], bus: F, pitch: 0.05, voices: 3 });
add('rl_cyl_close', { sets: ['revolver_close'], bus: F, pitch: 0.04, voices: 2 });
add('rl_shell', { sets: ['shotgun_shell_in'], bus: F, pitch: 0.05, voices: 3 });
add('rl_shell_chamber', { sets: ['shotgun_shell_in'], bus: F, pitch: 0.05, voices: 2 });
add('rl_mag_in@shotgun', { sets: ['shotgun_shell_in'], bus: F, pitch: 0.05, voices: 2 });
add('rack', { sets: ['mech_pistol_slide'], bus: F, pitch: 0.04, voices: 1 });
add('rack@pistol', { sets: ['mech_pistol_slide'], bus: F, pitch: 0.04, voices: 1 });
add('rack@shotgun', { sets: ['shotgun_pump'], bus: F, pitch: 0.03, voices: 1 });
add('rack@rifle', { sets: ['rifle_charge'], bus: F, pitch: 0.04, voices: 1 });
add('mag_out', { sets: ['pistol_mag_out'], bus: F, pitch: 0.04, voices: 1 });
add('mag_out@rifle', { sets: ['rifle_mag_out'], bus: F, pitch: 0.04, voices: 1 });
// casings and hulls per surface (AUD11)
for (const s of ['concrete', 'wood', 'dirt', 'metal']) add('casing_' + s, { sets: ['casing_' + s], bus: I, pitch: 0.08, voices: 6, max: 14 });
add('hull_concrete', { sets: ['hull_concrete'], bus: I, pitch: 0.06, voices: 4, max: 14 });
add('hull_wood', { sets: ['hull_concrete'], bus: I, pitch: 0.06, voices: 4, max: 14, db: -3, note: 'no hull-on-wood recording: the hull on concrete, quieter' });
add('hull_dirt', { sets: ['hull_concrete'], bus: I, pitch: 0.06, voices: 4, max: 14, db: -8, note: 'no hull-on-earth recording: the hull on concrete, much quieter' });
// bullet impacts (AUD11)
for (const s of ['concrete', 'metal', 'wood', 'dirt', 'glass', 'water']) add('impact_' + s, { sets: ['impact_' + s], bus: I, pitch: 0.06, voices: 4, max: 35 });
// X20 (no tonal line >= 100 ms within 30 dB of the peak, AudioTests): clips that failed it are left out of the hit keys
const RING = ['bullet_flesh/bullet_flesh_06.wav', 'punch_body/punch_body_02.wav', 'punch_body/punch_body_06.wav', 'punch_body/punch_body_07.wav',
  'punch_body/punch_body_08.wav', 'player_hit_cloth/player_hit_cloth_01.wav', 'player_hit_cloth/player_hit_cloth_04.wav'];
add('bullet_flesh', { sets: ['bullet_flesh'], exclude: RING, bus: I, pitch: 0.05, voices: 4, max: 30 });
// the player's hit confirm, only with a gun in hand: a close wet flesh layer, a skull crack, a bone break (no tick)
add('hitmarker', { sets: ['bullet_flesh'], exclude: RING, bus: F, ctx: 'firearm', db: -12, voices: 1 });
add('hitmarker_head', { sets: ['gore_headshot'], bus: F, ctx: 'firearm', db: -10, voices: 1 });
add('hitmarker_kill', { sets: ['bone_break'], bus: F, ctx: 'firearm', db: -10, voices: 1 });

// ---------------------------------------------------------------- melee and punches (AUD7)
add('swing', { sets: ['whoosh_heavy'], bus: F, fixedPitch: true, pitch: 0.05, voices: 2 });
add('swing@fists', { sets: ['whoosh_fist'], bus: F, fixedPitch: true, pitch: 0.06, voices: 2 });
add('swing@blade', { sets: ['whoosh_light'], bus: F, fixedPitch: true, pitch: 0.05, voices: 2 });
add('punch', { sets: ['punch_body', 'punch_face'], exclude: RING, bus: F, pitch: 0.05, voices: 3, layers: [['punch_wet', 0.3, 0.005, -10], ['punch_bone', 0.15, 0.01, -8]] });
add('punch_wet', { sets: ['punch_wet'], bus: G, pitch: 0.05, voices: 2 });
add('punch_bone', { sets: ['punch_bone'], bus: G, pitch: 0.05, voices: 2 });
add('slash', { sets: ['melee_slash_flesh'], bus: F, pitch: 0.05, voices: 3, layers: [['gore_splat', 0.4, 0.01, -8]] });
add('hit_flesh', { sets: ['melee_blunt_flesh'], bus: F, pitch: 0.05, voices: 3, layers: [['punch_wet', 0.3, 0.005, -10]] });
add('hit_flesh@metal', { sets: ['melee_metal_flesh'], bus: F, pitch: 0.05, voices: 3, layers: [['punch_wet', 0.3, 0.005, -10]] });
add('hit_flesh@blade', { sets: ['melee_slash_flesh'], bus: F, pitch: 0.05, voices: 3 });
add('melee_wood', { sets: ['melee_wood'], bus: I, pitch: 0.05, voices: 3, max: 30 });
add('melee_metal', { sets: ['melee_metal'], bus: I, pitch: 0.05, voices: 3, max: 30 });
add('melee_concrete', { sets: ['melee_concrete'], bus: I, pitch: 0.05, voices: 3, max: 30 });
add('bone_break', { sets: ['bone_break'], bus: G, pitch: 0.06, voices: 3, max: 30 });
add('gore_dismember', { sets: ['gore_dismember'], bus: G, pitch: 0.05, voices: 3, max: 40, layers: [['gore_splat', 0.7, 0.03, -4]] });
add('gore_splat', { sets: ['gore_splat'], bus: G, pitch: 0.06, voices: 3, max: 30 });
add('gore_headshot', { sets: ['gore_headshot'], bus: G, pitch: 0.05, voices: 2, max: 30 });

// ---------------------------------------------------------------- zombies (AUD9): common, female, specials
const zv = { bus: ZV, pitch: 0.03, voices: 3, max: 40, min: 2 };
// Rework 3 (AUD006, ninth playtest items 15 and 19): no healthy person's scream or shout in any zombie bank. Each
// voice clip's harmonics-to-noise ratio (Tools/Audio/hnr.js) must stay at or under 2 dB: zombie performances measure
// -6..+1 dB, while the dropped sets measured 3-17 dB (runner screams 7-12, the "zombie screech" men 3.5-7, the brute's
// "ARRGH" shout and dying-man shout, the blind's woman scream, the female dying gasps 5-10). Female bodies speak
// only female banks (ZombieAudio.SexOf); runners have a female bank too.
const HEALTHY = ['zombie_idle/zombie_idle_06.wav', 'zombie_idle/zombie_idle_07.wav', 'zombie_idle/zombie_idle_10.wav', 'zombie_chase/zombie_chase_08.wav',
  'zombie_death/zombie_death_05.wav', 'zombie_f_idle/zombie_f_idle_03.wav'];
const FEMALE_PAIN = ['vx_female_creature/vx_female_creature_01.wav', 'vx_female_creature/vx_female_creature_05.wav'];
for (const c of ['idle', 'alert', 'chase', 'attack', 'pain', 'death']) add('zombie_' + c, { ...zv, sets: ['zombie_' + c], exclude: HEALTHY });
add('zombie_f_idle', { ...zv, sets: ['zombie_f_idle'], exclude: HEALTHY });
add('zombie_f_chase', { ...zv, sets: ['zombie_f_chase', 'vx_female_creature'], note: 'rework 3: + Coll Anderson female creature' });
add('zombie_f_alert', { ...zv, sets: ['vx_female_creature', 'zombie_f_chase'], note: 'rework 3: a female body\'s alert (was the male bank)' });
add('zombie_f_attack', { ...zv, sets: ['zombie_f_attack'] });
add('zombie_f_pain', { ...zv, sets: ['vx_female_creature', 'zombie_f_attack'], note: 'rework 3: was jerry.berumen combat screams (a healthy woman)' });
add('zombie_f_death', { ...zv, sets: ['vx_female_creature', 'zombie_f_idle'], exclude: [...HEALTHY, ...FEMALE_PAIN], note: 'rework 3: was AmeAngelofSin dying gasps (HNR 5-10 dB)' });
add('zombie_hurt', { ...zv, sets: ['zombie_pain'] });
add('zombie_die', { ...zv, sets: ['zombie_death'], exclude: HEALTHY });
add('runner_chase', { ...zv, sets: ['vx_rage', 'vx_roar', 'vx_creature_attack', 'vx_snarl', 'zombie_chase'], exclude: HEALTHY, max: 60, note: 'rework 3: was real screaming men (HNR 2-11 dB)' });
add('runner_alert', { ...zv, sets: ['vx_creature_attack', 'vx_snarl', 'zombie_alert'], max: 60, note: 'rework 3: was male screams (HNR 11-17 dB)' });
add('runner_f_chase', { ...zv, sets: ['vx_female_creature', 'zombie_f_chase'], max: 60, note: 'rework 3: the female runner' });
add('runner_f_alert', { ...zv, sets: ['vx_female_creature', 'zombie_f_attack'], max: 60, note: 'rework 3: the female runner' });
add('brute_idle', { ...zv, sets: ['vx_groan', 'vx_grunt'], max: 70, note: 'rework 3: was Kodack growls (HNR 1.6-8.4 dB)' });
add('brute_alert', { ...zv, sets: ['brute_alert'], max: 70 });
add('brute_attack', { ...zv, sets: ['vx_roar', 'vx_rage', 'vx_grunt'], max: 70, note: 'rework 3: was an angry man\'s "ARRGH"' });
add('brute_death', { ...zv, sets: ['vx_paindeath', 'vx_creature_pain'], max: 70, note: 'rework 3: was a dying man\'s shout' });
for (const c of ['idle', 'alert', 'attack', 'death']) add('hound_' + c, { ...zv, sets: ['hound_' + c] });
add('blind_idle', { ...zv, sets: ['blind_idle'] });
add('blind_alert', { ...zv, sets: ['vx_hiss', 'vx_snarl'], note: 'rework 3: was a woman screaming (a skinless, sexless body)' });
add('zombie_screech', { ...zv, sets: ['vx_rage', 'vx_roar', 'vx_paindeath'], max: 120, voices: 2, note: 'rework 3: was three men screaming at full voice' });
add('horde_far', { ...zv, sets: ['horde_far'], max: 200, voices: 2 });
add('horde', { sets: ['horde_far'], bus: ZV, voices: 2, max: 200, pitch: 0.02, layers: [['stinger_horde', 1, 0, 0]] });
add('zombie_step', { sets: ['zombie_step'], bus: ZF, pitch: 0.06, voices: 6, max: 15 });
add('zombie_step_heavy', { sets: ['zombie_bodyfall'], bus: ZF, pitch: 0.04, voices: 2, max: 60, db: -4, note: 'a brute or giant stamp: a body-fall thump' });
add('body_fall', { sets: ['zombie_bodyfall'], bus: ZF, pitch: 0.05, voices: 4, max: 35 });
add('door', { sets: ['zombie_bang_door'], bus: ZF, pitch: 0.05, voices: 2, max: 25 });
// zombie interactions (zombies stream request, 2026-12-01): thumps are 25 m AI noises, so audible to 25 m (X28)
const thump = { bus: ZF, pitch: 0.05, voices: 3, max: 25, min: 2 };
add('zombie_thump_door', { ...thump, sets: ['zombie_bang_door'] });
add('zombie_thump_window', { ...thump, sets: ['zombie_thump_window'] });
add('zombie_thump_planks', { ...thump, sets: ['zombie_thump_planks'] });
add('zombie_thump_metal', { ...thump, sets: ['zombie_thump_metal'] });
add('zombie_thump_chainlink', { ...thump, sets: ['zombie_thump_chainlink'] });
add('zombie_break_door', { ...thump, sets: ['zombie_break_door'], max: 40, voices: 2 });
add('zombie_break_window', { ...thump, sets: ['car_glass_break'], max: 40, voices: 2, note: 'window panes smashed (the car window set)' });
add('zombie_break_planks', { ...thump, sets: ['zombie_break_planks'], max: 40, voices: 2 });
add('zombie_break_plank', { ...thump, sets: ['zombie_break_plank'], max: 30, voices: 2 });
add('zombie_grab', { sets: ['player_hit_cloth'], exclude: RING, bus: H, pitch: 0.05, voices: 2 });
add('zombie_bite', { sets: ['zombie_bite'], exclude: ['zombie_bite/zombie_bite_02.wav', 'zombie_bite/zombie_bite_05.wav'], bus: H, pitch: 0.04, voices: 2, duck: [-4, 0.5], layers: [['player_pain_heavy', 1, 0.05, 0]] });
add('player_shove', { sets: ['punch_body'], exclude: RING, bus: F, pitch: 0.05, voices: 2, db: -4, layers: [['zombie_grab', 1, 0, -6]], note: 'a two-handed shove: a body impact under a cloth grab' });
add('player_dragdown', { sets: ['zombie_bodyfall'], bus: H, pitch: 0.03, voices: 1, layers: [['player_pain_heavy', 1, 0.05, 0], ['gore_splat', 1, 0.3, -6]], note: 'pulled down by the horde: a fall, a cry, a wet tear' });
add('zombie_vault', { sets: ['zombie_vault'], bus: ZF, pitch: 0.05, voices: 2, max: 20 });
add('zombie_trip', { sets: ['zombie_bodyfall'], bus: ZF, pitch: 0.05, voices: 2, max: 25 });
add('zhit_attack', { sets: ['player_hit_cloth'], exclude: RING, bus: H, pitch: 0.05, voices: 2, note: 'the claw: cloth grabbed or torn, at the player (2 takes pass the bell test)' });

// ---------------------------------------------------------------- the player (AUD6)
add('hurt', { sets: ['player_hit_body'], bus: H, pitch: 0.03, voices: 2, duck: [-4, 0.12], layers: [['player_pain', 0.6, 0.06, 0]] });
add('player_pain', { sets: ['player_pain'], bus: PV, pitch: 0.02, voices: 1 });
add('player_pain_heavy', { sets: ['player_pain_heavy'], bus: PV, pitch: 0.02, voices: 1 });
add('player_die', { sets: ['player_death'], bus: PV, pitch: 0.02, voices: 1 });
add('player_breath', { sets: ['player_breath_tired'], bus: PV, pitch: 0.02, voices: 1 });
add('heartbeat_slow', { sets: ['heartbeat_slow'], bus: H, loop: true });
add('heartbeat_fast', { sets: ['heartbeat_fast'], bus: H, loop: true });
// rework 3 (AUD005): asphalt, tiles and mud get their own banks; concrete loses the AMBIOSIS takes that rang
// 120-170 ms (x20.js) and gains outdoor paving
const STEP_RING = ['step_concrete/step_concrete_01.wav', 'step_concrete/step_concrete_02.wav', 'step_concrete/step_concrete_03.wav', 'step_concrete/step_concrete_04.wav', 'step_concrete/step_concrete_05.wav'];
for (const s of ['grass', 'dirt', 'gravel', 'wood', 'metal', 'water', 'carpet', 'asphalt', 'tile', 'mud']) add('step_' + s, { sets: ['step_' + s], bus: F, pitch: 0.05, voices: 2 });
add('step_concrete', { sets: ['step_pavement', 'step_concrete'], exclude: STEP_RING, bus: F, pitch: 0.05, voices: 2 });
add('step', { sets: ['step_pavement', 'step_concrete'], exclude: STEP_RING, bus: F, pitch: 0.05, voices: 2 });
add('step1', { sets: ['step_land'], bus: F, pitch: 0.03, voices: 1 });

// ---------------------------------------------------------------- items, containers, crafting, UI (AUD15)
add('pickup', { sets: ['pickup'], bus: F, pitch: 0.05, voices: 2 });
add('eat', { sets: ['eat'], bus: F, pitch: 0.04, voices: 1 });
add('drink', { sets: ['drink'], bus: F, pitch: 0.04, voices: 1 });
add('bandage', { sets: ['bandage'], bus: F, pitch: 0.04, voices: 1 });
add('pills', { sets: ['pills'], bus: F, pitch: 0.04, voices: 1 });
add('search', { sets: ['search'], bus: F, pitch: 0.04, voices: 1 });
add('flashlight', { sets: ['flashlight_click'], bus: F, pitch: 0.04, voices: 1 });
add('open_cabinet', { sets: ['cabinet_open'], bus: F, pitch: 0.04, voices: 1 });
add('close_cabinet', { sets: ['cabinet_close'], bus: F, pitch: 0.04, voices: 1 });
add('open_fridge', { sets: ['fridge_open'], bus: F, pitch: 0.03, voices: 1 });
add('close_fridge', { sets: ['fridge_close'], bus: F, pitch: 0.03, voices: 1 });
add('open_metal', { sets: ['locker_open'], bus: F, pitch: 0.04, voices: 1 });
add('close_metal', { sets: ['locker_close'], bus: F, pitch: 0.04, voices: 1 });
add('door_open', { sets: ['door_open'], bus: F, pitch: 0.03, voices: 1, max: 25 });
add('door_close', { sets: ['door_close'], bus: F, pitch: 0.03, voices: 1, max: 25 });
add('craft_hands', { sets: ['craft_hands'], bus: F, pitch: 0.04, voices: 1 });
add('craft_bench', { sets: ['craft_bench'], bus: F, pitch: 0.04, voices: 1 });
add('craft_done', { sets: ['craft_done'], bus: F, pitch: 0.03, voices: 1 });
add('craft_open', { sets: ['cabinet_open'], bus: F, pitch: 0.04, voices: 1 });
add('place_heavy', { sets: ['place_heavy'], bus: F, pitch: 0.04, voices: 1, max: 25 });
add('inventory_open', { sets: ['inventory_open'], bus: U, pitch: 0.03, voices: 1 });
add('ui', { sets: ['ui_click'], bus: U, pitch: 0.03, voices: 2 });
add('ui_click', { sets: ['ui_click'], bus: U, pitch: 0.03, voices: 2 });
add('ui_hover', { sets: ['ui_hover'], bus: U, pitch: 0.03, voices: 2 });
add('ui_error', { sets: ['ui_error'], bus: U, pitch: 0.03, voices: 1 });

// ---------------------------------------------------------------- vehicles (AUD8, AUD10)
const loop = { bus: V, loop: true, min: 4, max: 90 };
// petrol straight six ("e39"): one rung per measured rpm, preferring the E46 (Sonniss) and the 530i interior drive
add('e39_idle', { ...loop, files: ['e39_idle/e39_idle_04.wav'] });
add('e39_on_1400', { ...loop, files: ['e39_on_1500/e39_on_1500_01.wav'] });
add('e39_on_2400', { ...loop, files: ['e39_on_2000/e39_on_2000_01.wav'] });
add('e39_on_3700', { ...loop, files: ['e39_on_3500/e39_on_3500_01.wav'], note: 'a BMW M3 recorded outside: the top recorded rung; above ~4,700 rpm it is pitched beyond 4 semitones' });
add('e39_off_1500', { ...loop, files: ['e39_off_1500/e39_off_1500_01.wav'] });
add('e39_off_2000', { ...loop, files: ['e39_off_2000/e39_off_2000_01.wav'] });
add('e39_off_2400', { ...loop, files: ['e39_off_2500/e39_off_2500_01.wav'] });
add('e39_off_3000', { ...loop, files: ['e39_off_3000/e39_off_3000_01.wav'] });
add('e39_start', { sets: ['e39_start'], files: ['e39_start/e39_start_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('e39_stop', { sets: ['e39_stop'], files: ['e39_stop/e39_stop_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
// diesel four ("w212")
add('w212_idle', { ...loop, files: ['w212_idle/w212_idle_01.wav'] });
add('w212_on_1400', { ...loop, files: ['w212_on_1500/w212_on_1500_01.wav'] });
add('w212_on_2500', { ...loop, files: ['w212_on_2500/w212_on_2500_01.wav'] });
add('w212_off_2400', { ...loop, files: ['w212_off_2500/w212_off_2500_01.wav'] });
add('w212_start', { files: ['w212_start/w212_start_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('w212_stop', { files: ['w212_stop/w212_stop_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('car_start', { files: ['e39_start/e39_start_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('car_start_diesel', { files: ['w212_start/w212_start_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('car_off', { files: ['e39_stop/e39_stop_01.wav'], bus: V, pitch: 0, voices: 1, min: 4, max: 70 });
add('starter_crank', { sets: ['starter_crank'], bus: V, voices: 1, min: 4, max: 60 });
add('car_gear', { sets: ['gear_shift'], bus: V, pitch: 0.04, voices: 1 });
add('car_grind', { sets: ['gear_shift'], bus: V, pitch: 0.04, voices: 1, db: 2, note: 'no gearbox-grind recording: a hard gear shift stands in' });
for (const s of ['tyre_skid_asphalt', 'tyre_skid_gravel', 'tyre_roll_asphalt', 'tyre_roll_gravel', 'wind_car']) add(s, { ...loop, sets: [s] });
add('suspension_bump', { sets: ['suspension_bump'], bus: V, pitch: 0.05, voices: 2, max: 30 });
for (const s of ['car_impact_light', 'car_impact_medium', 'car_impact_heavy']) add(s, { sets: [s], bus: V, pitch: 0.04, voices: 2, max: 90 });
add('car_body_thump', { sets: ['car_impact_light'], bus: V, pitch: 0.05, voices: 2, max: 40, db: -4, note: 'zombie fists on the bodywork: light body knocks' });
// aliases other streams' code used before the merge (the lead mapped them by hand in the checkpoint merge)
add('car_crash', { sets: ['car_impact_medium', 'car_impact_heavy'], bus: V, pitch: 0.04, voices: 2, max: 90 });
add('glass_break', { sets: ['car_glass_break'], bus: V, pitch: 0.04, voices: 2, max: 60 });
add('car_hit_body', { sets: ['car_hit_body'], bus: V, pitch: 0.05, voices: 2, max: 45 });
add('car_scrape', { ...loop, sets: ['car_scrape'] });
add('car_glass_break', { sets: ['car_glass_break'], bus: V, pitch: 0.04, voices: 1, max: 60 });
add('car_horn_bmw', { sets: ['car_horn_bmw'], bus: V, pitch: 0, voices: 1, max: 120 });
add('car_horn_merc', { sets: ['car_horn_merc'], bus: V, pitch: 0, voices: 1, max: 120 });
add('car_horn', { sets: ['car_horn_bmw'], bus: V, pitch: 0, voices: 1, max: 120 });
add('car_alarm', { ...loop, sets: ['car_alarm'], min: 4, max: 150 });
add('car_door_open', { sets: ['car_door_open'], bus: V, pitch: 0.03, voices: 1, max: 30 });
add('car_door', { sets: ['car_door_close'], bus: V, pitch: 0.03, voices: 1, max: 30 });
add('car_key', { sets: ['car_key'], bus: V, pitch: 0.03, voices: 1, max: 12 });
add('car_handbrake', { sets: ['car_handbrake'], bus: V, pitch: 0.03, voices: 1, max: 12 });
add('crescendo_klaxon', { sets: ['crescendo_klaxon'], bus: S, pitch: 0, voices: 2, min: 10, max: 260, fixedPitch: true });
add('crescendo_motor', { sets: ['crescendo_motor'], bus: S, pitch: 0.02, voices: 2, min: 4, max: 60, fixedPitch: true });
add('pump_engine', { ...loop, sets: ['pump_engine'], bus: S, max: 120 });
add('siren_air_raid', { sets: ['siren_air_raid'], bus: S, voices: 1, min: 20, max: 450 });

// ---------------------------------------------------------------- ambience and music (AUD13, AUD14)
for (const s of ['bed_morriston_rain', 'bed_morriston_wind', 'bed_funfair_sea', 'bed_bog_marsh', 'bed_city_fire', 'bed_city_wind', 'bed_village_river', 'bed_night', 'bed_indoor'])
  add(s, { sets: [s], bus: B, loop: true, stream: true });
add('amb_wind', { sets: ['bed_morriston_wind'], bus: B, loop: true, stream: true });
add('amb_night', { sets: ['bed_night'], bus: B, loop: true, stream: true });
for (const s of ['spot_gull', 'spot_crow', 'spot_dog_far', 'spot_reedbird', 'spot_heron', 'spot_siren_far', 'spot_glass_fall', 'spot_metal_creak', 'spot_owl', 'spot_sheep', 'spot_chains', 'spot_flag', 'spot_thunder'])
  add(s, { sets: [s], bus: S, pitch: 0.04, voices: 2, min: 10, max: 160 });
add('amb_distant', { sets: ['spot_glass_fall', 'spot_metal_creak', 'spot_dog_far'], bus: S, pitch: 0.04, voices: 2, min: 10, max: 140 });
add('chapel_bell_toll', { sets: ['chapel_bell_toll'], bus: S, pitch: 0.01, voices: 2, min: 8, max: 600 });
for (const s of ['stinger_horde', 'stinger_crescendo', 'stinger_night', 'stinger_dawn']) add(s, { sets: [s], bus: M, pitch: 0, voices: 1, stream: true });
add('horde_drums_loop', { sets: ['horde_drums_loop'], bus: M, loop: true, stream: true });
add('music_menu', { legacy: 'Assets/_Project/Audio/centurion_menu/biohazardsopening_0.ogg', bus: M, loop: true, stream: true,
  legacyInfo: { subject: 'Orchestral title music "Biohazards Opening"', source: 'https://opengameart.org/', author: 'Centurion_of_war', licence: 'CC0 1.0' },
  note: 'kept from before rework 2 (title screen only); not reviewed for realism' });

module.exports = k;
