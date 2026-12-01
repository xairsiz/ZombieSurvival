using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools
{
    /// <summary>Renders review shots of the generated map and models into Logs/Shots (menu: Zombie Survival/Take Screenshots).</summary>
    public static class Screenshots
    {
        static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots"));

        public static void CaptureAll()
        {
            Directory.CreateDirectory(Dir);
            ShaderUtil.allowAsyncCompilation = false;
            var spawnT = MorristonBuilder.FirstSpawn ? MorristonBuilder.FirstSpawn : GameObject.Find("PlayerSpawn")?.transform;
            var spawn = spawnT ? spawnT.position : Vector3.zero;
            var fwd = spawnT ? spawnT.forward : Vector3.forward;
            // the very first render after a domain reload can have stale lighting/fog globals; throw it away
            Shot("00_warmup", spawn + Vector3.up * 1.66f, spawn + fwd * 30f, 68, 64, 36);
            File.Delete(Path.Combine(Dir, "00_warmup.png"));
            Shot("01_spawn_view", spawn + Vector3.up * 1.66f, spawn + Vector3.up * 1.4f + fwd * 30f, 68);
            if (spawnT) Shot("01b_safehouse", spawnT.TransformPoint(new Vector3(-1.6f, 1.7f, -1.0f)), spawnT.TransformPoint(new Vector3(1.2f, 0.9f, 2.6f)), 82);
            var street = MorristonBuilder.SpawnPoints != null && MorristonBuilder.SpawnPoints.Count > 1 ? MorristonBuilder.SpawnPoints[1] : null;
            if (street) Shot("01c_street", street.position + Vector3.up * 1.66f, street.position + Vector3.up * 1.4f + street.forward * 30f, 68);
            var safe = GameObject.Find("Safehouse");
            if (safe) Shot("01d_safehouse_front", safe.transform.position + safe.transform.forward * 9f + safe.transform.right * 3f + Vector3.up * 1.7f, safe.transform.position + Vector3.up * 2.2f, 64);
            Shot("02_town_aerial", G(-120, -300) + Vector3.up * 120f, G(60, -60), 55);
            Shot("03_aerial_north", G(260, 300) + Vector3.up * 110f, G(40, 0), 55);
            Landmark("04_tabernacle", "Tabernacle", 34f, 9f, 10f);
            Landmark("05_st_johns_cross", "Saint John", 40f, 14f, 6f);
            var terrace = FindStartsWith("Terrace_0");
            if (terrace) Shot("06_terraced_street", terrace.position + terrace.forward * 9f + terrace.right * 12f + Vector3.up * 1.7f, terrace.position + terrace.right * -6f + Vector3.up * 3f, 64);
            // one enterable house of each interior style (prefabs 01..04 are the four styles)
            for (int i = 1; i <= 4; i++)
            {
                var open = FindStartsWith($"Terrace_Open_0{i}");
                if (open) Shot($"07_house_interior_{i}", open.TransformPoint(new Vector3(-1.9f, 1.7f, -0.2f)), open.TransformPoint(new Vector3(1.2f, 0.8f, 3.4f)), 84);
            }
            var shop = FindStartsWith("Shop_");
            if (shop)
            {
                Shot("08_shops", shop.position + shop.forward * 10f + shop.right * 7f + Vector3.up * 1.8f, shop.position + Vector3.up * 3f, 64);
                Shot("08b_shop_floor", shop.TransformPoint(new Vector3(-2.2f, 1.7f, 5.2f)), shop.TransformPoint(new Vector3(1.0f, 0.9f, -1.5f)), 84);
                Shot("08c_shop_backroom", shop.TransformPoint(new Vector3(2.2f, 1.7f, -2.9f)), shop.TransformPoint(new Vector3(-1.6f, 0.8f, -5.2f)), 88);
            }
            foreach (var kind in new[] { "CAFE", "BARBER" })
            {
                var s2 = FindStartsWith("Shop_" + kind);
                if (s2) Shot("08d_shop_" + kind.ToLowerInvariant(), s2.TransformPoint(new Vector3(-2.2f, 1.7f, 5.2f)), s2.TransformPoint(new Vector3(1.0f, 0.9f, -1.0f)), 84);
            }
            var bung = FindStartsWith("Bungalow_");
            if (bung) Shot("17_bungalows", bung.position + bung.forward * 11f + bung.right * 8f + Vector3.up * 1.8f, bung.position + Vector3.up * 1.6f, 64);
            Region("18_petrol_station", "Region_Petrol Station", 24f, 9f);
            Region("19_trading_estate", "Region_Trading Estate", 42f, 22f);
            Region("20_scrapyard", "Region_Scrapyard", 32f, 16f);
            Region("21_allotments", "Region_Allotments", 26f, 12f);
            var unit = GameObject.Find("Trading Estate Unit 1");
            if (unit) Shot("19b_warehouse_inside", unit.transform.TransformPoint(new Vector3(-5f, 2.2f, 9f)), unit.transform.TransformPoint(new Vector3(3f, 1.0f, -6f)), 80);
            // a parked car that runs, seen from the pavement, and some graffiti up close
            var anyCar = Object.FindFirstObjectByType<Vehicle>();
            if (anyCar) Shot("22_car", anyCar.transform.position + anyCar.transform.right * 5.5f + anyCar.transform.forward * 3.5f + Vector3.up * 1.6f, anyCar.transform.position + Vector3.up * 0.7f, 55);
            Transform spray = null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name == "Graffiti" && t.GetComponent<MeshRenderer>()) { spray = t; break; }
            var tagged = FindStartsWith("Terrace_0");
            if (tagged) Shot("23_graffiti_street", tagged.position + tagged.forward * 7f + tagged.right * -8f + Vector3.up * 1.7f, tagged.position + tagged.right * 10f + Vector3.up * 1.6f, 60);
            Region("09_army_checkpoint", "Region_Army Checkpoint", 35f, 22f);
            Region("10_fire_station", "Region_Morriston Fire Station", 30f, 12f);
            Region("11_park", "Region_Morriston Park", 60f, 35f);
            // ground-level look at the swaying grass (needs to be close: grass draws within ~65 m)
            var parkGo = GameObject.Find("Region_Morriston Park");
            if (parkGo)
            {
                var pc = parkGo.transform.position;
                var eye = G(pc.x - 6f, pc.z - 6f) + Vector3.up * 1.6f;
                Shot("15_grass_closeup", eye, G(pc.x + 10f, pc.z + 10f) + Vector3.up * 0.6f, 62);
            }
            var wb = GameObject.Find("Workbench");
            if (wb) Shot("16_workbench", wb.transform.position + wb.transform.forward * 2.6f + Vector3.up * 1.7f, wb.transform.position + Vector3.up * 0.9f, 60);
            // rework 2 (MAP008): street-level views of the street kit and the set dressing, from the spots the
            // dressing pass marked (high street, terraces, main road, gutter, bags, poles and wires, shelter, pillar
            // box, signs, scaffolding, one of each story)
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("PhotoSpot_")) Shot(t.name.Substring("PhotoSpot_".Length), t.position, t.position + t.forward * 10f, 68);
            // the open world round the town: overview, tile transitions, roads into the sections, river and sea (W*.png)
            World.WorldBuilder.Photos();
            Gallery();
        }

        static Vector3 G(float x, float z)
        {
            // nine terrain tiles in the open world: sample the one under the point
            return new Vector3(x, World.WorldBuilder.GroundY(x, z), z);
        }

        static Transform FindStartsWith(string prefix)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith(prefix) && t.parent && t.parent.name == "Terraces") return t;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith(prefix)) return t;
            return null;
        }

        static void Landmark(string shot, string name, float dist, float height, float lookHeight)
        {
            var go = GameObject.Find(name);
            if (!go) return;
            var t = go.transform;
            Shot(shot, t.position + t.forward * dist + t.right * dist * 0.35f + Vector3.up * height, t.position + Vector3.up * lookHeight, 62);
        }

        static void Region(string shot, string name, float dist, float height)
        {
            var go = GameObject.Find(name);
            if (!go) return;
            var c = go.transform.position;
            var p = G(c.x, c.z);
            var cam = G(c.x + dist * 0.7f, c.z - dist * 0.7f);
            cam.y = Mathf.Max(cam.y, p.y) + height;
            Shot(shot, cam, p + Vector3.up * 2f, 60);
        }

        public static void Shot(string name, Vector3 pos, Vector3 target, float fov, int w = 1600, int h = 900)
        {
            var go = new GameObject("ShotCamera");
            var cam = go.AddComponent<Camera>();
            go.transform.position = pos;
            go.transform.LookAt(target);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = pos.y > 200f ? 9000f : 1500f;   // the world photos look across 3 km (aerials further)
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            Debug.Log("[Screenshots] " + name);
        }

        /// <summary>Lines up zombie variants, weapons and items somewhere quiet and photographs them.</summary>
        static void Gallery()
        {
            var temp = new List<GameObject>();
            Vector3 basePos = new Vector3(0, 300f, 0);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = basePos + new Vector3(0, -0.5f, 4f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            floor.GetComponent<Renderer>().sharedMaterial = MaterialLibrary.Toon(new Color(0.3f, 0.3f, 0.31f), 0f);
            temp.Add(floor);

            // zombies + a survivor
            var line = new GameObject("GalleryZombies");
            line.transform.position = basePos;
            temp.Add(line);
            // the actual zombie prefabs the game spawns, posed mid-stride from their own animation clips
            var lib = AssetDatabase.LoadAssetAtPath<ZombieLibrary>("Assets/_Project/Data/ZombieLibrary.asset");
            var picks = new List<GameObject>();
            if (lib)
            {
                void P(List<GameObject> l, int i) { if (l != null && l.Count > i && l[i]) picks.Add(l[i]); }
                P(lib.walkers, 0); P(lib.walkers, 3); P(lib.walkers, 6); P(lib.runners, 0); P(lib.blind, 0); P(lib.brutes, 0); P(lib.giants, 0);
                P(lib.police, 0); P(lib.soldiers, 0); P(lib.firefighters, 0); P(lib.crawlers, 0); P(lib.hounds, 0);
            }
            for (int i = 0; i < picks.Count; i++)
            {
                var z = (GameObject)PrefabUtility.InstantiatePrefab(picks[i]);
                z.transform.SetParent(line.transform, false);
                z.transform.localPosition = new Vector3(-8.2f + i * 1.5f, 0, picks[i].name.Contains("Crawler") ? -0.9f : 0f);
                z.transform.localRotation = Quaternion.Euler(0, 180 + (i - 5.5f) * 4f, 0);
                var drv = z.GetComponent<ZombieModelAnimator>();
                var anim = z.GetComponentInChildren<Animation>();
                if (drv && anim)
                {
                    string clipName = drv.crawling ? drv.death : picks[i].name.Contains("Runner") || picks[i].name.Contains("Hound") ? drv.run : drv.walk;
                    foreach (var c in AnimationUtility.GetAnimationClips(anim.gameObject))
                        if (c && c.name == clipName) { c.SampleAnimation(anim.gameObject, c.length * (drv.crawling ? 0.97f : 0.2f + 0.07f * i)); break; }
                    // the same skeleton reshaping and zombie posture the game applies every frame
                    if (drv.reshape) drv.Reshape();
                    if (drv.zombiePosture) drv.ApplyPosture(1f, 1.3f + i);
                }
                else if (z.GetComponent<ZombieMecanim>() is ZombieMecanim mec && mec.animator && mec.animator.runtimeAnimatorController)
                {
                    // Mixamo zombies (ZOM003): a frame of their crawl, run or slowest walk from their own controller
                    var clipsInCtrl = mec.animator.runtimeAnimatorController.animationClips;
                    string want = mec.crawling ? "Crawl" : picks[i].name.Contains("Runner") ? "RunZombie" : null;
                    AnimationClip pose = null;
                    foreach (var c in clipsInCtrl)
                        if (c && (want != null ? c.name == want : c.name.StartsWith("Walk"))) { pose = c; break; }
                    if (pose) pose.SampleAnimation(mec.animator.gameObject, pose.length * (0.2f + 0.07f * i));
                }
                else if (z.GetComponentInChildren<CharacterRig>() is CharacterRig rig)
                {
                    rig.armL.localRotation = Quaternion.Euler(-80, 0, -8);
                    rig.armR.localRotation = Quaternion.Euler(-70, 0, 8);
                }
            }
            var surv = new GameObject("Survivor");
            surv.transform.SetParent(line.transform, false);
            surv.transform.localPosition = new Vector3(7f, 0, 0.5f);
            surv.transform.localRotation = Quaternion.Euler(0, 200, 0);
            CharacterModelFactory.BuildSurvivor(surv.transform, 7);
            Shot("09_zombie_gallery", basePos + new Vector3(0.2f, 1.7f, -9.5f), basePos + new Vector3(0.2f, 1.0f, 0), 58);

            // weapons floating in a grid
            var db = AssetDatabase.LoadAssetAtPath<ItemDatabase>("Assets/_Project/Data/ItemDatabase.asset");
            var wbase = new Vector3(0, 420, 0);
            int n = 0;
            foreach (var w in db.Weapons)
            {
                if (w == db.fists) continue;
                var wm = WeaponModelFactory.Create(w);
                int col = n % 5, row = n / 5;
                wm.transform.position = wbase + new Vector3(-1.6f + col * 0.8f, 0.45f - row * 0.7f, 0);
                wm.transform.rotation = w.IsMelee ? Quaternion.Euler(0, 0, -30) : Quaternion.Euler(0, -90, 0);
                temp.Add(wm.gameObject);
                n++;
            }
            Shot("10_weapons", wbase + new Vector3(0, 0.1f, -3.2f), wbase + new Vector3(0, 0.1f, 0), 50);

            // modded AK + spiked bat close up
            var ak = db.Get<WeaponDefinition>("ak47");
            var bat = db.Get<WeaponDefinition>("baseball_bat");
            var stackAk = new ItemStack(ak);
            foreach (var id in new[] { "mod_reddot", "mod_suppressor", "mod_extmag" }) stackAk.mods.Add(db.Get<ModDefinition>(id));
            var akm = WeaponModelFactory.Create(ak, stackAk);
            akm.transform.position = wbase + new Vector3(-0.5f, 2f, 0);
            akm.transform.rotation = Quaternion.Euler(0, -90, 0);
            temp.Add(akm.gameObject);
            var stackBat = new ItemStack(bat);
            stackBat.mods.Add(db.Get<ModDefinition>("mod_nails"));
            stackBat.mods.Add(db.Get<ModDefinition>("mod_grip"));
            var batm = WeaponModelFactory.Create(bat, stackBat);
            batm.transform.position = wbase + new Vector3(0.6f, 1.6f, 0);
            batm.transform.rotation = Quaternion.Euler(0, 0, -25);
            temp.Add(batm.gameObject);
            Shot("11_modded_weapons", wbase + new Vector3(0, 2.05f, -1.7f), wbase + new Vector3(0, 2.0f, 0), 50);

            // items on the ground
            var ibase = basePos + new Vector3(0, 0, 8f);
            int k = 0;
            foreach (var it in db.items)
            {
                if (it is WeaponDefinition) continue;
                var vis = ItemModelFactory.Build(it);
                int col = k % 8, row = k / 8;
                vis.transform.position = ibase + new Vector3(-2.1f + col * 0.6f, 0, row * 0.6f);
                temp.Add(vis);
                k++;
            }
            Shot("12_items", ibase + new Vector3(0, 2.2f, -2.4f), ibase + new Vector3(0, 0, 1.2f), 55);

            // first person view model at hip + ADS
            foreach (var id in new[] { "ak47", "glock", "baseball_bat" })
            {
                var def = db.Get<WeaponDefinition>(id);
                var camPos = new Vector3(0, 460, 0);
                var camGo = new GameObject("VMcam");
                camGo.transform.position = camPos;
                var vm = WeaponModelFactory.Create(def);
                vm.transform.SetParent(camGo.transform, false);
                vm.transform.localPosition = vm.hipOffset;
                vm.transform.localRotation = Quaternion.Euler(vm.hipEuler);
                Shot("13_viewmodel_" + id, camPos, camPos + Vector3.forward * 5f, 68);
                if (def.IsFirearm)
                {
                    vm.transform.localRotation = Quaternion.identity;
                    vm.transform.localPosition = Vector3.zero;
                    Vector3 sightLocal = vm.transform.InverseTransformPoint(vm.sight.position);
                    vm.transform.localPosition = new Vector3(0, 0, vm.adsDistance) - sightLocal;
                    Shot("14_ads_" + id, camPos, camPos + Vector3.forward * 5f, def.adsFov);
                }
                Object.DestroyImmediate(camGo);
            }

            foreach (var g in temp) if (g) Object.DestroyImmediate(g);
        }
    }
}
