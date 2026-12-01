using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>
    /// A loud, one-shot world event the player starts on purpose (remaster 2026-11-30): the funfair's pier gate,
    /// and any other section's marquee crescendo. Put it on the "Switch" object (a collider the player looks at).
    /// Hold E: a named part (a shutter, a gate) moves open over a few seconds, the named blocker's colliders and
    /// NavMesh obstacles switch off, an optional beacon switches on, a klaxon sounds and loud noise goes out through
    /// <see cref="NoiseSystem"/> for a while, so every zombie in range comes. <see cref="Started"/> lets the zombie
    /// director add its own pressure (a horde, specials) once it subscribes.
    /// Parts are found by name under <see cref="root"/> (the switch's parent when empty). Missing parts are skipped.
    /// </summary>
    public class CrescendoEvent : MonoBehaviour, IInteractable
    {
        /// <summary>Raised once when a crescendo starts (for the zombie director, music, HUD).</summary>
        public static event Action<CrescendoEvent> Started;
        /// <summary>Raised once when its noise ends.</summary>
        public static event Action<CrescendoEvent> Ended;

        [Header("Prompt")]
        public string eventName = "Crescendo";
        public string prompt = "Start it (it will be loud)";
        [Tooltip("Seconds E must be held: a two-step commit, never an accident")] public float holdTime = 1.5f;

        [Header("Parts, found by name under the root")]
        [Tooltip("Empty = this object's parent")] public Transform root;
        [Tooltip("The part that moves open, e.g. a shutter")] public string openPart = "Shutter";
        [Tooltip("Local offset the open part moves by")] public Vector3 openOffset = new Vector3(0f, 4.4f, 0f);
        public float openSeconds = 6f;
        [Tooltip("Its colliders and NavMesh obstacles switch off once the part is mostly open")] public string blockerName = "ShutterBlock";
        [Tooltip("Optional object switched on while it runs (lights, a beacon)")] public string beaconName = "Beacon";

        [Header("Noise")]
        [Tooltip("Director wave strength: 1 = about a day's rush in three waves, 2 = four bigger waves")] public float strength = 1f;
        [Tooltip("True: the blocker is a seal that switches ON as the part moves (a shutter coming down)")] public bool blockerSeals;
        [Tooltip("Only starts with a vehicle parked within vehicleRadius (e.g. a pump driven by a car)")] public bool needsVehicle;
        public float vehicleRadius = 7f;
        public string needsVehiclePrompt = "Reverse a vehicle into the bay";
        public float noiseRadius = 220f;
        public float noiseInterval = 1.5f;
        [Tooltip("Seconds of noise from the start")] public float noiseSeconds = 75f;
        public string klaxonClip = "crescendo_klaxon";   // rework 2 audio: a recorded industrial klaxon (was a car horn)
        public float klaxonInterval = 1.4f;
        public string motorClip = "crescendo_motor";     // a recorded shutter motor (was a bullet-on-metal impact)

        public bool Running { get; private set; }
        public bool Done { get; private set; }
        public float StartTime { get; private set; } = -1f;

        public string GetPrompt() => Running || Done ? null : (VehicleReady ? prompt : needsVehiclePrompt);
        public float HoldTime => holdTime;
        public bool CanInteract => !Running && !Done && VehicleReady;

        bool VehicleReady
        {
            get
            {
                if (!needsVehicle) return true;
                float r2 = vehicleRadius * vehicleRadius;
                foreach (var v in FindObjectsByType<Vehicle>(FindObjectsSortMode.None))
                    if (v && (v.transform.position - transform.position).sqrMagnitude <= r2) return true;
                return false;
            }
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!CanInteract) return;
            StartCoroutine(Run());
        }

        /// <summary>Starts the event without a player (tests, scripted sequences).</summary>
        public void Trigger()
        {
            if (CanInteract) StartCoroutine(Run());
        }

        Transform Root => root ? root : (transform.parent ? transform.parent : transform);

        Transform Find(string partName)
        {
            if (string.IsNullOrEmpty(partName)) return null;
            return FindDeep(Root, partName);
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, n);
                if (f) return f;
            }
            return null;
        }

        IEnumerator Run()
        {
            Running = true;
            StartTime = Time.time;
            try { Started?.Invoke(this); }
            catch (Exception e) { Debug.LogException(e); }

            var part = Find(openPart);
            var blocker = Find(blockerName);
            var beacon = Find(beaconName);
            if (beacon) beacon.gameObject.SetActive(true);
            Vector3 from = part ? part.localPosition : Vector3.zero, to = from + openOffset;
            bool unblocked = false;
            float t = 0f, nextNoise = 0f, nextKlaxon = 0f, nextMotor = 0f;
            float open = Mathf.Max(0.01f, openSeconds);
            Vector3 pos = transform.position;
            while (t < noiseSeconds || (part && t < open))
            {
                t += Time.deltaTime;
                if (part)
                {
                    float k = Mathf.Clamp01(t / open);
                    part.localPosition = Vector3.Lerp(from, to, k * k * (3f - 2f * k));
                    if (t < open && t >= nextMotor) { AudioFX.Play(motorClip, part.position, 0.8f, 0.6f, 0.1f, 60f); nextMotor = t + 0.35f; }
                }
                if (!unblocked && t >= open * 0.7f)
                {
                    unblocked = true;
                    if (blocker)
                    {
                        if (blockerSeals) blocker.gameObject.SetActive(true);
                        foreach (var c in blocker.GetComponentsInChildren<Collider>(true)) c.enabled = blockerSeals;
                        foreach (var o in blocker.GetComponentsInChildren<NavMeshObstacle>(true)) o.enabled = blockerSeals;
                    }
                }
                if (t < noiseSeconds && t >= nextNoise) { NoiseSystem.Emit(pos, noiseRadius); nextNoise = t + noiseInterval; }
                if (t < noiseSeconds && t >= nextKlaxon) { AudioFX.Play(klaxonClip, pos, 1f, 0.72f, 0.02f, noiseRadius); nextKlaxon = t + klaxonInterval; }
                yield return null;
            }
            if (beacon) beacon.gameObject.SetActive(false);
            Running = false;
            Done = true;
            try { Ended?.Invoke(this); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
