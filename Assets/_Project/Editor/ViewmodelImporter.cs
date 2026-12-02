using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools
{
    /// <summary>
    /// First-person arms and guns from Cransh's animated FPS packages (ART001, WPN003; fifth playtest: "realistic
    /// hands, realistic gun models"). Sources in SourceAssets/Sketchfab (CC BY 4.0, credits in CREDITS.md): the
    /// authors' original FBX (Sketchfab's converted GLB is broken) and their textures, packed for URP Lit by
    /// Tools/Blender/pbr_pack.py into each package's packed/ folder.
    ///
    /// For each gun it builds Prefabs/Weapons/VM_id.prefab:
    ///   VM_id                 WeaponModel (anchors, placement) + RiggedViewModel (clip control)
    ///     Rig                 the FBX, Generic Animator, turned so the barrel points +Z and moved so its camera
    ///                         bone sits on the root (the game camera)
    ///     Sight               rigid point on the front sight (aiming must not chase the animation)
    ///   on the gun's body bone: Muzzle, MuzzleMount, SightMount, Attachments (they follow the animation)
    /// and sets WeaponDefinition.viewModelPrefab. modelPrefab (pickups, icons) is left alone.
    /// </summary>
    public static partial class ViewmodelImporter
    {
        const string Src = "SourceAssets/Sketchfab";
        const string ArtDir = "Assets/_Project/Art/Viewmodels";
        const string CtrlDir = "Assets/_Project/Generated/Animation";
        const string MatDir = "Assets/_Project/Generated/Materials/Viewmodels";

        class Mat { public string baseMap, normal, mask, ao; public bool specular, lift; }

        class Pack
        {
            public string id, folder, fbx, bodyBone, armsMaterial;
            public string slideBone;                       // slide, bolt carrier or pump: its travel is the bore
            public Vector3 hip;                            // the hip hold moved in view space (right, up, ahead), metres
            public float idleSpeed = 1f;                   // pace of idle, walk and run
            // a revolver's swing-out: the parts on the crane (cylinder, extractor star, crane arm, ejector rod), the
            // crane arm (its foot is the pivot) and the parts that turn a chamber per shot
            public string[] craneParts, spinParts;
            public string craneArm;
            // clips cut from one take, role -> (first, last) frame as Blender numbers them (from 1)
            public string segmentTake;
            public Dictionary<string, Vector2Int> segments;
            public Dictionary<string, string> clips;       // role -> take name suffix
            public Dictionary<string, Mat> mats;           // FBX material name -> maps (paths inside the folder)
            // The grip-pose rule (WPN003; seventh playtest: "the right hand looks odd, it holds the hand too upright"):
            // the back of the right hand follows the grip's rake (its knuckle line, index to little finger, at these
            // degrees to the bore), the wrist bends no more than wristMax, and the forearm enters from the lower right.
            // Measured on the idle pose; a breach is a build error and the viewmodel test fails. The holds are made in
            // Blender by Tools/Blender/fp_hold.py (configs in Tools/Blender/fp_hold), the source of these FBX files.
            public Vector2 rake = new Vector2(108f, 122f);
            public float wristMax = 10f;
            public bool handInView = true;                 // false: the right hand is never seen (the AK's sits behind the eye)
            // Rework 2 (WPN006; eighth playtest: "the Deagle is held crooked, the grip looks bad, aimed my hand covers half
            // the gun"; "aimed, the machine pistol's front sight doesn't show and the rear one covers the screen"):
            // the shoulders stay on the body (RiggedViewModel.bodyArms) and the gun is placed, not the arm stretched out:
            public bool bodyArms;
            public Vector3 hipGrip;                        // the right wrist at the hip, view space (right, up, ahead; 0: the package's hold)
            public Vector2 hipTurn;                        // the bore at the hip: yaw (+ right) and pitch (+ up), degrees; never canted
            public float adsRear;                          // aimed: the eye to the rear sight, metres (0: the old formula)
            public float adsWrist;                         // aimed: the eye to the right wrist along the sight line, metres (overrides adsRear)
            public float frontReach = 0.22f;               // the front sight is the top of this share of the gun from the muzzle
            public bool aimSights;                         // aim along the sight line, rear notch or aperture to the front post
            public float adsPush;                          // aimed: the gun this much further from the eye (metres)
            public float aimHandsDown = -1f;               // aimed: both hands this far down the grip (metres; -1: the handguns' default)
            // (low, so the forearms rise steeply into view from below and leave it quickly; a little ahead of the eye, as the
            // rig's 50 cm arms are short for a body, so the aimed hands reach 40 cm out)
            public Vector3 shoulderR = new Vector3(0.16f, -0.34f, 0.04f), shoulderL = new Vector3(-0.16f, -0.34f, 0.04f);
            // Rework 3 (WPN011): at the hip, the support shoulder moved (x out to its side, y up, z ahead, metres in the
            // view's space) while the support hand holds its grip (RiggedViewModel.hipSupportShoulder; zero: the clip's)
            public Vector3 hipSupportShoulder;
        }

        static Mat ArmMat(string color, string normal, string packed, string ao = null) => new Mat { baseMap = color, normal = normal, mask = packed, ao = ao, lift = true };

        // The gloves and sleeves (one texture, shared by every gun, melee weapon and the fists) read as dark lumps: albedo
        // median sRGB 49 with 10% of texels under the style contract's floor of 40, smoothness 0.37 (the melee stream's
        // review, rework 2). Lifted at import: a gamma of 0.70 on the sRGB colour (median to about 80, the contract's dark
        // leather; a texel of 40 goes to 69, 150 to 176) and a little leather sheen (smoothness x1.25, capped at 0.6).
        const float LiftGamma = 0.70f, SheenGain = 1.25f, SheenCap = 0.6f;

        static Texture2D Lifted(Texture2D src, bool colour)
        {
            if (!src) return null;
            string from = AssetDatabase.GetAssetPath(src);
            string to = $"Assets/_Project/Generated/Textures/Viewmodels/{Path.GetFileNameWithoutExtension(from)}_{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(from)))}_lift.png";
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(to).Replace('\\', '/'));
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, !colour);
            t.LoadImage(File.ReadAllBytes(from));                // the file's own bytes: sRGB values for colour, linear for the mask
            var px = t.GetPixels32();
            var lut = new byte[256];
            for (int i = 0; i < 256; i++) lut[i] = (byte)Mathf.RoundToInt(255f * Mathf.Pow(i / 255f, LiftGamma));
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (colour) { c.r = lut[c.r]; c.g = lut[c.g]; c.b = lut[c.b]; }
                else c.a = (byte)Mathf.Max(c.a, Mathf.Min(c.a * SheenGain, SheenCap * 255f));
                px[i] = c;
            }
            t.SetPixels32(px);
            File.WriteAllBytes(to, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(to);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = colour;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        // The handguns' hold (rework 2, WPN006): the right wrist low on the right, 27 cm out, the gun turned 6 degrees in
        // (its left flank shows, the muzzle on the crosshair) and 3 up, never canted; aimed, the wrist 30 cm out on the
        // sight line, the hands under the sights. Shared by the pistol, the revolver and the Desert Eagle (the same hands
        // and clips). In the viewmodel lens's space (WeaponHandler: the guns are drawn as if by their own camera, 50
        // degrees at the hip and 46 aimed, whatever the world's field of view; master plan X1).
        // (Aimed by the wrist, not by the plan's rear-sight eye relief of 0.28-0.38 m: on these rigs the rear sight sits
        // 11-20 cm ahead of the wrist, so that eye relief would bring the revolver's wrist to 10-13 cm from the eye,
        // inside the lens keep-out sphere of GUN2. The rear sights end up 0.41-0.50 m out.)
        // (rework 3, ninth playtest: "the pistol's iron sight is still crooked"): turned 6 degrees in and 3 up, the gun met
        // the crosshair 95 cm out and its muzzle tipped up, so its sight line ran up across the view at a slant. Now level
        // and 5 degrees in, a little lower and further out: the gun's left flank and the support hand's thumb along the
        // frame show, and the hands sit lower in the view. (2 degrees in and nearer the middle, rw3c, showed the backs of
        // both fists from behind, a lump under the gun.)
        // (rework 3b, tenth playtest: "the pistol grips are still unnatural", one big glove over the revolver at the hip)
        // A low-right hip carry with the muzzle on the crosshair, per gun: the wrist 13-15 cm right, 21-23 cm down, 34 cm
        // out; the bore 11-14 degrees in and 18 up, so its line runs into the view's centre (a wrist 21 cm under the eye
        // points 18 degrees up at the crosshair about 65 cm out). Chosen by a search in Blender over 243 poses per gun
        // (Tools/Blender/vm_frame_search.py, on the slimmer GUN12 gloves: the gloves' share of the gun's own pixels, the
        // whole slide, frame and trigger guard on screen, the gun's middle in the lower right quarter, the bore's line
        // within 5 px of the crosshair at 1920): with the package's oversized hands the gloves covered 31% of the .50,
        // 37% of the revolver and 43% of the pistol (55-61% at the rework 3 hold), the slide and frame showing from above
        // and the left.
        // (GUN12 at real size: Tools/Blender/fp_handscale.py scales the hands 0.8 about the palm, so the hand bone's head,
        // the "wrist" placed here, sits 1.4 cm further along the hand; 1.5 cm further out keeps the gun where it was, the
        // .50 3 cm to keep its muzzle on screen. Searched again on the real-size hands: the gloves cover 25% of the .50,
        // 30% of the revolver and 33% of the pistol in Blender)
        static readonly Vector3 PistolHip = new Vector3(0.13f, -0.21f, 0.355f), DeagleHip = new Vector3(0.13f, -0.23f, 0.37f), RevolverHip = new Vector3(0.15f, -0.21f, 0.355f);
        // (the .50 and the revolver 2.5 and 3 degrees further in than the search's: in the game their bores crossed the
        // middle row 34 and 44 px right of the crosshair; the importer rolls both onto their bones' upright, 1.7 and 3.6
        // degrees about the bore, which the Blender search doesn't)
        static readonly Vector2 PistolTurn = new Vector2(-14f, 18f), DeagleTurn = new Vector2(-13.5f, 18f), RevolverTurn = new Vector2(-17f, 18f);
        // (0.30 until round 2: the two-handed grip seen from 30 cm filled the lower middle under the sights, 28% of the
        // width, "when I aim, my hand covers half the gun"; at 36 cm it is a sixth smaller and the forearms drop away)
        // (rework 3: 0.33, from 0.36: with the support hand beside the grip instead of a cupped lump under it, the gun can
        // come a little nearer; the rear sights were 1.7-3.4% of the screen's width at 0.47-0.56 m)
        // (rework 3b, tenth playtest: "one big glove covers the revolver", the lead's review: the aimed picture must change
        // visibly) 0.36: the slimmer GUN12 gloves barely change the aimed picture (from behind a glove's width is its
        // knuckle span, not its fingers' thickness: the arms read 6.9-7.7% of the screen before and after). At 0.40 the
        // arms still read 6.9-7.6% (the hands smaller, more sleeve in view: the rig's arms reach about 0.43 m) while the
        // gun shrank a quarter, so 0.36, the lead's minimum, with the hands at real size (GUN12: fp_handscale.py, 0.8
        // about the palm; the wrist-to-knuckle length 12.2 cm, the knuckle span 7.7). Written 0.375: the scaled hand's
        // wrist sits 1.4 cm further along the hand, and the gun stays where 0.36 put it.
        const float HandgunWrist = 0.375f;
        // aimed, both hands slide down the grip (RiggedViewModel.HandsDown): from behind the gun a high grip put the backs
        // of the hands right under the slide and hid the frame (round 2, the lead's target: the slide fully visible; 2.5 cm
        // until rework 3, 3.5 until rework 3b)
        // (rework 3b) per gun now, as far as each hand's little finger still wraps the grip: no more than 1 cm under the
        // grip's base or the magazine's floor plate (the lead's check; Tools/Blender/vm_grip_hang.py on the hold, the
        // slide adding about its own length). At real size the hands are smaller than the grips' 3.5 cm was tuned for:
        // 3.5 cm took the revolver's fingers 5-9 cm under its butt and 5.5 cm (which showed the least glove, 4.3% of the
        // aimed screen) took the hands off the grip altogether. The pistol's long grip takes 1.8 cm, the .50's 0.8, the
        // revolver's short one none (4 cm under its trigger guard: the firing hand's little finger already hangs 1.7 cm
        // under its butt; raising that hand 1.2 cm bent the wrist past X10's 10 degrees). The default is the pistol's.
        const float HandgunHandsDown = 0.018f;

        static readonly Pack[] Packs =
        {
            new Pack
            {
                // (rework 3b, GUN12, one arm set everywhere) the package's file with the slimmer gloves (Tools/Blender/fp_slim.py;
                // its camera takes dropped); FpsAnims.fbx stays the package's own
                id = "ak47", folder = "ccransh_AK74m_fbx", fbx = "source/FpsAnims_slim.fbx", bodyBone = "PBody", slideBone = "Rif", armsMaterial = "arms",
                // the firing hand sits 11 cm behind the eye at the hip and aimed: never on screen, so the package's hold stays
                handInView = false,
                // aimed along its sights, rear notch to front post, like the handguns (rework 2 integration): aimed along the
                // bore with the post's tip on the view axis, the eye sat low and the rear leaf hid the post; it only looked
                // right while the post was mistaken for its protective ears, 5 mm higher
                aimSights = true,
                // (rework 3: aimed 7 cm further out, the rear leaf at 31 cm, the receiver cover behind it filled less of the
                // view, but the firing arm, whose hand sits behind the eye, then ended 4.6 cm short of its glove (lens
                // test, wpn-final9; 1.5 cm at the package's distance). Left at the package's distance until the rifle
                // gets its own arms at real size, master plan GUN17)
                clips = new Dictionary<string, string> { { "Idle", "AK_Idle" }, { "Walk", "AK_Walk" }, { "Run", "AK_Run" }, { "Fire", "AK_Shot" },
                                                         { "Reload", "AK_Reload" }, { "ReloadEmpty", "AK_Reload_full" }, { "Draw", "AK_Draw" } },
                mats = new Dictionary<string, Mat>
                {
                    { "ak74m", new Mat { baseMap = "textures/ak74m_AlbedoTransparency.png", normal = "textures/ak74m_Normal.png", mask = "packed/ak74m_MetalSmooth.png", ao = "textures/ak74m_AO.png" } },
                    { "arms", ArmMat("textures/armColor.png", "textures/armNormal.png", "packed/arm_MetalSmooth.png") },
                },
            },
            new Pack
            {
                // re-held (Tools/Blender/fp_hold/pistol.json): the package's hand stood square to the bore 22 cm from the
                // eye with the wrist cocked 43 degrees, an upright fist under the gun (seventh playtest). Now the hand
                // follows the grip's rake, the arm reaches out with a straight wrist and enters from the lower right.
                id = "glock", folder = "ccransh_Pistol_fbx", fbx = "source/Armpist_hold.fbx", bodyBone = "PBody", slideBone = "Rif", armsMaterial = "arms",
                bodyArms = true, hipGrip = PistolHip, hipTurn = PistolTurn, adsWrist = HandgunWrist,
                clips = new Dictionary<string, string> { { "Idle", "FPS_Pistol_Idle" }, { "Walk", "FPS_Pistol_Walk" }, { "Fire", "FPS_Pistol_Fire" },
                                                         { "Reload", "FPS_Pistol_Reload_easy" }, { "ReloadEmpty", "FPS_Pistol_Reload_full" } },
                mats = new Dictionary<string, Mat>
                {
                    { "Material", new Mat { baseMap = "textures/for_texturing_None.001_Diffuse.png", normal = "textures/for_texturing_None.001_Normal.png", mask = "packed/pistol_SpecGloss.png", specular = true } },
                    { "arms", ArmMat("textures/armColor.png", "textures/armNormal.png", "packed/arm_MetalSmooth.png", "textures/armAO.png") },
                },
            },
            // the revolver and the Desert Eagle in the pistol rig's hands (Tools/Blender/vm_assemble.py), on its clips
            new Pack
            {
                id = "revolver", folder = "vm_revolver", fbx = "source/ArmRevolver_hold.fbx", bodyBone = "PBody", slideBone = "Rif", armsMaterial = "arms",
                // (rework 3b, the lead's review of the PLAYER BUILD's full-size capture, 00:35) aimed 2.5 cm down the grip: on the
                // grip the two forearms rose to the sight line and filled the lower middle of the screen, a bigger arm mass than
                // the owner's frame; the picture wins over a little finger nobody sees from the eye (it hangs about 4 cm under
                // the butt). Before that, 4 mm (rework 3b integration): with none, the full suite in the main checkout read the
                // hands 1.4% of the height under the rear sight (want 1.5) and over 9% of the frame (limit 8), at the edge
                // of both; 4 mm gives about 1.3% of the height of margin. The support little finger stays 0.9 cm under
                // the butt (limit 1); the firing one goes from 1.7 to 2.1 cm (already over, open on WPN010)
                bodyArms = true, hipGrip = RevolverHip, hipTurn = RevolverTurn, adsWrist = HandgunWrist, aimHandsDown = 0.025f,
                // the pistol rig's reload takes a magazine out of the grip; the revolver swings its cylinder out instead
                // (procedural, WeaponHandler.ReloadPose): "it reloads with the pistol's animation" (sixth playtest)
                // rounds_low: the cartridges in the chambers (Tools/Blender/vm_rounds.py), turning with the cylinder
                craneParts = new[] { "wheel_low", "wheel_pan_low", "wheel_rot_low", "handle_low", "rounds_low" }, spinParts = new[] { "wheel_low", "wheel_pan_low", "rounds_low" }, craneArm = "wheel_rot_low",
                clips = new Dictionary<string, string> { { "Idle", "FPS_Pistol_Idle" }, { "Walk", "FPS_Pistol_Walk" }, { "Fire", "FPS_Pistol_Fire" },
                                                         { "Reload", "FPS_Pistol_Reload_easy" }, { "ReloadEmpty", "FPS_Pistol_Reload_full" } },
                mats = new Dictionary<string, Mat>
                {
                    { "M_WP_Revolver", new Mat { baseMap = "textures/M_WP_Revolver_Image_0.png", normal = "textures/M_WP_Revolver_Image_3.png", mask = "packed/revolver_MetalSmooth.png" } },
                    { "Cartridge", new Mat { baseMap = "textures/Cartridge_Base.png", mask = "packed/Cartridge_MetalSmooth.png" } },
                    { "arms", ArmMat("textures/armColor.png", "textures/armNormal.png", "packed/arm_MetalSmooth.png", "textures/armAO.png") },
                },
            },
            new Pack
            {
                id = "deagle", folder = "vm_deagle", fbx = "source/ArmDeagle_hold.fbx", bodyBone = "PBody", slideBone = "Rif", armsMaterial = "arms",
                bodyArms = true, hipGrip = DeagleHip, hipTurn = DeagleTurn, adsWrist = HandgunWrist, aimHandsDown = 0.018f,   // 0.8 cm until the player-build review: as the revolver, the arms to the sights
                clips = new Dictionary<string, string> { { "Idle", "FPS_Pistol_Idle" }, { "Walk", "FPS_Pistol_Walk" }, { "Fire", "FPS_Pistol_Fire" },
                                                         { "Reload", "FPS_Pistol_Reload_easy" }, { "ReloadEmpty", "FPS_Pistol_Reload_full" } },
                mats = new Dictionary<string, Mat>
                {
                    { "MainBody", new Mat { baseMap = "textures/MainBody_Image_3.png", normal = "textures/MainBody_Image_5.png", mask = "packed/MainBody_MetalSmooth.png" } },
                    { "Slide", new Mat { baseMap = "textures/Slide_Image_0.png", normal = "textures/Slide_Image_2.png", mask = "packed/Slide_MetalSmooth.png" } },
                    { "Magazine", new Mat { baseMap = "textures/Magazine_Image_6.png", normal = "textures/Magazine_Image_8.png", mask = "packed/Magazine_MetalSmooth.png" } },
                    { "Bullet", new Mat { baseMap = "textures/Bullet_Image_9.png", normal = "textures/Bullet_Image_11.png", mask = "packed/Bullet_MetalSmooth.png" } },
                    { "arms", ArmMat("textures/armColor.png", "textures/armNormal.png", "packed/arm_MetalSmooth.png", "textures/armAO.png") },
                },
            },
            new Pack
            {
                // re-held like the pistol (Tools/Blender/fp_hold/smg.json): its hand also stood square to the bore (89
                // degrees), now on the grip's rake. The grip sits 14 cm from the eye, too close for the rig's short arm
                // to straighten the wrist (23 degrees, from 19); the wrist itself is below the screen, so the limit is 25
                id = "uzi", folder = "ccransh_SMG_fbx", fbx = "source/PistolArm_hold.fbx", bodyBone = "PBody", slideBone = "Rif", armsMaterial = "arms",
                wristMax = 25f,
                // aimed along its sights at a set eye relief (eighth playtest: "the front sight doesn't show and the rear
                // one covers the whole screen": it was aimed along the bore, 5 degrees under its sight line, with the
                // rear sight a few centimetres from the eye). Its front post stands 19 cm behind the muzzle, behind the
                // rail handguard; no stock, so it is held out like a pistol (research: 0.28-0.34 m to the rear sight)
                aimSights = true, adsRear = 0.30f, frontReach = 0.45f, bodyArms = true,
                // aimed by its real post (2.5 mm under its protective ears), the eye sits lower and the support hand on the
                // handguard came up to 1.1% of the height under the rear sight's top: both hands 1.2 cm down when aimed
                aimHandsDown = 0.012f,
                clips = new Dictionary<string, string> { { "Idle", "KDW_DPose_Idle" }, { "Walk", "KDW_Walk" }, { "Run", "KDW_Run" }, { "Fire", "KDW_Shot" },
                                                         { "Reload", "KDW_Reload_fast" }, { "ReloadEmpty", "KDW_Reload_full" }, { "Draw", "KDW_Draw" } },
                mats = new Dictionary<string, Mat>
                {
                    { "Material_457", new Mat { baseMap = "textures/SST30_Worn_ODGreen_Base.png", normal = "textures/SST30_Worn_ODGreen_Normal.png", mask = "packed/SST30_MetalSmooth.png" } },
                    { "Material_458", new Mat { baseMap = "textures/SST30_Worn_ODGreen_Base.png", normal = "textures/SST30_Worn_ODGreen_Normal.png", mask = "packed/SST30_MetalSmooth.png" } },
                    { "Material_459", new Mat { baseMap = "textures/SST30_Handguard_Worn_ODGreen_Base.png", normal = "textures/SST30_Handguard_Worn_ODGreen_Normal.png", mask = "packed/SST30_Handguard_MetalSmooth.png" } },
                    { "arms", ArmMat("textures/armColor.png", "textures/armNormal.png", "packed/arm_MetalSmooth.png", "textures/armAO.png") },
                },
            },
            new Pack
            {
                // re-held (Tools/Blender/fp_hold/pump.json): the firing wrist was bent 70 degrees with the forearm stacked
                // steeply under the stock. A straight stock has no pistol grip, so the hand wraps its wrist at an angle:
                // the elbow now goes out and back and the forearm runs down from the grip (wrist under 50 degrees).
                id = "pump_shotgun", folder = "ccransh_Remington_fbx", fbx = "source/Arm_remington_hold.fbx", bodyBone = "Body", slideBone = "Slide", armsMaterial = "Mat",
                wristMax = 50f,
                // the package holds the receiver and the right glove at the cheek: they filled the lower right of the
                // screen (sixth playtest: "the pump covers too much of my screen"); out and down a little
                hip = new Vector3(0.015f, -0.025f, 0.1f),
                // aimed, the trigger hand sat 5-10 cm in front of the eye at the bottom of the view (master plan GUN2: no
                // arm in view nearer than 10 cm; vt3)
                adsPush = 0.06f,
                // (rework 3, ninth playtest: "the arm bugs out while walking with the pump") the package's left shoulder
                // sits 28 cm ahead of the eye at the hip: the upper arm and a bent elbow showed in the lower left of the
                // view (elbow at 38% across, 13% up the screen). It goes 25 cm lower, 8 cm out and 6 cm ahead, so the arm
                // rises nearly straight into view from the bottom edge to the fore-end; the hand, the gun and the aimed
                // pose are the package's as before. (Its arms are short, 24 + 28 cm, for a hand 75 cm out: the shoulder
                // can't go further back.)
                hipSupportShoulder = new Vector3(0.08f, -0.25f, 0.06f),
                // the package's reload loads four shells in one 6.8 s take; stretched over the game's loading it pushed
                // all four in within a second for one missing shell ("it loads far too fast; as many as are missing, at
                // the game's pace", sixth playtest). Cut where the hand comes back for the next shell (measured in
                // Blender: the shell's distance to the loading gate, 60 fps): turn the gun and load the first, one more
                // shell (played once per shell), and turn the gun back.
                segmentTake = "SG_FPS_Reload",
                segments = new Dictionary<string, Vector2Int> { { "ReloadStart", new Vector2Int(1, 82) }, { "ReloadShell", new Vector2Int(82, 163) }, { "ReloadEnd", new Vector2Int(322, 410) } },
                clips = new Dictionary<string, string> { { "Idle", "SG_FPS_Idle" }, { "Walk", "SG_FPS_Walk" }, { "Fire", "SG_FPS_Shot" }, { "Reload", "SG_FPS_Reload" } },
                mats = new Dictionary<string, Mat>
                {
                    { "remington", new Mat { baseMap = "textures/remington_Base_Color.jpg", normal = "packed/remington_Normal_GL.png", mask = "packed/remington_MetalSmooth.png", ao = "textures/remington_Mixed_AO.jpg" } },
                    { "12ge", new Mat { baseMap = "textures/12ge_Base_Color.png", normal = "packed/12ge_Normal_GL.png", mask = "packed/12ge_MetalSmooth.png", ao = "textures/12ge_Mixed_AO.png" } },
                    { "Mat", ArmMat("textures/armCcolor.png", "textures/armCNormal.png", "packed/armC_MetalSmooth.png") },
                },
            },
        };

        // ------------------------------------------------------------------ files
        static string CopyIn(string folder, string rel)
        {
            string from = $"{Src}/{folder}/{rel}", to = $"{ArtDir}/{folder}/{rel}";
            if (!File.Exists(from)) { Debug.LogError($"[Viewmodel] missing {from}"); return null; }
            PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(to).Replace('\\', '/'));
            if (!File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length || File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to))
            {
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            return to;
        }

        static Texture2D Tex(string folder, string rel, bool srgb, bool normal)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string path = CopyIn(folder, rel);
            if (path == null) return null;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 2048)
            {
                ti.textureType = type;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = 2048;          // the viewmodel fills a third of the screen: 2K holds up
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material LitMaterial(Pack p, string name, Mat m)
        {
            PrototypeBuilder.EnsureFolder(MatDir);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader) { name = $"VM_{p.id}_{name}" };
            var baseMap = Tex(p.folder, m.baseMap, true, false);
            if (m.lift) baseMap = Lifted(baseMap, true);
            if (baseMap) mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);
            var nrm = Tex(p.folder, m.normal, false, true);
            if (nrm) { mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
            var mask = Tex(p.folder, m.mask, false, false);
            if (m.lift) mask = Lifted(mask, false);
            if (m.specular)
            {
                mat.SetFloat("_WorkflowMode", 0f);
                mat.EnableKeyword("_SPECULAR_SETUP");
                if (mask) { mat.SetTexture("_SpecGlossMap", mask); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            }
            else
            {
                mat.SetFloat("_WorkflowMode", 1f);
                if (mask) { mat.SetTexture("_MetallicGlossMap", mask); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            }
            mat.SetFloat("_Smoothness", 1f);                 // multiplies the map's alpha
            mat.SetFloat("_SmoothnessTextureChannel", 0f);   // smoothness in the metallic/specular map's alpha
            var ao = Tex(p.folder, m.ao, false, false);
            if (ao) { mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", 1f); mat.EnableKeyword("_OCCLUSIONMAP"); }
            string path = $"{MatDir}/{mat.name}.mat";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ import
        static GameObject ImportModel(Pack p, out Dictionary<string, AnimationClip> clips)
        {
            clips = new Dictionary<string, AnimationClip>();
            string path = CopyIn(p.folder, p.fbx);
            if (path == null) return null;
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            var takes = mi.defaultClipAnimations;
            var wanted = new List<ModelImporterClipAnimation>();
            foreach (var kv in p.clips)
            {
                // the rig's take (some files also carry a camera object's take of the same name)
                var t = takes.Where(c => c.takeName.EndsWith(kv.Value) && !c.takeName.StartsWith("Camera"))
                             .OrderBy(c => c.takeName.Length).FirstOrDefault();
                if (t == null) { Debug.LogError($"[Viewmodel] {p.id}: no take ending in {kv.Value} (have: {string.Join(", ", takes.Select(c => c.takeName))})"); continue; }
                t.name = kv.Key;
                t.loopTime = kv.Key == "Idle" || kv.Key == "Walk" || kv.Key == "Run";
                t.loopPose = false;
                t.lockRootRotation = false; t.lockRootHeightY = false; t.lockRootPositionXZ = false;
                wanted.Add(t);
            }
            if (p.segments != null)
            {
                var src = takes.Where(c => c.takeName.EndsWith(p.segmentTake) && !c.takeName.StartsWith("Camera")).OrderBy(c => c.takeName.Length).FirstOrDefault();
                if (src == null) Debug.LogError($"[Viewmodel] {p.id}: no take ending in {p.segmentTake} to cut");
                else
                    foreach (var kv in p.segments)
                        wanted.Add(new ModelImporterClipAnimation
                        {
                            takeName = src.takeName, name = kv.Key,
                            firstFrame = src.firstFrame + kv.Value.x - 1, lastFrame = src.firstFrame + kv.Value.y - 1,
                            loopTime = false, loopPose = false,
                            lockRootRotation = false, lockRootHeightY = false, lockRootPositionXZ = false,
                        });
            }
            bool dirty = mi.animationType != ModelImporterAnimationType.Generic || mi.importCameras || !mi.isReadable || mi.clipAnimations.Length != wanted.Count
                         || mi.clipAnimations.Select(c => c.name + c.takeName + c.firstFrame + "-" + c.lastFrame).Except(wanted.Select(c => c.name + c.takeName + c.firstFrame + "-" + c.lastFrame)).Any();
            if (dirty)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false;
                mi.importAnimation = true;
                mi.clipAnimations = wanted.ToArray();
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;   // for the slot names only
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.optimizeGameObjects = false;
                // readable, so the importer can bake the posed gun and measure its muzzle and sights (without it
                // BakeMesh gave nothing useful: a 0.25 m AK and 0 m pistols, 2026-11-29)
                mi.isReadable = true;
                mi.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                mi.SaveAndReimport();
            }
            foreach (var c in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                if (!c.name.StartsWith("__preview__")) clips[c.name] = c;
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        static AnimatorController MakeController(Pack p, Dictionary<string, AnimationClip> clips)
        {
            PrototypeBuilder.EnsureFolder(CtrlDir);
            string path = $"{CtrlDir}/VM_{p.id}.controller";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var n in new[] { "Move", "DrawSpeed", "FireSpeed", "ReloadSpeed", "PunchSpeed", "UseSpeed" }) ac.AddParameter(n, AnimatorControllerParameterType.Float);
            var ps = ac.parameters;
            foreach (var x in ps) if (x.name.EndsWith("Speed")) x.defaultFloat = 1f;
            ac.parameters = ps;
            var sm = ac.layers[0].stateMachine;
            var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Move"; tree.useAutomaticThresholds = false;
            tree.AddChild(clips["Idle"], 0f);
            if (clips.TryGetValue("Walk", out var walk)) tree.AddChild(walk, 1f);
            if (clips.TryGetValue("Run", out var run)) tree.AddChild(run, 2f);
            sm.defaultState = loco;
            loco.speed = p.idleSpeed;
            AnimatorState One(string role, string speedParam, float exit, float blendOut)
            {
                if (!clips.TryGetValue(role, out var clip)) return null;
                var s = sm.AddState(role);
                s.motion = clip;
                s.speedParameterActive = true; s.speedParameter = speedParam;
                if (exit > 0f)
                {
                    var back = s.AddTransition(loco);
                    back.hasExitTime = true; back.exitTime = exit; back.hasFixedDuration = true; back.duration = blendOut;
                }
                return s;
            }
            // shell by shell: the start and each shell hold their last pose until the game's next shell or the end
            One("ReloadStart", "ReloadSpeed", 0f, 0f);
            One("ReloadShell", "ReloadSpeed", 0f, 0f);
            One("ReloadEnd", "ReloadSpeed", 0.95f, 0.12f);
            // eating, drinking, pills and bandaging (the use arms): each played once over the game's use time
            foreach (var use in new[] { "Eat", "Drink", "Pills", "Bandage" }) One(use, "UseSpeed", 0f, 0f);
            One("Draw", "DrawSpeed", 0.92f, 0.1f);
            One("Fire", "FireSpeed", 0.95f, 0.08f);
            One("Reload", "ReloadSpeed", 0.97f, 0.12f);
            One("ReloadEmpty", "ReloadSpeed", 0.97f, 0.12f);
            One("PunchL", "PunchSpeed", 0.9f, 0.15f);
            One("PunchR", "PunchSpeed", 0.9f, 0.15f);
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ------------------------------------------------------------------ measuring the gun
        /// <summary>
        /// The gun's vertices in the current pose, world space. Only what hangs on the gun's body bone counts: the
        /// magazines are on bones of their own (in the gun and a spare on the hip, which made the AK 1.38 m long).
        /// </summary>
        static List<Vector3> GunPoints(Transform root, string armsMaterial, Transform gun)
        {
            var pts = new List<Vector3>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMaterials.Any(m => m && m.name.StartsWith(armsMaterial))) continue;   // the arms
                bool unweightedOnGun = (smr.rootBone ? smr.rootBone : smr.transform).IsChildOf(gun);
                // Skin each vertex by hand with its strongest bone. SkinnedMeshRenderer.BakeMesh, in the editor and
                // straight after SampleAnimation, returned every vertex at the renderer's origin for these rigs (the
                // guns measured 0-0.25 m long, 2026-11-29); bone matrices times bind poses don't depend on it.
                var mesh = smr.sharedMesh;
                var verts = mesh.vertices;
                var weights = mesh.boneWeights;
                var binds = mesh.bindposes;
                var bones = smr.bones;
                if (verts.Length == 0) { Debug.LogError($"[Viewmodel] {smr.name}: no vertices to measure (is the model readable?)"); continue; }
                for (int i = 0; i < verts.Length; i++)
                {
                    int bi = weights.Length == verts.Length ? weights[i].boneIndex0 : -1;
                    if (bi >= 0 && bi < bones.Length && bones[bi] && bi < binds.Length)
                    {
                        if (bones[bi].IsChildOf(gun)) pts.Add((bones[bi].localToWorldMatrix * binds[bi]).MultiplyPoint3x4(verts[i]));
                    }
                    else if (unweightedOnGun)
                        pts.Add(smr.transform.TransformPoint(verts[i]));
                }
            }
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !mr.transform.IsChildOf(gun)) continue;
                foreach (var v in mf.sharedMesh.vertices) pts.Add(mr.transform.TransformPoint(v));
            }
            return pts;
        }

        /// <summary>The gun's triangles in the current pose, world space, three points each (skinned like GunPoints).</summary>
        static List<Vector3> GunTriangles(Transform root, string armsMaterial, Transform gun)
        {
            var tris = new List<Vector3>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMaterials.Any(m => m && m.name.StartsWith(armsMaterial))) continue;
                var mesh = smr.sharedMesh;
                if (!mesh) continue;
                var verts = mesh.vertices;
                var weights = mesh.boneWeights;
                var binds = mesh.bindposes;
                var bones = smr.bones;
                bool unweightedOnGun = (smr.rootBone ? smr.rootBone : smr.transform).IsChildOf(gun);
                var at = new Vector3[verts.Length];
                var on = new bool[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    int bi = weights.Length == verts.Length ? weights[i].boneIndex0 : -1;
                    if (bi >= 0 && bi < bones.Length && bones[bi] && bi < binds.Length)
                    {
                        on[i] = bones[bi].IsChildOf(gun);
                        at[i] = (bones[bi].localToWorldMatrix * binds[bi]).MultiplyPoint3x4(verts[i]);
                    }
                    else { on[i] = unweightedOnGun; at[i] = smr.transform.TransformPoint(verts[i]); }
                }
                var t = mesh.triangles;
                for (int i = 0; i + 2 < t.Length; i += 3)
                    if (on[t[i]] && on[t[i + 1]] && on[t[i + 2]]) { tris.Add(at[t[i]]); tris.Add(at[t[i + 1]]); tris.Add(at[t[i + 2]]); }
            }
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !mr.transform.IsChildOf(gun)) continue;
                var v = mf.sharedMesh.vertices;
                var t = mf.sharedMesh.triangles;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    tris.Add(mr.transform.TransformPoint(v[t[i]])); tris.Add(mr.transform.TransformPoint(v[t[i + 1]])); tris.Add(mr.transform.TransformPoint(v[t[i + 2]]));
                }
            }
            return tris;
        }

        /// <summary>Whether the segment from a to b passes through a triangle (Moller-Trumbore).</summary>
        static bool SegmentHits(Vector3 a, Vector3 b, Vector3 p0, Vector3 p1, Vector3 p2)
        {
            Vector3 d = b - a, e1 = p1 - p0, e2 = p2 - p0, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float f = 1f / det;
            Vector3 s = a - p0;
            float u = f * Vector3.Dot(s, h);
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, q);
            if (v < 0f || u + v > 1f) return false;
            float t = f * Vector3.Dot(e2, q);
            return t > 0f && t < 1f;
        }

        /// <summary>
        /// The rear sight's aiming point (rework 2, WPN006; eighth playtest: "aimed, the machine pistol's front sight
        /// doesn't show and the rear one covers the screen"). Lines of sight are tried from behind the gun through the
        /// rear sight, at heights a quarter millimetre apart, to the front post's tip; the heights where nothing of the
        /// gun blocks the line are the sight's opening. Bounded above and below, it's an aperture: aim through its
        /// middle. Open upwards, it's a notch: aim level with the blade tops (the post's top level with them, centred).
        /// rearEnd: the rear sight is searched for in this share of the gun from the back.
        /// </summary>
        static Vector3 RearSightPoint(List<Vector3> pts, List<Vector3> tris, Vector3 bore, Vector3 up, Vector3 right, Vector3 muzzle, Vector3 front,
                                      float minA, float len, float rearEnd, out string kind)
        {
            kind = "none";
            float X(Vector3 q) => Vector3.Dot(q - muzzle, right);
            float H(Vector3 q) => Vector3.Dot(q - muzzle, up);
            var cand = pts.Where(q => Vector3.Dot(q, bore) < minA + len * rearEnd && Mathf.Abs(X(q)) < 0.012f).ToList();
            if (cand.Count == 0) return front;
            var topQ = cand.OrderByDescending(H).First();
            float hTop = H(topQ), aTop = Vector3.Dot(topQ, bore);
            Vector3 Base(float h) => muzzle + bore * (aTop - Vector3.Dot(muzzle, bore)) + up * h;
            // only triangles between the rear sight and the front post, near the plane of symmetry, matter
            float aFront = Vector3.Dot(front, bore);
            var near = new List<Vector3>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector3 p0 = tris[i], p1 = tris[i + 1], p2 = tris[i + 2];
                float a0 = Mathf.Min(Vector3.Dot(p0, bore), Mathf.Min(Vector3.Dot(p1, bore), Vector3.Dot(p2, bore)));
                float a1 = Mathf.Max(Vector3.Dot(p0, bore), Mathf.Max(Vector3.Dot(p1, bore), Vector3.Dot(p2, bore)));
                float x0 = Mathf.Min(X(p0), Mathf.Min(X(p1), X(p2))), x1 = Mathf.Max(X(p0), Mathf.Max(X(p1), X(p2)));
                if (a1 < aTop - 0.15f || a0 > aFront - 0.002f || x0 > 0.01f || x1 < -0.01f) continue;
                near.Add(p0); near.Add(p1); near.Add(p2);
            }
            var open = new List<(float h, bool clear)>();
            for (float h = hTop - 0.035f; h <= hTop + 0.004f; h += 0.00025f)
            {
                Vector3 r = Base(h);
                Vector3 toFront = front - r;
                Vector3 eye = r - toFront.normalized * 0.15f;
                Vector3 end = front - toFront.normalized * 0.003f;            // stop short of the post's own tip
                bool clear = true;
                for (int i = 0; i + 2 < near.Count && clear; i += 3)
                    if (SegmentHits(eye, end, near[i], near[i + 1], near[i + 2])) clear = false;
                open.Add((h, clear));
            }
            // runs of clear heights
            var runs = new List<(float lo, float hi, bool toTop)>();
            for (int i = 0; i < open.Count; i++)
            {
                if (!open[i].clear) continue;
                int j = i;
                while (j + 1 < open.Count && open[j + 1].clear) j++;
                runs.Add((open[i].h, open[j].h, j == open.Count - 1));
                i = j;
            }
            var hole = runs.Where(r => !r.toTop && r.hi - r.lo >= 0.0009f && r.lo > open[0].h).OrderByDescending(r => r.hi).FirstOrDefault();
            if (hole.hi > hole.lo)
            {
                kind = $"aperture {(hole.hi - hole.lo) * 1000f:0.0} mm tall";
                return Base((hole.lo + hole.hi) * 0.5f);
            }
            var top = runs.FirstOrDefault(r => r.toTop);
            kind = top.hi > top.lo ? $"notch, opening from {(hTop - top.lo) * 1000f:0.0} mm under the blade tops" : "solid (no clear line)";
            return Base(hTop);
        }

        /// <summary>A sight point moved sideways onto the middle of its own part (rework 3): the gun's points within
        /// halfWidth sideways and halfLen along the bore of it, and no more than depth under its height, span the
        /// part's top (both ears of a rear blade, the tip of a post); the point goes to the middle of that span.</summary>
        static Vector3 CentreOnPart(List<Vector3> pts, Vector3 point, Vector3 bore, Vector3 up, Vector3 right, float halfWidth, float halfLen, float depth)
        {
            float px = Vector3.Dot(point, right), pa = Vector3.Dot(point, bore), ph = Vector3.Dot(point, up);
            float lo = float.MaxValue, hi = float.MinValue;
            int n = 0;
            foreach (var q in pts)
            {
                float x = Vector3.Dot(q, right), a = Vector3.Dot(q, bore), h = Vector3.Dot(q, up);
                if (Mathf.Abs(x - px) > halfWidth || Mathf.Abs(a - pa) > halfLen || h < ph - depth || h > ph + 0.001f) continue;
                lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); n++;
            }
            return n < 3 ? point : point + right * ((lo + hi) * 0.5f - px);
        }

        /// <summary>How far the rear sight blade's top line runs off square to the gun's up, degrees (positive: its right
        /// end higher), read across the highest points of its two outer quarters (rework 3).</summary>
        static float BladeRoll(List<Vector3> pts, Vector3 rear, Vector3 bore, Vector3 up, Vector3 right)
        {
            float pa = Vector3.Dot(rear, bore), px = Vector3.Dot(rear, right), ph = Vector3.Dot(rear, up);
            var blade = pts.Where(q => Mathf.Abs(Vector3.Dot(q, bore) - pa) < 0.008f && Mathf.Abs(Vector3.Dot(q, right) - px) < 0.02f && Vector3.Dot(q, up) > ph - 0.0025f).ToList();
            if (blade.Count < 6) return 0f;
            float lo = blade.Min(q => Vector3.Dot(q, right)), hi = blade.Max(q => Vector3.Dot(q, right)), w = hi - lo;
            if (w < 0.005f) return 0f;
            var L = blade.Where(q => Vector3.Dot(q, right) < lo + w * 0.25f).ToList();
            var R = blade.Where(q => Vector3.Dot(q, right) > hi - w * 0.25f).ToList();
            if (L.Count == 0 || R.Count == 0) return 0f;
            float hL = L.Max(q => Vector3.Dot(q, up)), hR = R.Max(q => Vector3.Dot(q, up));
            float xL = L.Average(q => Vector3.Dot(q, right)), xR = R.Average(q => Vector3.Dot(q, right));
            return Mathf.Atan2(hR - hL, xR - xL) * Mathf.Rad2Deg;
        }

        /// <summary>The gun's side profile on its plane of symmetry for the build log: along the bore every 6 mm, the
        /// heights where a vertical line crosses the gun's surface (where the sights and their openings are).</summary>
        static string SightProfile(List<Vector3> tris, Vector3 bore, Vector3 up, Vector3 right, Vector3 muzzle, float minA, float maxA)
        {
            var sb = new System.Text.StringBuilder();
            float m0 = Vector3.Dot(muzzle, bore);
            for (float a = maxA - 0.003f; a > minA; a -= 0.006f)
            {
                Vector3 bottom = muzzle + bore * (a - m0) - up * 0.02f, topP = bottom + up * 0.12f;
                var hs = new List<float>();
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector3 p0 = tris[i], p1 = tris[i + 1], p2 = tris[i + 2];
                    Vector3 d = topP - bottom, e1 = p1 - p0, e2 = p2 - p0, h = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, h);
                    if (Mathf.Abs(det) < 1e-12f) continue;
                    float f = 1f / det;
                    Vector3 s = bottom - p0;
                    float u = f * Vector3.Dot(s, h);
                    if (u < 0f || u > 1f) continue;
                    Vector3 q = Vector3.Cross(s, e1);
                    float v = f * Vector3.Dot(d, q);
                    if (v < 0f || u + v > 1f) continue;
                    float t = f * Vector3.Dot(e2, q);
                    if (t > 0f && t < 1f) hs.Add(-0.02f + t * 0.12f);
                }
                if (hs.Count == 0) continue;
                hs.Sort();
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "\n  {0,5:0.0} cm behind the muzzle: ", (m0 - a) * 100f));
                sb.Append(string.Join(" ", hs.Select(x => (x * 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))));
            }
            return sb.ToString();
        }

        /// <summary>
        /// How the slide (bolt carrier, pump) moves in a clip, in the body bone's own space: from where it starts to the
        /// farthest point it reaches. Slides run parallel to the barrel, so this is the bore's direction; the mesh's
        /// long axis is not (a pistol's runs between the slide and the grip, 16 degrees off, and the revolver and the
        /// Desert Eagle, in the same hands, came out 9 degrees apart; WPN003, 2026-11-29). Relative to the body, so
        /// the arms' motion in the clip doesn't count. startTime: when it starts to move (10% of its travel), seconds.
        /// </summary>
        static Vector3 SlideTravel(GameObject rig, AnimationClip clip, Transform body, Transform slide, out float startTime)
        {
            int n = Mathf.Max(12, Mathf.CeilToInt(clip.length * 60f));
            var at = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(rig, clip.length * i / n);
                at[i] = body.InverseTransformPoint(slide.position);
            }
            Vector3 far = at[0];
            foreach (var q in at) if ((q - at[0]).sqrMagnitude > (far - at[0]).sqrMagnitude) far = q;
            float travel = (far - at[0]).magnitude;
            startTime = 0f;
            for (int i = 0; i <= n; i++)
                if ((at[i] - at[0]).magnitude > travel * 0.1f) { startTime = clip.length * i / n; break; }
            return far - at[0];
        }

        /// <summary>
        /// The gun's up, square to the bore. Guns are modelled symmetric about a plane of their body bone (in all four
        /// packages the slide's travel has no sideways part in the bone's space), so the side axis is the bone axis
        /// square to the bore along which the gun is thinnest. The spread of the points alone was 20 degrees off on
        /// the revolver, whose wide cylinder tips it (2026-11-29); it stays as the fallback. Pointed up in the hold:
        /// no idle holds a gun upside down.
        /// </summary>
        static Vector3 GunUp(Transform body, List<Vector3> pts, Vector3 bore)
        {
            Vector3 side = Vector3.zero;
            float thinnest = float.MaxValue;
            foreach (var local in new[] { Vector3.right, Vector3.up, Vector3.forward })
            {
                Vector3 a = body.TransformDirection(local);
                if (Mathf.Abs(Vector3.Dot(a, bore)) > 0.3f) continue;               // that one runs along the gun
                float mn = float.MaxValue, mx = float.MinValue;
                foreach (var q in pts) { float d = Vector3.Dot(q, a); if (d < mn) mn = d; if (d > mx) mx = d; }
                if (mx - mn < thinnest) { thinnest = mx - mn; side = a; }
            }
            if (side != Vector3.zero)
            {
                Vector3 up = Vector3.Cross(bore, Vector3.ProjectOnPlane(side, bore).normalized);
                return Vector3.Dot(up, Vector3.up) < 0f ? -up : up;
            }
            return SpreadUp(pts, bore);
        }

        /// <summary>
        /// How far the visible gun's own mirror plane is rolled about the bore from the upright plane the hold is
        /// measured in (the body bone's), degrees. A gun is its own mirror image about its upright plane, so the roll
        /// that maps its points best onto their reflections is where its sights really stand. The hold and aim checks
        /// read the bone, which said "upright" while the revolver, fitted 19 degrees rolled on it, was aimed tilted
        /// (sixth playtest, 2026-11-29). gap: the mean distance from a reflected point to the gun at that roll and
        /// unrolled, metres (capped at 4 mm).
        /// </summary>
        static float MirrorRoll(List<Vector3> pts, Vector3 bore, Vector3 up, Vector3 through, out float gapBest, out float gapZero)
        {
            const float cell = 0.004f;
            Vector3Int Key(Vector3 q) => new Vector3Int(Mathf.FloorToInt(q.x / cell), Mathf.FloorToInt(q.y / cell), Mathf.FloorToInt(q.z / cell));
            var grid = new Dictionary<Vector3Int, List<Vector3>>();
            foreach (var q in pts)
            {
                var k = Key(q);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector3>();
                l.Add(q);
            }
            var sample = new List<Vector3>();
            for (int i = 0; i < pts.Count; i += Mathf.Max(1, pts.Count / 3000)) sample.Add(pts[i]);
            Vector3 right = Vector3.Cross(up, bore).normalized;
            float Gap(float deg)
            {
                float t = deg * Mathf.Deg2Rad, sum = 0f;
                Vector3 n = right * Mathf.Cos(t) + up * Mathf.Sin(t);
                foreach (var q in sample)
                {
                    Vector3 m = q - 2f * Vector3.Dot(q - through, n) * n;
                    var k = Key(m);
                    float best = cell * cell;
                    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                        if (grid.TryGetValue(new Vector3Int(k.x + x, k.y + y, k.z + z), out var l))
                            foreach (var p in l) { float d = (p - m).sqrMagnitude; if (d < best) best = d; }
                    sum += Mathf.Sqrt(best);
                }
                return sum / sample.Count;
            }
            float at = 0f, g = float.MaxValue;
            for (int a = -30; a <= 30; a++) { float v = Gap(a); if (v < g) { g = v; at = a; } }
            float coarse = at;
            for (int a = -10; a <= 10; a++) { float v = Gap(coarse + a * 0.1f); if (v < g) { g = v; at = coarse + a * 0.1f; } }
            gapBest = g;
            gapZero = Gap(0f);
            return at;
        }

        /// <summary>
        /// A revolver's crane: a pivot along the bore at the foot of the crane arm (under the cylinder), carrying the
        /// cylinder, the extractor star, the arm and the ejector rod, so the reload can swing them out to the left; and
        /// a spin pivot on the cylinder's axis for a chamber per shot.
        /// </summary>
        static void BuildCrane(Pack p, GameObject rig, Transform body, Vector3 bore, Vector3 up, Vector3 muzzle, out Transform crane, out Transform spin, out Transform gap)
        {
            crane = spin = gap = null;
            var parts = rig.GetComponentsInChildren<MeshRenderer>(true).Where(r => p.craneParts.Any(k => r.name.StartsWith(k))).ToList();
            List<Vector3> Verts(string key)
            {
                var l = new List<Vector3>();
                foreach (var r in parts.Where(r => r.name.StartsWith(key)))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf && mf.sharedMesh) foreach (var v in mf.sharedMesh.vertices) l.Add(r.transform.TransformPoint(v));
                }
                return l;
            }
            var wheel = Verts(p.spinParts[0]);
            var arm = Verts(p.craneArm);
            if (parts.Count < p.craneParts.Length || wheel.Count == 0 || arm.Count == 0)
            {
                Debug.LogError($"[Viewmodel] {p.id}: crane parts missing (found {string.Join(", ", parts.Select(r => r.name))}); the cylinder won't swing out");
                return;
            }
            Vector3 right = Vector3.Cross(up, bore).normalized;
            Vector3 axis = wheel.Aggregate(Vector3.zero, (a, b) => a + b) / wheel.Count;          // the cylinder's middle
            Vector3 armMid = arm.Aggregate(Vector3.zero, (a, b) => a + b) / arm.Count;
            float foot = arm.Min(q => Vector3.Dot(q - axis, up));                                   // the arm's lowest point
            Vector3 pivot = axis + right * Vector3.Dot(armMid - axis, right) + up * (foot + 0.005f);
            var rot = Quaternion.LookRotation(bore, up);
            crane = Anchor(body, "Crane", pivot, rot);
            spin = Anchor(crane, "Cylinder", axis, rot);
            // the gap between the cylinder's front face and the barrel, on the bore line (the flash's side jets)
            float face = wheel.Max(q => Vector3.Dot(q, bore));
            gap = Anchor(body, "CylinderGap", muzzle + bore * (face - Vector3.Dot(muzzle, bore) + 0.001f), rot);
            foreach (var r in parts)
                r.transform.SetParent(p.spinParts.Any(k => r.name.StartsWith(k)) ? spin : crane, true);
            Debug.Log($"[Viewmodel] {p.id}: crane pivot {Vector3.Distance(pivot, axis) * 100f:0.0} cm under the cylinder's axis, carrying {string.Join(", ", parts.Select(r => r.name))}");
        }

        /// <summary>The right hand's grip pose in the idle (WPN003, the seventh playtest's "hand held too upright").</summary>
        struct Hold { public float wristBend, knuckleRake; public bool fromLowerRight; public string note; }

        /// <summary>
        /// The grip pose as the camera sees it, the rig at its hip offset with the camera on the root: the right wrist's
        /// bend from straight (the forearm against the direction a straight wrist would give it, the bind pose's forearm
        /// carried by the hand), the knuckle line (index to little finger) against the bore, and whether the forearm runs
        /// off from the wrist towards the lower right of the view.
        /// </summary>
        static Hold MeasureHold(Transform root, Transform rig, string armsMaterial, Vector3 bore, Vector3 hip)
        {
            var h = new Hold { wristBend = -1f, knuckleRake = -1f, note = "" };
            var hand = FindDeep(rig, "Hand_R");
            var fore = FindDeep(rig, "Forearm_R");
            var index = FindDeep(rig, "Bone_R.005");
            var pinky = FindDeep(rig, "Bone_R.017");
            // the arms' material by its FBX name, or as DressRenderers renamed it (VM_id_name)
            var arms = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMaterials.Any(m => m && (m.name.StartsWith(armsMaterial) || m.name.EndsWith("_" + armsMaterial))));
            if (!hand || !fore || !arms || !arms.sharedMesh) { h.note = "no right hand, forearm or arms mesh"; return h; }
            int ih = System.Array.IndexOf(arms.bones, hand), ifo = System.Array.IndexOf(arms.bones, fore);
            var bp = arms.sharedMesh.bindposes;
            if (ih < 0 || ifo < 0 || ih >= bp.Length || ifo >= bp.Length) { h.note = "the arms mesh isn't bound to Hand_R and Forearm_R"; return h; }
            // the bind pose's forearm (a straight wrist), in the hand bone's frame, then carried by the posed hand
            Vector3 handBind = bp[ih].inverse.GetColumn(3), foreBind = bp[ifo].inverse.GetColumn(3);
            Vector3 nLocal = bp[ih].MultiplyVector((handBind - foreBind).normalized).normalized;
            Vector3 neutral = (hand.rotation * nLocal).normalized;
            Vector3 actual = (hand.position - fore.position).normalized;
            h.wristBend = Vector3.Angle(actual, neutral);
            if (index && pinky) h.knuckleRake = Vector3.Angle(bore, pinky.position - index.position);
            // from the wrist towards the elbow on screen (projected at the wrist: the elbow itself may be behind the eye)
            Vector3 w = root.InverseTransformPoint(hand.position) + hip, e = root.InverseTransformPoint(fore.position) + hip;
            Vector3 d = e - w;
            float z = Mathf.Max(0.02f, w.z);
            float du = (d.x - w.x / z * d.z) / z, dv = (d.y - w.y / z * d.z) / z;
            h.fromLowerRight = du > -0.05f && dv < 0f;
            h.note = $"wrist bend {h.wristBend:0.0} deg, knuckle line {h.knuckleRake:0.0} deg to the bore, forearm leaves the wrist towards ({du:0.00}, {dv:0.00}) on screen";
            return h;
        }

        /// <summary>Fallback: across the bore the points spread most in the plane of symmetry (guns are taller than wide).</summary>
        static Vector3 SpreadUp(List<Vector3> pts, Vector3 bore)
        {
            Vector3 e1 = Vector3.ProjectOnPlane(Vector3.up, bore).normalized, e2 = Vector3.Cross(bore, e1);
            Vector3 c = Vector3.zero; foreach (var q in pts) c += q; c /= pts.Count;
            float a = 0f, b = 0f, d = 0f;
            foreach (var q0 in pts) { var q = q0 - c; float u = Vector3.Dot(q, e1), v = Vector3.Dot(q, e2); a += u * u; b += u * v; d += v * v; }
            float th = 0.5f * Mathf.Atan2(2f * b, a - d);                 // the major axis of the spread across the bore
            Vector3 up = Mathf.Cos(th) * e1 + Mathf.Sin(th) * e2;
            return Vector3.Dot(up, Vector3.up) < 0f ? -up : up;
        }

        /// <summary>Whether any vertex of the renderer is weighted to the gun's body bone or below it (a plain mesh: whether it hangs under it).</summary>
        static bool OnGun(Renderer r, Transform body)
        {
            if (r is SkinnedMeshRenderer smr)
            {
                var bones = smr.bones;
                var weights = smr.sharedMesh ? smr.sharedMesh.boneWeights : new BoneWeight[0];
                if (weights.Length == 0) return (smr.rootBone ? smr.rootBone : smr.transform).IsChildOf(body);
                bool On(int i, float w) => w > 0f && i >= 0 && i < bones.Length && bones[i] && bones[i].IsChildOf(body);
                foreach (var bw in weights)
                    if (On(bw.boneIndex0, bw.weight0) || On(bw.boneIndex1, bw.weight1) || On(bw.boneIndex2, bw.weight2) || On(bw.boneIndex3, bw.weight3)) return true;
                return false;
            }
            return r.transform.IsChildOf(body);
        }

        static Vector3 RendererCentre(Renderer r)
        {
            if (r is SkinnedMeshRenderer smr) return SkinnedCentre(smr);
            var mf = r.GetComponent<MeshFilter>();
            return mf && mf.sharedMesh ? r.transform.TransformPoint(mf.sharedMesh.bounds.center) : r.transform.position;
        }

        /// <summary>Centre of a skinned mesh in the current pose, skinned by hand like GunPoints (a sample of its vertices).</summary>
        static Vector3 SkinnedCentre(SkinnedMeshRenderer smr)
        {
            var mesh = smr.sharedMesh;
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            var binds = mesh.bindposes;
            var bones = smr.bones;
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int i = 0; i < verts.Length; i += 5)
            {
                int bi = weights.Length == verts.Length ? weights[i].boneIndex0 : -1;
                sum += bi >= 0 && bi < bones.Length && bones[bi] && bi < binds.Length
                    ? (bones[bi].localToWorldMatrix * binds[bi]).MultiplyPoint3x4(verts[i])
                    : smr.transform.TransformPoint(verts[i]);
                n++;
            }
            return n > 0 ? sum / n : smr.transform.position;
        }

        /// <summary>The gun's long axis (power iteration on the points' covariance), pointing forward (+Z). Only a
        /// fallback for a gun without a moving slide: see SlideTravel.</summary>
        static Vector3 LongAxis(List<Vector3> pts)
        {
            Vector3 c = Vector3.zero; foreach (var p in pts) c += p; c /= pts.Count;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p0 in pts) { var p = p0 - c; xx += p.x * p.x; xy += p.x * p.y; xz += p.x * p.z; yy += p.y * p.y; yz += p.y * p.z; zz += p.z * p.z; }
            Vector3 v = Vector3.forward;
            for (int i = 0; i < 40; i++)
                v = new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z).normalized;
            return v.z < 0f ? -v : v;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeep(c, name); if (f) return f; }
            return null;
        }

        static Transform Anchor(Transform parent, string name, Vector3 worldPos, Quaternion worldRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = worldPos; t.rotation = worldRot;
            return t;
        }

        /// <summary>URP Lit materials from the package's textures (bound by material name); no shadows a few
        /// centimetres from the camera; skinned meshes always update.</summary>
        static void DressRenderers(Pack p, GameObject rig)
        {
            var made = new Dictionary<string, Material>();
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] ? mats[i].name.Replace(" (Instance)", "") : "";
                    if (!p.mats.TryGetValue(n, out var spec)) { Debug.LogWarning($"[Viewmodel] {p.id}: no textures for material '{n}' on {r.name}"); continue; }
                    if (!made.TryGetValue(n, out var m)) made[n] = m = LitMaterial(p, n, spec);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;   // a few centimetres from the camera
            }
        }

        // ------------------------------------------------------------------ the prefab
        static GameObject Build(Pack p, WeaponDefinition def)
        {
            var asset = ImportModel(p, out var clips);
            if (!asset || !clips.ContainsKey("Idle") || !clips.ContainsKey("Fire")) { Debug.LogError($"[Viewmodel] {p.id}: model or clips missing"); return null; }
            var go = new GameObject($"VM_{p.id}");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "Rig";
            rig.transform.SetParent(go.transform, false);
            foreach (var c in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var c in rig.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);

            // the idle pose is the prefab's pose (aim and attachments are measured on it)
            clips["Idle"].SampleAnimation(rig, 0f);
            var head = FindDeep(rig.transform, "Head_Cam");
            var body = FindDeep(rig.transform, p.bodyBone);
            if (!head || !body) { Debug.LogError($"[Viewmodel] {p.id}: no Head_Cam or {p.bodyBone} bone"); Object.DestroyImmediate(go); return null; }

            // the bore in the body's space, from the slide's travel: the shot, else a reload that works the slide
            var slide = string.IsNullOrEmpty(p.slideBone) ? null : FindDeep(rig.transform, p.slideBone);
            Vector3 travel = Vector3.zero;
            string travelClip = null;
            float slideStart = 0f;
            if (slide)
                foreach (var role in new[] { "Fire", "ReloadEmpty", "Reload" })
                {
                    if (!clips.TryGetValue(role, out var c)) continue;
                    var t = SlideTravel(rig, c, body, slide, out float start);
                    if (body.TransformVector(t).magnitude < 0.01f) continue;     // under a centimetre: not this clip
                    travel = t; travelClip = role;
                    if (role == "Fire") slideStart = start;
                    break;
                }

            // props the reload clips bring in (a spare magazine, the shotgun's shell) wait between reloads on bones of
            // their own, parked by the camera: aiming swung the shell into view (2026-11-29). A part that rides in the
            // gun (the pistol's magazine) keeps its place on the gun body through the idle and the shot; a parked one
            // stays behind when the gun sways and kicks. Those show only during reloads. (Distance from the gun
            // didn't tell them apart: the shotgun's stock comes within 12 cm of the parked shell.)
            // (An SMR's bone list can hold the whole skeleton, so "on the gun" is read from the vertex weights: the
            // first version filtered on the bone list and dropped every mesh, the shell too.)
            var parked = new List<Renderer>();
            var props = rig.GetComponentsInChildren<Renderer>(true)
                .Where(r => (r is SkinnedMeshRenderer || r is MeshRenderer) && !r.sharedMaterials.Any(m => m && m.name.StartsWith(p.armsMaterial)) && !OnGun(r, body))
                .ToList();
            var poses = new List<(AnimationClip clip, float time)> { (clips["Idle"], 0f), (clips["Idle"], clips["Idle"].length * 0.5f), (clips["Fire"], clips["Fire"].length * 0.3f) };
            var propLog = new List<string>();
            foreach (var r in props)
            {
                Vector3 first = Vector3.zero;
                float drift = 0f;
                for (int i = 0; i < poses.Count; i++)
                {
                    poses[i].clip.SampleAnimation(rig, poses[i].time);
                    Vector3 local = body.InverseTransformPoint(RendererCentre(r));
                    if (i == 0) first = local;
                    else drift = Mathf.Max(drift, body.TransformVector(local - first).magnitude);
                }
                if (drift > 0.005f) parked.Add(r);
                propLog.Add($"{r.name} ({r.GetType().Name}) drifts {drift * 1000f:0} mm");
            }
            clips["Idle"].SampleAnimation(rig, 0f);
            Debug.Log($"[Viewmodel] {p.id}: separate parts off the gun: {(propLog.Count > 0 ? string.Join("; ", propLog) : "none")}");

            // turn the rig so the barrel points +Z, then put the camera bone on the root
            var pts = GunPoints(rig.transform, p.armsMaterial, body);
            if (pts.Count < 100) { Debug.LogError($"[Viewmodel] {p.id}: only {pts.Count} gun vertices on {p.bodyBone}"); Object.DestroyImmediate(go); return null; }
            Vector3 h = head.position;
            Vector3 tip = pts.OrderByDescending(q => new Vector2(q.x - h.x, q.z - h.z).sqrMagnitude).First();
            Vector3 flat = new Vector3(tip.x - h.x, 0f, tip.z - h.z).normalized;
            float yaw = Vector3.SignedAngle(flat, Vector3.forward, Vector3.up);
            rig.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * rig.transform.rotation;
            rig.transform.position += go.transform.position - head.position;
            pts = GunPoints(rig.transform, p.armsMaterial, body);

            Vector3 bore;
            if (travelClip != null) bore = body.TransformVector(travel).normalized;
            else
            {
                bore = LongAxis(pts);
                Debug.LogError($"[Viewmodel] {p.id}: the slide '{p.slideBone}' doesn't move in any clip; the bore is guessed from the mesh's long axis, aiming will be off");
            }
            if (bore.z < 0f) bore = -bore;                                       // the slide goes back when it fires
            Vector3 up = GunUp(body, pts, bore);
            Vector3 right = Vector3.Cross(up, bore);
            var fwd = Quaternion.LookRotation(bore, up);
            float cant = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, bore), up, bore);

            // The visible gun stands upright in the plane the hold is measured in. A gun fitted into the rig in Blender
            // (plain meshes on the body bone: the revolver, the Desert Eagle) is turned about its bore by the roll its
            // mirror plane measures against the bone: fitted to the rig's world axes in Blender, the revolver still
            // read 3.5 degrees off the bone the aim squares up (the Colt Python model itself is exported 19 degrees
            // rolled; sixth playtest). A skinned package gun is measured only.
            float tipA = pts.Max(q => Vector3.Dot(q, bore));
            var tip0 = pts.Where(q => Vector3.Dot(q, bore) > tipA - 0.012f).ToList();
            Vector3 boreTip = tip0.Aggregate(Vector3.zero, (a, b) => a + b) / tip0.Count;
            float meshRoll = MirrorRoll(pts, bore, up, boreTip, out float gapBest, out float gapZero);
            float rolledFrom = meshRoll;
            bool skinnedGun = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(s => !s.sharedMaterials.Any(m => m && m.name.StartsWith(p.armsMaterial)) && OnGun(s, body));
            if (Mathf.Abs(meshRoll) > 1f && !skinnedGun)
            {
                var plain = rig.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.transform.IsChildOf(body)).Select(r => r.transform).ToList();
                var topMost = plain.Where(t => !plain.Any(o => o != t && t.IsChildOf(o))).ToList();
                if (topMost.Count > 0)
                {
                    var turn = Quaternion.AngleAxis(-meshRoll, bore);
                    foreach (var t in topMost) t.SetPositionAndRotation(boreTip + turn * (t.position - boreTip), turn * t.rotation);
                    pts = GunPoints(rig.transform, p.armsMaterial, body);
                    meshRoll = MirrorRoll(pts, bore, up, boreTip, out gapBest, out gapZero);
                    Debug.Log($"[Viewmodel] {p.id}: the fitted gun turned {-rolledFrom:0.0} deg about its bore onto the bone's upright; its mirror plane now reads {meshRoll:0.0} deg");
                }
            }

            // along the bore: the muzzle is the far end; the sights are the tops of the front and the middle
            float maxA = pts.Max(q => Vector3.Dot(q, bore)), minA = pts.Min(q => Vector3.Dot(q, bore)), len = maxA - minA;
            var tipPts = pts.Where(q => Vector3.Dot(q, bore) > maxA - 0.012f).ToList();
            Vector3 muzzlePos = tipPts.Aggregate(Vector3.zero, (a, b) => a + b) / tipPts.Count;
            Vector3 OnCentre(Vector3 q) => q - right * Vector3.Dot(q - muzzlePos, right);   // into the plane of symmetry
            // (the machine pistol's front post stands 19 cm behind its muzzle, behind the rail handguard: frontReach 0.45)
            var front = pts.Where(q => Vector3.Dot(q, bore) > maxA - len * p.frontReach).ToList();
            // the post: the highest point near the plane of symmetry. The highest point of all, put on that plane, was the
            // AK's protective ears (one each side of the post, taller than it): a phantom tip 6 mm over the post, 7 px
            // above it aimed, and the sight test found the post only when sway put it in the 3-6 px window under that
            // point (rework 2 integration: "the front post is not drawn under its tip")
            var onPlane = front.Where(q => Mathf.Abs(Vector3.Dot(q - muzzlePos, right)) < 0.0025f).ToList();
            Vector3 frontHigh = OnCentre(front.OrderByDescending(q => Vector3.Dot(q, up)).First());
            Vector3 frontSight = onPlane.Count > 0 ? OnCentre(onPlane.OrderByDescending(q => Vector3.Dot(q, up)).First()) : frontHigh;
            float postUnder = Vector3.Dot(frontHigh - frontSight, up);
            if (postUnder > 0.001f) Debug.Log($"[Viewmodel] {p.id}: the front post's tip stands {postUnder * 1000f:0.0} mm under the front sight's highest point (ears or a hood); aimed by the post");
            var mid = pts.Where(q => { float a = Vector3.Dot(q, bore); return a > minA + len * 0.35f && a < minA + len * 0.65f; }).ToList();
            Vector3 top = OnCentre(mid.Count > 0 ? mid.OrderByDescending(q => Vector3.Dot(q, up)).First() : frontSight);

            // A handgun is aimed along its sights: the eye on the line from the rear sight's top to the front sight's
            // top (the sight picture: the post level with the notch). Squared up along the bore instead, the Desert
            // Eagle's rear sight stood 2.5 cm over the eye line and hid its front post (sixth playtest: "its iron sights
            // don't sit in the middle"). The rear sight is the top of the rear 45% near the plane of symmetry (the
            // revolver's sits a third of the way along; its hammer spur is lower). Long guns keep the bore: their rear
            // 45% is the stock.
            Vector3 aimDir = bore;
            float sightToBore = 0f;
            Vector3 rearSight = top;
            string rearKind = "the bore";
            if (len < 0.4f || p.aimSights)
            {
                // the rear sight's opening, found by lines of sight to the front post (rework 2: the machine pistol was
                // aimed along its bore, 5 degrees off its sight line, and its tall rear sight hid the front post)
                var tris = GunTriangles(rig.transform, p.armsMaterial, body);
                rearSight = RearSightPoint(pts, tris, bore, up, right, muzzlePos, frontSight, minA, len, len < 0.4f ? 0.45f : 0.75f, out rearKind);
                // (rework 3, ninth playtest: "the pistol's iron sight is still crooked") both sights sat on the plane through
                // the muzzle across the gun's side axis, and that axis comes from the slide's travel in the fire clip, a
                // degree or two off the gun's own centre line: the line from the rear point to the front point ran beside
                // the notch, and aimed, the front post stood behind the rear sight's right ear (rw3t2, 4x zoom on the
                // picture: the post 4.7-6.0 px right of the rear sight's middle at 1280 on the three handguns, the notch
                // empty). Each sight is centred on its own part: the middle of the rear blade's top, the middle of the
                // post's tip.
                Vector3 r0 = rearSight, f0 = frontSight;
                rearSight = CentreOnPart(pts, rearSight, bore, up, right, 0.020f, 0.008f, 0.0025f);
                frontSight = CentreOnPart(pts, frontSight, bore, up, right, 0.006f, 0.010f, 0.0015f);
                Debug.Log($"[Viewmodel] {p.id}: sights centred on their parts: the rear point moved {Vector3.Dot(rearSight - r0, right) * 1000f:+0.0;-0.0} mm sideways, the front {Vector3.Dot(frontSight - f0, right) * 1000f:+0.0;-0.0} mm");
                if (p.aimSights) Debug.Log($"[Viewmodel] {p.id}: side profile on the plane of symmetry (mm above the bore line):{SightProfile(tris, bore, up, right, muzzlePos, minA, maxA)}");
                Vector3 line = (frontSight - rearSight).normalized;
                sightToBore = Vector3.SignedAngle(bore, line, right);
                if (Mathf.Abs(sightToBore) < 12f) aimDir = line;
                else Debug.LogError($"[Viewmodel] {p.id}: the sight line runs {sightToBore:0} deg to the bore; aiming along the bore");
            }
            // (rework 3, ninth playtest: "the pistol's iron sight is still crooked") aimed, the rear sight's top is level:
            // the gun's "up" (its mirror plane) left the revolver's blade 3.1 degrees and the .50's 1.4 off level on the
            // picture (4x zoom, rw3t2; the pistol's 0.0). The aim's up is taken square to the line across the blade's two
            // outer quarters' tops (a few degrees at most; logged)
            Vector3 aimUp = Vector3.ProjectOnPlane(up, aimDir).normalized;
            if (rearKind.StartsWith("notch"))
            {
                float bladeRoll = BladeRoll(pts, rearSight, bore, up, right);
                if (Mathf.Abs(bladeRoll) <= 5f)
                {
                    aimUp = Quaternion.AngleAxis(bladeRoll, aimDir) * aimUp;
                    Debug.Log($"[Viewmodel] {p.id}: the rear blade's top runs {bladeRoll:+0.0;-0.0} deg across; aimed, the gun turns so it is level");
                }
                else Debug.LogWarning($"[Viewmodel] {p.id}: the rear blade's top reads {bladeRoll:0.0} deg across (over 5: not used)");
            }
            var aimRot = Quaternion.LookRotation(aimDir, aimUp);

            var model = go.AddComponent<WeaponModel>();
            model.kind = def.model;
            model.muzzle = Anchor(body, "Muzzle", muzzlePos + bore * 0.01f, fwd);
            model.muzzleMount = Anchor(body, "MuzzleMount", muzzlePos, fwd);
            model.sightMount = Anchor(body, "SightMount", top, fwd);
            model.attachments = Anchor(body, "Attachments", body.position, body.rotation);
            model.sight = Anchor(go.transform, "Sight", frontSight, aimRot);   // rigid: aiming must not chase the clip
            model.hipOffset = p.hip;
            model.hipEuler = Vector3.zero;
            string placed = "the package's hold";
            var wrist = FindDeep(rig.transform, "Hand_R");
            Vector3 wristPos = wrist ? wrist.position : body.position;
            if (p.hipGrip != Vector3.zero)
            {
                // the gun placed at the hip, upright (rework 2: the hold canted the handguns 15 degrees and held them out at
                // arm's length, a tiny gun at the end of a long sleeve): the rig turns so the bore points along hipTurn
                // with the sights upright, and moves so the right wrist lands on hipGrip; the shoulders stay on the body.
                // (The first try placed the gun's body bone there: it sits 13 cm ahead of the wrist, so the wrist came to
                // 21 cm from the eye and the sleeve filled the lower right of the screen.)
                var want = Quaternion.Euler(-p.hipTurn.y, p.hipTurn.x, 0f);
                var turn = want * Quaternion.Inverse(fwd);
                model.hipEuler = turn.eulerAngles;
                model.hipOffset = p.hipGrip - turn * wristPos;
                placed = $"wrist at {p.hipGrip}, bore yaw {p.hipTurn.x:0} pitch {p.hipTurn.y:0}, upright";
            }
            model.oneHanded = true;                                              // no procedural left arm
            // aiming: the front sight on the view axis, at about the distance it is held at, and the gun squared up:
            // the bore along the view and the sights upright (the hip idles cant the pistols about 20 degrees)
            // (a long gun comes in to the shoulder; a handgun stays out at arm's length, or the glove fills the screen)
            // (handguns a little further than measured: aimed, the glove and the sleeve still filled the lower middle)
            model.adsDistance = Mathf.Max(0.2f, frontSight.z * (len < 0.4f ? 1.14f : 0.9f));
            // rework 2: the eye relief as data, the rear sight's distance from the eye (the machine pistol's rear sight
            // sat a few centimetres from the eye and filled the screen, eighth playtest)
            float sightSpan = Vector3.Dot(frontSight - rearSight, aimDir);
            if (p.adsRear > 0f) model.adsDistance = p.adsRear + Mathf.Max(0f, sightSpan);
            // handguns: placed by the wrist, the arms' reach (the rear sight sits 11-20 cm ahead of the wrist on these guns;
            // aimed at a set rear-sight distance, the revolver's wrist came to 10 cm from the eye and its sleeve filled
            // the lower half of the view)
            if (p.adsWrist > 0f) model.adsDistance = p.adsWrist + Vector3.Dot(frontSight - wristPos, aimDir);
            model.adsDistance += p.adsPush;
            model.adsEuler = Quaternion.Inverse(aimRot).eulerAngles;
            float boreOff = Vector3.Angle(bore, Vector3.forward);
            if (Mathf.Abs(cant) > 40f || boreOff > 35f)
                Debug.LogError($"[Viewmodel] {p.id}: the hold looks wrong (bore {boreOff:0} deg off the view, cant {cant:0} deg); check the measurement");
            // the visible gun must lie along the measured bore: the line from the top of its middle to the front sight
            // doesn't run steeply down the bore (the Desert Eagle, fitted 18 degrees nose-down in Blender, aimed with
            // the pistol's hidden slide while its own barrel pointed at the ground, 2026-11-29). A tall rear sight
            // tower gives a few degrees down on a sound gun (the SMG: 5), so the limit is 10.
            // (measured to the front sight's highest point, ears included, as it was calibrated: on the machine pistol the
            // top of the middle sits 2 cm behind the post, so the post's tip 3 mm under its ears read 14 degrees instead of 5
            // although the sight picture is aligned; rework 2 integration)
            Vector3 topToSight = frontHigh - top;
            float sightSlope = Mathf.Atan2(Vector3.Dot(topToSight, up), Mathf.Max(0.01f, Vector3.Dot(topToSight, bore))) * Mathf.Rad2Deg;
            if (sightSlope < -10f)
                Debug.LogError($"[Viewmodel] {p.id}: the sights run {-sightSlope:0} deg down the bore; the gun is pitched in the hands against its slide");
            // the visible gun stands upright in the plane the hold is measured in (the revolver was fitted 19 degrees
            // rolled about its barrel and aimed tilted, while every number read from the bone said upright)
            if (Mathf.Abs(meshRoll) > 3f)
                Debug.LogError($"[Viewmodel] {p.id}: the visible gun is rolled {meshRoll:0.0} deg about its bore against the bone it is aimed by; it will aim tilted (refit it: Tools/Blender/vm_assemble.py)");

            DressRenderers(p, rig);
            // every surface of a viewmodel is opaque (master plan GUN6): a transparent or alpha-clipped surface 30 cm from
            // the eye reads as a hole (the revolver's "transparent chambers", eighth playtest). Read what Unity set.
            foreach (var r in rig.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m && ((m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) || m.renderQueue >= 2450))
                        Debug.LogError($"[Viewmodel] {p.id}: {m.name} on {r.name} is transparent or alpha-clipped (queue {m.renderQueue}); a viewmodel's surfaces must be opaque");
            Transform crane = null, spin = null, gapAnchor = null;
            if (p.craneParts != null) BuildCrane(p, rig, body, bore, up, muzzlePos, out crane, out spin, out gapAnchor);

            // animation
            var animator = rig.GetComponent<Animator>() ?? rig.AddComponent<Animator>();
            animator.runtimeAnimatorController = MakeController(p, clips);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var vm = go.AddComponent<RiggedViewModel>();
            vm.animator = animator;
            vm.headCam = head;
            vm.hasDraw = clips.ContainsKey("Draw");
            vm.hasRun = clips.ContainsKey("Run");
            vm.hasWalk = clips.ContainsKey("Walk");
            vm.hasReloadEmpty = clips.ContainsKey("ReloadEmpty");
            vm.drawLength = vm.hasDraw ? clips["Draw"].length : 0f;
            vm.fireLength = clips["Fire"].length;
            vm.reloadLength = clips.TryGetValue("Reload", out var rl) ? rl.length : 1f;
            if (clips.TryGetValue("ReloadStart", out var rs) && clips.TryGetValue("ReloadShell", out var rsh) && clips.TryGetValue("ReloadEnd", out var re))
            {
                vm.shellStartLength = rs.length; vm.shellLength = rsh.length; vm.shellEndLength = re.length;
            }
            vm.reloadEmptyLength = vm.hasReloadEmpty ? clips["ReloadEmpty"].length : vm.reloadLength;
            vm.slideStart = slideStart;
            vm.sightSlope = sightSlope;
            vm.holdCant = cant;
            vm.meshRoll = meshRoll;
            // the grip-pose rule, as data per weapon (WPN003; seventh playtest: "the right hand holds too upright")
            var hold = MeasureHold(go.transform, rig.transform, p.armsMaterial, bore, p.hip);
            vm.wristBend = hold.wristBend;
            vm.knuckleRake = hold.knuckleRake;
            vm.forearmFromLowerRight = hold.fromLowerRight;
            vm.rakeRange = p.rake;
            vm.wristLimit = p.wristMax;
            vm.handInView = p.handInView;
            bool holdOk = hold.wristBend >= 0f && hold.wristBend <= p.wristMax && hold.knuckleRake >= p.rake.x - 0.5f && hold.knuckleRake <= p.rake.y + 0.5f && hold.fromLowerRight;
            if (p.handInView && !holdOk)
                Debug.LogError($"[Viewmodel] {p.id}: the grip pose breaks the rule ({hold.note}; allowed: wrist {p.wristMax:0} deg, knuckle line {p.rake.x:0}-{p.rake.y:0} deg, forearm from the lower right). Re-hold it with Tools/Blender/fp_hold.py");
            else Debug.Log($"[Viewmodel] {p.id}: grip pose {hold.note}{(p.handInView ? "" : " (the hand is never on screen: not checked)")}");
            // the front sight as the gun carries it: aiming locks it onto the rigid Sight (the idle clip drifts the gun
            // a few millimetres and a degree off the pose the aim was measured in, enough to slide the front post out
            // of the rear notch: the Desert Eagle's sights didn't line up, sixth playtest)
            vm.sightOnGun = Anchor(body, "SightOnGun", frontSight, aimRot);
            vm.rearSightOnGun = Anchor(body, "RearSightOnGun", rearSight, aimRot);
            vm.sightToBore = sightToBore;
            vm.crane = crane;
            vm.cylinder = spin;
            vm.cylinderGap = gapAnchor;
            // the revolver's cartridges (Tools/Blender/vm_rounds.py): the reload hides them from the dump to the loader
            vm.rounds = rig.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name.StartsWith("rounds_low"));
            if (p.craneParts != null && !vm.rounds) Debug.LogError($"[Viewmodel] {p.id}: no cartridges in the cylinder (rounds_low); its chambers will show through (rebuild with Tools/Blender/vm_assemble.py rounds=wheel_low)");
            vm.bodyArms = p.bodyArms;
            vm.aimHandsDown = p.aimHandsDown >= 0f ? p.aimHandsDown : p.adsWrist > 0f ? HandgunHandsDown : 0f;   // the handguns: the slide clear of the hands aimed
            vm.bodyShoulderR = p.shoulderR;
            vm.bodyShoulderL = p.shoulderL;
            vm.hipSupportShoulder = p.hipSupportShoulder;
            // the gun turns about the hand (the body bone sits in the grip), not the eye: a recoil or reload turn of
            // the rig about the camera swung the whole gun across the view
            vm.handPivot = go.transform.InverseTransformPoint(body.position);
            vm.reloadOnly = parked.ToArray();
            foreach (var r in parked) r.enabled = false;                          // shown by the reload clips
            ModelBuilder.SetLayerRecursive(go, Layers.Default);

            Vector3 sightOverBore = Quaternion.Inverse(fwd) * (frontSight - muzzlePos);
            Debug.Log($"[Viewmodel] {p.id}: turned {yaw:0} deg; gun {len:0.00} m long; muzzle {muzzlePos.z:0.00} m ahead, {muzzlePos.y:0.00} up, {muzzlePos.x:0.00} right; " +
                      $"bore from the slide in {travelClip ?? "none"} ({body.TransformVector(travel).magnitude * 100f:0.0} cm, starts at {slideStart:0.00}s), " +
                      $"held {boreOff:0.0} deg off the view, cant {cant:0.0} deg; visible gun's mirror plane {meshRoll:0.0} deg off the bone's (gap {gapBest * 1000f:0.00} mm, {gapZero * 1000f:0.00} mm unrolled); front sight {frontSight}, {sightOverBore.y * 100f:0.0} cm over the muzzle, sight line {sightSlope:0.0} deg to the bore, aimed along {(Mathf.Abs(sightToBore) > 0f ? $"the sights ({sightToBore:0.0} deg to the bore)" : "the bore")}; " +
                      $"rear sight: {rearKind}, {sightSpan * 100f:0.0} cm behind the front post; hip: {placed}; arms {(p.bodyArms ? "from the body's shoulders" : "the package's")}; " +
                      $"ADS distance {model.adsDistance:0.00} (rear sight {model.adsDistance - Mathf.Max(0f, sightSpan):0.00} m from the eye), turn {model.adsEuler}; shown only in reloads: {(parked.Count > 0 ? string.Join(", ", parked.Select(r => r.name)) : "none")}; clips {string.Join(", ", clips.Select(c => $"{c.Key} {c.Value.length:0.00}s"))}");
            return go;
        }

        /// <summary>Batch: rebuilds only the first-person viewmodels and the use arms, in place (the map keeps
        /// pointing at the same prefabs). -executeMethod ZS.EditorTools.ViewmodelImporter.Batch</summary>
        public static void Batch()
        {
            try
            {
                int n = RebuildAll();
                EditorApplication.Exit(n > 0 ? 0 : 1);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Rebuilds the textured weapon models, every viewmodel and the use arms; returns how many viewmodels
        /// were built (0 on a failure). The photo probe runs it before its photos in the same Unity session.</summary>
        public static int RebuildAll()
        {
            {
                var db = AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/_Project/Data/ItemDatabase.asset");
                if (!db) { Debug.LogError("[Viewmodel] no ItemDatabase"); return 0; }
                // the textured weapon models first (the melee arms hold the weapon's own prefab)
                foreach (var w in db.items.OfType<WeaponDefinition>())
                {
                    var spec = WeaponImporter.SpecFor(w.model);
                    if (spec == null || !spec.pbr) continue;
                    var im = WeaponImporter.TryBuild(w);
                    if (!im) { Debug.LogError($"[Viewmodel] batch: {w.id}'s textured model didn't build"); continue; }
                    im.gameObject.name = w.displayName;
                    w.modelPrefab = PrefabBaker.Save(im.gameObject, $"{PrefabBaker.PrefabDir}/Weapons/{w.id}.prefab", false);
                    EditorUtility.SetDirty(w);
                }
                int n = BuildAll(db.items.OfType<WeaponDefinition>());
                BuildUse(db.items.OfType<ConsumableDefinition>());
                AssetDatabase.SaveAssets();
                Debug.Log($"[Viewmodel] batch: {n} viewmodels rebuilt");
                return n;
            }
        }

        /// <summary>Builds every package's viewmodel and points its weapon at it. Returns how many were built.</summary>
        public static int BuildAll(IEnumerable<WeaponDefinition> weapons)
        {
            WeaponFxAssets.Ensure();                       // the blood decal and spray materials the hits use
            var byId = weapons.ToDictionary(w => w.id);
            int made = 0;
            foreach (var p in Packs)
            {
                if (!byId.TryGetValue(p.id, out var def)) { Debug.LogWarning($"[Viewmodel] no weapon '{p.id}'"); continue; }
                if (!File.Exists($"{Src}/{p.folder}/{p.fbx}")) { Debug.LogWarning($"[Viewmodel] {p.id}: package missing, keeps the procedural arms"); def.viewModelPrefab = null; continue; }
                var go = Build(p, def);
                if (!go) { def.viewModelPrefab = null; continue; }
                def.viewModelPrefab = PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Weapons/VM_{p.id}.prefab", false);
                EditorUtility.SetDirty(def);
                made++;
            }
            int melee = BuildMeleeAll(byId);              // MeleeImporter.cs
            Debug.Log($"[Viewmodel] {made} rigged gun viewmodels and {melee} melee and fist viewmodels built");
            return made + melee;
        }

        // ------------------------------------------------------------------ melee weapons and fists: MeleeImporter.cs
        // The melee, fists and use arms FBX files sit in the pistol package's folder so they share its arm textures.
        const string PistolFolder = "ccransh_Pistol_fbx";

        [System.Serializable] class ClipReport { public string name; public float length, hitTime; }
        [System.Serializable] class ArmReport { public ClipReport[] clips; }

        // ------------------------------------------------------------------ eating, drinking, bandaging
        // The same gloved arms in keyed poses (Tools/Blender/fp_melee/use.json): the item in the right fist to the mouth
        // and back, a bottle tipped up, the left forearm held across with a bandage wound round it.
        static readonly Dictionary<string, string> UseClips = new Dictionary<string, string>
            { { "Idle", "Idle" }, { "Eat", "Eat" }, { "Drink", "Drink" }, { "Pills", "Pills" }, { "Bandage", "Bandage" } };

        /// <summary>Builds VM_use and points every consumable at it. Null (and items used at once) if the FBX is missing.</summary>
        public static GameObject BuildUse(IEnumerable<ConsumableDefinition> items)
        {
            var list = items.ToList();
            const string fbx = "source/ArmUse.fbx", reportFile = "source/ArmUse.json";
            if (!File.Exists($"{Src}/{PistolFolder}/{fbx}"))
            {
                Debug.LogError($"[Viewmodel] use arms: {fbx} missing (Tools/Blender/fp_melee_retarget.py use.json); items are used at once");
                foreach (var c in list) { c.useViewModel = null; EditorUtility.SetDirty(c); }
                return null;
            }
            var pistol = Packs.First(x => x.id == "glock");
            var p = new Pack { id = "use", folder = PistolFolder, fbx = fbx, armsMaterial = "arms", clips = UseClips,
                               mats = new Dictionary<string, Mat> { { "arms", pistol.mats["arms"] } } };
            var asset = ImportModel(p, out var clips);
            if (!asset || !clips.ContainsKey("Idle")) { Debug.LogError("[Viewmodel] use arms: the FBX or its Idle didn't import"); return null; }
            var report = JsonUtility.FromJson<ArmReport>(File.ReadAllText($"{Src}/{PistolFolder}/{reportFile}"));

            var go = new GameObject("VM_use");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "Rig";
            rig.transform.SetParent(go.transform, false);
            foreach (var c in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var c in rig.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
            clips["Idle"].SampleAnimation(rig, 0f);
            var head = FindDeep(rig.transform, "Head_Cam");
            var shR = FindDeep(rig.transform, "UpArm_R");
            var shL = FindDeep(rig.transform, "UpArm_L");
            if (!head || !shR || !shL) { Debug.LogError("[Viewmodel] use arms: no Head_Cam or shoulders"); Object.DestroyImmediate(go); return null; }
            Vector3 face = Vector3.Cross(shR.position - shL.position, Vector3.up);
            face.y = 0f;
            rig.transform.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(face.normalized, Vector3.forward, Vector3.up), 0f) * rig.transform.rotation;
            rig.transform.position += go.transform.position - head.position;
            DressRenderers(p, rig);

            var animator = rig.GetComponent<Animator>() ?? rig.AddComponent<Animator>();
            animator.runtimeAnimatorController = MakeController(p, clips);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var ua = go.AddComponent<UseArms>();
            ua.animator = animator;
            ua.grip = FindDeep(rig.transform, "Grip_R");
            ua.gripUp = FindDeep(rig.transform, "GripUp_R");
            ua.gripFwd = FindDeep(rig.transform, "GripFwd_R");
            float Len(string k) => clips.TryGetValue(k, out var c) ? c.length : 0f;
            float Hit(string k) => report?.clips?.FirstOrDefault(c => c.name == k)?.hitTime ?? Len(k) * 0.3f;
            ua.eatLength = Len("Eat"); ua.drinkLength = Len("Drink"); ua.pillsLength = Len("Pills"); ua.bandageLength = Len("Bandage");
            ua.eatHit = Hit("Eat"); ua.drinkHit = Hit("Drink"); ua.pillsHit = Hit("Pills"); ua.bandageHit = Hit("Bandage");
            if (!ua.grip || !ua.gripUp || !ua.gripFwd) Debug.LogError("[Viewmodel] use arms: no grip markers in the right fist");
            ModelBuilder.SetLayerRecursive(go, Layers.Default);
            var prefab = PrefabBaker.Save(go, $"{PrefabBaker.PrefabDir}/Weapons/VM_use.prefab", false);
            foreach (var c in list) { c.useViewModel = prefab; EditorUtility.SetDirty(c); }
            Debug.Log($"[Viewmodel] use arms for {list.Count} items: eat {ua.eatLength:0.00}s (mouth at {ua.eatHit:0.00}), drink {ua.drinkLength:0.00}s ({ua.drinkHit:0.00}), " +
                      $"pills {ua.pillsLength:0.00}s ({ua.pillsHit:0.00}), bandage {ua.bandageLength:0.00}s ({ua.bandageHit:0.00})");
            return prefab;
        }
    }
}
