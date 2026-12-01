using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The inside of a real car for first-person driving (VEH005; fifth playtest: "make first-person driving possible;
    /// I should see it when I shift gear, press the gas, brake and clutch; a getting-in animation and turning the key").
    /// The car importer (CarImporter, from the Blender step's cockpit data) builds the parts and fills the fields:
    ///   - the steering wheel turns with the front wheels (about 6 times their angle, up to about 210 degrees);
    ///   - needles on the car's own dials show speed (mph), revs, fuel and temperature, with a little inertia, and
    ///     sweep to the end stops and back when the engine starts, as real clusters do;
    ///   - clutch, brake and gas pedals swing with the pedals the driver holds, the gear lever moves through its gate,
    ///     the key turns in the ignition;
    ///   - <see cref="DriverArms"/> puts the driver's gloved hands on the wheel, on the lever for a gear change and on
    ///     the key while starting.
    /// Getting in: the camera comes from where the player stood, past the driver's door, into the seat (0.9 s); a
    /// hand turns the key; the starter turns; the engine catches at <see cref="EngineAt"/>. Vehicle drives the timing.
    /// Presentation only: the drivetrain is untouched, except that the engine runs only once the key has turned.
    /// </summary>
    [DisallowMultipleComponent]
    public class Cockpit : MonoBehaviour
    {
        [Header("Set by the car importer")]
        [Tooltip("The driver's eyes; under the body pivot, so the head moves with the body's lean")]
        public Transform eye;
        [Tooltip("The steering wheel, its origin on the hub")]
        public Transform steer;
        [Tooltip("The steering column in the steering wheel's parent space, pointing at the driver")]
        public Vector3 steerAxis = Vector3.back;
        [Tooltip("The rim's outer edge from the column")]
        public float steerRadius = 0.19f;
        [Tooltip("Rework 3: the rim's tube, measured by the Blender step: the ring's centre in the steering wheel's own " +
                 "space, the radius of the tube's centre line and the tube's own radius (0: unknown, the outer edge is used)")]
        public Vector3 rimCentre;
        public float rimRadius, rimTube;

        /// <summary>The radius of the circle the hands hold: the tube's centre line.</summary>
        public float GripRadius => rimRadius > 0.05f ? rimRadius : steerRadius - 0.015f;
        /// <summary>The middle of the rim's ring, on the column (world).</summary>
        public Vector3 RimCentre => steer ? (rimRadius > 0.05f ? steer.TransformPoint(rimCentre) : steer.position) : transform.position;
        [Tooltip("Gear lever pivot (in the boot); its knob is where the hand goes")]
        public Transform lever, knob;
        [Tooltip("Ignition key; it turns about its local Z (into the lock)")]
        public Transform key;
        [Tooltip("Clutch, brake, gas: pivots at the top, the pads swing forward about the pivot's local X")]
        public Transform[] pedals = new Transform[3];
        public Needle[] needles = new Needle[0];
        [Tooltip("The driver sits on the right (UK cars)")]
        public bool rightHandDrive = true;
        [Tooltip("Dial end stops: mph and rpm")]
        public float maxMph = 160f, maxRpm = 7000f;
        [Tooltip("Soft fill for the cabin in the first-person view: daylight through the glass that the roof's shadow " +
                 "and the dark trim otherwise lose (the first in-game shots were nearly black); fades out at night")]
        public Light cabinLight;
        public float cabinLightIntensity = 0.9f;

        [System.Serializable]
        public class Needle
        {
            public string kind;          // speed, rpm, fuel, temp
            public Transform t;
            [Tooltip("The dial's face normal in the needle's parent space (towards the driver)")]
            public Vector3 axis;
            public Quaternion rest;      // pointing at twelve o'clock
            public float from = -130f, to = 130f;
            [System.NonSerialized] public float shown, vel;
        }

        /// <summary>Seconds of the getting-in sequence: the camera is in the seat, the hand reaches the key, the key
        /// turns, the starter runs, the engine catches.</summary>
        public const float SeatedAt = 0.9f, KeyAt = 1.15f, CrankAt = 1.3f, EngineAt = 1.75f, DoneAt = 2.1f;
        public const float SweepTime = 1.1f;

        /// <summary>Degrees the steering wheel shows (positive = turned right, clockwise for the driver).</summary>
        public float WheelAngle { get; private set; }
        /// <summary>0..1 how far each pedal is down: clutch, brake, gas.</summary>
        public readonly float[] pedalDown = new float[3];
        /// <summary>The lever's place in the gate, -1..1 across and back..forward.</summary>
        public Vector2 LeverShown => leverShown;
        public float KeyAngle { get; private set; }
        /// <summary>When the last gear change started (the hand goes to the lever), Time.time.</summary>
        public float ShiftStarted { get; private set; } = -9f;
        public DriverArms Arms { get; private set; }

        Quaternion steerRest, leverRest, keyRest;
        Quaternion[] pedalRest;
        Vector2 leverShown, leverVel;
        int lastGear;
        float temp;
        bool rested;

        void Awake() => Rest();

        void Rest()
        {
            if (rested) return;
            rested = true;
            if (steer) steerRest = steer.localRotation;
            if (lever) leverRest = lever.localRotation;
            if (key) keyRest = key.localRotation;
            pedalRest = new Quaternion[pedals.Length];
            for (int i = 0; i < pedals.Length; i++) pedalRest[i] = pedals[i] ? pedals[i].localRotation : Quaternion.identity;
        }

        /// <summary>Someone got in: the gear lever starts where the gearbox is; the arms are made the first time.</summary>
        public void Begin(Vehicle v)
        {
            Rest();
            lastGear = v.Gear;
            leverShown = Gate(v.Gear);
            temp = Mathf.Max(temp, 0.1f);
            foreach (var n in needles) { n.shown = 0f; n.vel = 0f; }
            if (!Arms) Arms = DriverArms.Create(this);
            if (Arms) Arms.gameObject.SetActive(true);
        }

        /// <summary>The driver got out: the arms go, the wheel and key come back.</summary>
        public void End()
        {
            if (Arms) Arms.gameObject.SetActive(false);
            if (cabinLight) cabinLight.enabled = false;
            if (steer) steer.localRotation = steerRest;
            if (key) key.localRotation = keyRest;
            KeyAngle = 0f;
            WheelAngle = 0f;
            for (int i = 0; i < pedals.Length; i++) { pedalDown[i] = 0f; if (pedals[i]) pedals[i].localRotation = pedalRest[i]; }
        }

        public void ShowArms(bool show) { if (Arms) Arms.SetVisible(show); }

        /// <summary>Where in the gate a gear sits: x -1 (1st/2nd), 0 (3rd/4th and neutral), 1 (5th/reverse);
        /// y 1 forward (odd gears), -1 back (even gears and reverse), 0 neutral.</summary>
        public static Vector2 Gate(int gear)
        {
            switch (gear)
            {
                case 1: return new Vector2(-1f, 1f);
                case 2: return new Vector2(-1f, -1f);
                case 3: return new Vector2(0f, 1f);
                case 4: return new Vector2(0f, -1f);
                case 5: return new Vector2(1f, 1f);
                case -1: return new Vector2(1f, -1f);
                default: return Vector2.zero;
            }
        }

        /// <summary>One frame of the cockpit. seq: seconds since the driver got in (negative once the sequence is over
        /// or skipped). throttle/brake 0..1, as the driver's feet hold them.</summary>
        public void Tick(Vehicle v, float dt, float seq, float throttle, float brake)
        {
            if (dt <= 0f) return;
            if (cabinLight)
            {
                float night = DayNightCycle.I ? DayNightCycle.I.NightFactor : 0f;
                // the courtesy light (remaster): the door is open while getting in, so the dome lamp glows warm and
                // fades as the door shuts; after that only the soft daylight fill
                float courtesy = seq >= 0f ? Mathf.Clamp01(1f - (seq - SeatedAt) / 0.6f) : 0f;
                cabinLight.enabled = v.InCockpit && (night < 0.97f || courtesy > 0.01f);
                cabinLight.intensity = cabinLightIntensity * (1f - night) + courtesy * 1.1f;
                cabinLight.color = Color.Lerp(new Color(1f, 0.96f, 0.9f), new Color(1f, 0.78f, 0.5f), courtesy);
            }
            bool starting = seq >= 0f && seq < EngineAt;
            bool running = !starting && !v.Stalled && !v.EngineDead && v.fuel > 0f;

            // ---- steering wheel: about 6x the front wheels' angle (keyboard steering eases it there)
            WheelAngle = Mathf.Clamp(v.WheelSteerShown * 6.2f, -210f, 210f);
            if (steer) steer.localRotation = Quaternion.AngleAxis(WheelAngle, steerAxis) * steerRest;

            // ---- pedals: the feet go down fast and come up a little slower
            float[] want = { v.ClutchPedal, brake, throttle };
            for (int i = 0; i < pedals.Length && i < 3; i++)
            {
                pedalDown[i] = Mathf.MoveTowards(pedalDown[i], Mathf.Clamp01(want[i]), dt * (want[i] > pedalDown[i] ? 9f : 6f));
                if (pedals[i]) pedals[i].localRotation = pedalRest[i] * Quaternion.Euler(-17f * pedalDown[i], 0f, 0f);
            }

            // ---- gear lever: across the gate, then along it, as a hand moves it
            if (v.Gear != lastGear) { lastGear = v.Gear; ShiftStarted = Time.time; }
            Vector2 target = Gate(v.Gear);
            leverShown = Vector2.SmoothDamp(leverShown, target, ref leverVel, 0.07f, Mathf.Infinity, dt);
            if (lever) lever.localRotation = leverRest * Quaternion.Euler(14f * leverShown.y, 0f, -12f * leverShown.x);

            // ---- key: turned to "start" while the starter runs, back to "on" once the engine catches
            float keyWant = seq >= 0f && seq >= KeyAt + 0.12f && seq < EngineAt ? 75f : seq < 0f || seq >= EngineAt ? 45f : 0f;
            KeyAngle = Mathf.MoveTowards(KeyAngle, keyWant, dt * 400f);
            if (key) key.localRotation = keyRest * Quaternion.Euler(0f, 0f, -KeyAngle);

            // ---- needles: the engine warms over a couple of minutes; a running engine sweeps them on start
            if (running) temp = Mathf.MoveTowards(temp, 0.5f, dt / 90f);
            float sweep = seq >= EngineAt && seq < EngineAt + SweepTime ? Mathf.Sin((seq - EngineAt) / SweepTime * Mathf.PI) : 0f;
            foreach (var n in needles)
            {
                if (!n.t) continue;
                float value;
                switch (n.kind)
                {
                    case "speed": value = v.Velocity.magnitude * 2.237f / maxMph; break;
                    case "rpm": value = v.Rpm / maxRpm; break;
                    case "fuel": value = starting && seq < KeyAt ? 0f : v.fuel; break;
                    case "temp": value = starting ? 0f : temp; break;
                    default: value = 0f; break;
                }
                value = Mathf.Max(Mathf.Clamp01(value), sweep);
                n.shown = Mathf.SmoothDamp(n.shown, value, ref n.vel, n.kind == "rpm" ? 0.05f : 0.12f, Mathf.Infinity, dt);
                n.t.localRotation = Quaternion.AngleAxis(Mathf.Lerp(n.from, n.to, n.shown), n.axis) * n.rest;
            }
        }

        // ------------------------------------------------------------------ places the hands go
        /// <summary>A point on the rim's tube centre line at a clock angle (degrees clockwise from twelve, as the driver
        /// sees it, the wheel's own turn added), with the rim's tangent there (clockwise) and the column axis (towards
        /// the driver). Rework 3: on the tube's centre line round the ring's centre; it was the outer edge round the
        /// pivot, which on the E39 sat 6 cm behind the rim.</summary>
        public void RimPoint(float clockDeg, out Vector3 point, out Vector3 tangent, out Vector3 axis)
        {
            Transform p = steer ? steer.parent : transform;
            axis = p.TransformDirection(steerAxis).normalized;
            Vector3 up = Vector3.ProjectOnPlane(transform.up, axis).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, axis).normalized;
            float a = (clockDeg + WheelAngle) * Mathf.Deg2Rad;
            Vector3 radial = right * Mathf.Sin(a) + up * Mathf.Cos(a);
            point = RimCentre + radial * GripRadius;
            tangent = right * Mathf.Cos(a) - up * Mathf.Sin(a);
        }

        /// <summary>The clock angle (as the driver sees it, 0 twelve, +90 three) of a point round the column.</summary>
        public float ClockOf(Vector3 world)
        {
            Transform p = steer ? steer.parent : transform;
            Vector3 axis = p.TransformDirection(steerAxis).normalized;
            Vector3 up = Vector3.ProjectOnPlane(transform.up, axis).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, axis).normalized;
            Vector3 d = world - RimCentre;
            return Mathf.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, up)) * Mathf.Rad2Deg;
        }
    }
}
