// One enemy on screen (v2, 2026-11-25). It reads what the rules report (position, charge, slow, hits) and poses
// the model around that. It never writes rule state.
//
// The models (Resources/Models/Enemies/CHR_*.fbx, Tools/blender/model_chr_enemies.py) are rigid mechanical
// puppets: every joint is an Empty with single-material meshes below it. Joints are found BY NAME and driven as
// world-space rotations of their rest pose, so nothing depends on how the FBX importer oriented a node.
//
//   Walk: the gait follows the distance travelled, and a foot that is down keeps its world position until it
//         lifts, so the feet do not slide whatever the frame rate or speed. A two-bone IK puts each ankle on the
//         ground line (three joints per leg: Thigh -> Shin -> Foot).
//   Attack: three phases on the rules' clock. The wind-up lasts exactly the rules' charge time (anticipation,
//         ease-in), the strike is a fast whip on the fire event, the recovery eases out.
//   Hit: a short flinch back with the flash. Death: a fall with the legs folding, then a sink.
// Each mesh is tinted from its own material's base colour (hit flash, frost) through a MaterialPropertyBlock;
// the shared BS_* materials are never copied or edited. Without a model a capsule stands in.
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed class EnemyRig
    {
        /// <summary>How one enemy type looks and moves. Ids are RulesConfig.enemies[i].id.</summary>
        public sealed class Look
        {
            public string id;
            public string prefab;        // Resources path; null = no model
            public Color capsule;        // stand-in colour while the model is missing
            public float capsuleScale;   // stand-in size (a Unity capsule is 2 m at scale 1)
            public float barHeight;      // metres above the pivot where the life bar sits
            public float hitHeight;      // metres above the pivot where shots land
            public float stride;         // metres of lane per full gait cycle
            public float lift = 0.12f;   // foot clearance in a step
            public float duty = 0.6f;    // share of the cycle a foot stands on the ground
            public float crouch = 0.05f; // the body sits this much lower than modelled, so knees are never straight
            public float windArm;        // weapon arm at the end of the wind-up, degrees (+ is back)
            public float hitArm;         // weapon arm right after the strike, degrees (- is forward)
            public bool quadruped, throws;
            public float lieLift;                // metres the fallen body rests above the ground (its own thickness)
            // 断界将, the Boss at the end of a run (2026-11-28). The defaults keep every minion as it was.
            public bool boss;                    // its blow goes through a turn of the wrist, and it falls for longer
            public float cadenceMin = 0.5f;      // gait cycles a second at the slowest walk (a giant takes slow steps)
            public float windWrist, hitWrist;    // the weapon's turn about the hand at the end of the wind-up / the strike
            public float fallLen = 1.5f;         // seconds a killed unit is kept: falling, lying, then sinking
            public float landAt = 0.5f;          // seconds until a killed unit has come down
            public float sinkAt = 1.15f;         // seconds until a killed unit begins to sink
            public float whip = 0.12f;           // seconds from the wind-up pose to the strike pose
            public float recover = 0.38f;        // seconds from the strike pose back to rest
        }

        public static readonly Look Runner = new Look
        {
            id = "runner", prefab = "Models/Enemies/CHR_Runner", capsule = new Color(0.36f, 0.78f, 0.74f),
            capsuleScale = 0.45f, barHeight = 1.65f, hitHeight = 0.8f, stride = 0.7f, lift = 0.09f, duty = 0.5f, crouch = 0.04f,
            quadruped = true, lieLift = 0.24f
        };
        public static readonly Look Armored = new Look
        {
            id = "armored", prefab = "Models/Enemies/CHR_Armored", capsule = new Color(0.52f, 0.46f, 0.40f),
            capsuleScale = 0.60f, barHeight = 2.15f, hitHeight = 1.15f, stride = 0.7f, duty = 0.64f, crouch = 0.10f,
            windArm = 150f, hitArm = -70f, lieLift = 0.44f
        };
        public static readonly Look Spearman = new Look
        {
            id = "spearman", prefab = "Models/Enemies/CHR_Spearman", capsule = new Color(0.62f, 0.30f, 0.26f),
            capsuleScale = 0.55f, barHeight = 2.0f, hitHeight = 1.1f, stride = 0.7f, crouch = 0.11f,
            windArm = 165f, hitArm = -95f, throws = true, lieLift = 0.26f
        };
        /// <summary>
        /// 断界将 (Tools/blender/model_chr_boss.py: 5.70 m to the spike's tip, 4.05 m across the pauldrons). It walks
        /// at 0.56 m/s, so with a stride of 2 m its gait runs at 0.28 cycles a second: a step every 1.8 seconds.
        /// Its blow is an overhead chop with a halberd held at the end of a long shaft, which needs the wrist: the arm
        /// comes up in front (-95, forward is negative) while the wrist turns the weapon back over the shoulder (+120),
        /// then the arm chops down (-25) and the wrist brings the blade to the ground in front (-85). The poses were
        /// checked in Evidence/art/CHR_Boss/r03 (pose renders).
        /// </summary>
        public static readonly Look Boss = new Look
        {
            id = "break_general", prefab = "Models/Enemies/CHR_Boss", capsule = new Color(0.15f, 0.85f, 0.90f),
            capsuleScale = 1.45f, barHeight = 6.6f, hitHeight = 3.9f, stride = 2.0f, lift = 0.22f, duty = 0.66f, crouch = 0.14f,
            windArm = -95f, hitArm = -25f, windWrist = 120f, hitWrist = -85f, lieLift = 0.9f,
            boss = true, cadenceMin = 0.1f, fallLen = 3.4f, landAt = 1.3f, sinkAt = 2.5f, whip = 0.24f, recover = 0.9f
        };
        static readonly Look Other = new Look
        {
            id = "other", prefab = null, capsule = new Color(0.78f, 0.56f, 0.30f),
            capsuleScale = 1.20f, barHeight = 2.6f, hitHeight = 1.2f, stride = 1.0f
        };

        public static Look LookFor(string typeId)
        {
            if (typeId == Runner.id) return Runner;
            if (typeId == Armored.id) return Armored;
            if (typeId == Spearman.id) return Spearman;
            if (typeId == Boss.id) return Boss;
            return Other;
        }

        // Killed by a guard: the knees buckle, it falls faster and faster, lands at LandAt, lies still, then sinks.
        public const float FallLen = 1.5f;
        public const float SinkLen = 0.25f;     // reached the core: shrinks into it
        const float SettleLen = 0.14f, FoldLen = 0.25f, SinkFall = 0.35f, TipDeg = 86f;
        const float FlashLen = 0.12f;
        // 断界将 comes out of a gate AHEAD of where the rules put it (the rules have it in the gate's opening, and a
        // model twice the height of the lintel must not be seen through the lintel), and slides back onto the rule
        // position while that moves on. 1.2 m and 3.4 s are the most and the shortest that keep it from ever stepping
        // backwards (its walk is 0.56 m/s). Visual only.
        const float EmergeM = 1.2f, EmergeLen = 3.4f;
        const float NudgeM = 0.18f;             // metres pushed back by a hit (visual only), decays at once
        static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly Color Frost = new Color(0.55f, 0.82f, 1f);
        static readonly HashSet<string> Missing = new HashSet<string>();
        // The model of each enemy type, loaded once. Every spawn used to call Resources.Load again (cheap after the
        // first time, but a lookup and a string key hash per enemy for nothing).
        static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();

        public readonly int id;
        public readonly Look look;
        public readonly GameObject go;         // root; its pivot is on the ground
        public readonly bool hasModel;
        public readonly float scale;           // -bsEnemyScale: visual only, the rules are untouched

        // Written by the adapter from rule state every frame.
        public float hpFrac = 1f;
        public int lane = -1;
        public bool slowed;
        public float windup;                   // 0..1 while the unit is charging an attack
        public float windupTotal = 0.35f;      // seconds the wind-up lasts (from the rules event)
        public int phase;                      // 断界将: 1 from 断界, 2 from 狂暴 (its core and cracks burn brighter)

        /// <summary>A foot came down (marching or stepping into stance). Small tier: a step sound, no effect.</summary>
        public event System.Action Footstep;

        public bool DeathStarted => deathAt >= 0f;
        public bool Killed => killed;
        public float DeathAge => deathAt < 0f ? -1f : Time.time - deathAt;
        // Hidden by the battle while a rift link carries the unit: the rules already have it on the exit lane. The
        // pose is still written every frame, so it comes out mid-stride.
        public bool Hidden => hidden;
        int _stepsSeen = -1;
        /// <summary>
        /// True on the frame a foot comes down - half a gait cycle since the last one - while the rig marches
        /// (2026-11-30: the step of 断界将, BattleController.BossStep). The first call only notes where the clock is.
        /// </summary>
        public bool StepLanded()
        {
            int n = (int)(cycle * 2f);
            bool landed = _stepsSeen >= 0 && n != _stepsSeen;
            _stepsSeen = n;
            return landed && marching;
        }
        public void SetVisible(bool on)
        {
            if (hidden == !on) return;
            hidden = !on;
            FirstUse.Mark(on ? "rig:shown again" : "rig:hidden");            // The first six switches of a rig that is in the battle log how long switching it off or on took: a unit
            // carried through a rift is switched off and on, and the first redirect of a battle was a slow frame. The
            // stand-ins of BattleController.Prewarm have ids below -900 and are not counted (a first version spent
            // the six on them).
            bool timed = FirstUse.On && id >= 0 && _switchesTimed < 6;
            if (FirstUse.On && id >= 0) _switchesTimed++;
            long t0 = timed ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            if (go != null) go.SetActive(on);
            if (timed)
                Debug.Log("[RIGSWITCH] " + (on ? "on " : "off") + " id=" + id + " type=" + look.id + " microseconds=" + (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000000L / System.Diagnostics.Stopwatch.Frequency);
        }
        static int _switchesTimed;
        public Vector3 Position => go.transform.position;
        public Vector3 BarPoint => go.transform.position + Vector3.up * look.barHeight * scale;
        public Vector3 HitPoint => go.transform.position + Vector3.up * look.hitHeight * scale;
        public bool HasSpear => spear != null;
        public Vector3 SpearTip => spearTip != null ? spearTip.position : HitPoint;
        /// <summary>The spear the figure holds (the model, from the hand), for the copy that is thrown (BattleController.ThrowSpear).</summary>
        public Transform SpearModel => spear;

        // Joints. `rest` is the world rotation at spawn with the root unrotated; `down` is the limb's downward axis.
        sealed class Joint
        {
            public Transform t;
            public Quaternion rest = Quaternion.identity;
            public Quaternion restLocal = Quaternion.identity;
            public Vector3 down = Vector3.down, restPos = Vector3.zero;
        }

        sealed class Leg
        {
            public Joint thigh, shin, foot;
            public Vector3 hip, rest;          // root space: the hip joint and the ankle joint
            public float upper, lower, offset, knee;
            public int partner;
            public bool swinging;
            public float swing, swingTime;
            public Vector3 plant, from, to;    // world: ground point under the ankle
        }

        readonly Joint body, armL, armR, weapon;   // weapon: 断界将's halberd, turned about the hand (its minions have none)
        readonly Transform spear, spearTip;
        readonly List<Leg> legs;
        readonly Renderer[] rends;
        readonly Color[] baseColors;
        readonly bool[] glow;                   // a renderer with a glowing material (BS_JadeGlow, BS_LanternGlow) ...
        readonly Color[] baseEmit;               // ... and the emission it was built with
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        bool tinted, appliedSlow, anyGlow;
        float appliedF = -1f;

        // Through a link piece by piece (2026-11-28). The models are machines made of parts, one renderer to a part:
        // drawn into a gate, a unit comes apart, the part nearest the opening first, and each part shrinks into it;
        // out of a gate, the parts fly out of the opening and take their places on the joints again. While that goes
        // on a part's transform is this class's, not its joint's (piecesOut); afterwards it is put back (RestorePieces).
        // Until Q140 the whole figure shrank and brightened in 0.10 s; -bsCarry1 draws that again.
        static readonly bool WholeCarry = BeyondSight.Boot.ShotRunner.Has("-bsCarry1");
        /// <summary>True when this rig goes through a link piece by piece (a model, and not -bsCarry1).</summary>
        public bool HasPieces => restPos != null && !WholeCarry;
        readonly Vector3[] restPos, restScale, pieceFrom, pieceOff, pieceAxis;
        readonly Quaternion[] restRot, pieceSpin;
        readonly float[] pieceK;                 // each part's own progress, 0..1 (also how far its colour has gone teal)
        readonly float[] pieceDist;              // its distance from the opening when the transit begins (the order)
        readonly int[] pieceRank;                // rank -> renderer: the order the parts go in
        int pieceCount;
        bool piecesOut;

        float cycle, lastTraveled = -1f, speed, cadence, poseW;   // gait clock, lane speed, cycles per second
        bool marching, placed, replant;
        float crouchNow;                    // extra body drop this frame: a planted foot was out of reach
        float flashUntil = -1f, nudge, flinch, strikeAt = -1f, lunge, deathAt = -1f, spearBackAt = -1f, emergeAt = -1f;
        bool killed;
        bool hidden;
        Vector3 lungeDir = Vector3.forward, ground = Vector3.zero, facing = Vector3.forward;

        public static EnemyRig Spawn(int id, string typeId, Transform parent, Material standIn, float scale)
        {
            var look = LookFor(typeId);
            FirstUse.Mark("enemy:" + look.id);
            var root = new GameObject("Enemy_" + id + "_" + look.id);
            root.transform.SetParent(parent, false);
            GameObject prefab = null;
            if (look.prefab != null && !Prefabs.TryGetValue(look.prefab, out prefab))
                Prefabs[look.prefab] = prefab = Resources.Load<GameObject>(look.prefab);
            if (prefab != null) Object.Instantiate(prefab, root.transform, false);
            else if (look.prefab != null && Missing.Add(look.prefab))
                Debug.LogWarning("[BATTLE] enemy model missing: Resources/" + look.prefab + " (capsule stands in)");
            if (prefab == null)
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(cap.GetComponent<Collider>());
                cap.transform.SetParent(root.transform, false);
                cap.transform.localPosition = Vector3.up * look.capsuleScale;
                cap.transform.localScale = Vector3.one * look.capsuleScale;
                cap.GetComponent<Renderer>().sharedMaterial = standIn;
            }
            return new EnemyRig(id, look, root, prefab != null, scale);
        }

        EnemyRig(int id, Look look, GameObject root, bool model, float scale)
        {
            this.id = id;
            this.look = look;
            go = root;
            hasModel = model;
            this.scale = scale;
            facing = root.transform.forward;
            ground = root.transform.position;
            rends = root.GetComponentsInChildren<Renderer>(true);
            baseColors = new Color[rends.Length];
            for (int i = 0; i < rends.Length; i++)
            {
                var m = rends[i].sharedMaterial;
                baseColors[i] = m != null && m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
            }
            if (!model)
            {
                if (rends.Length > 0) baseColors[0] = look.capsule;
                return;
            }
            // Where the model's parts sit on their joints before any pose (the prefab's own): a unit put back together
            // after a rift link (PlacePieces) is returned to these.
            restPos = new Vector3[rends.Length];
            restRot = new Quaternion[rends.Length];
            restScale = new Vector3[rends.Length];
            pieceFrom = new Vector3[rends.Length];
            pieceOff = new Vector3[rends.Length];
            pieceAxis = new Vector3[rends.Length];
            pieceSpin = new Quaternion[rends.Length];
            pieceK = new float[rends.Length];
            pieceDist = new float[rends.Length];
            pieceRank = new int[rends.Length];
            for (int i = 0; i < rends.Length; i++)
            {
                var tr = rends[i].transform;
                restPos[i] = tr.localPosition;
                restRot[i] = tr.localRotation;
                restScale[i] = tr.localScale;
            }
            glow = new bool[rends.Length];
            baseEmit = new Color[rends.Length];
            for (int i = 0; i < rends.Length; i++)
            {
                var m = rends[i].sharedMaterial;
                glow[i] = m != null && m.HasProperty(EmissionId) && m.name.IndexOf("Glow", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!glow[i]) continue;
                anyGlow = true;
                baseEmit[i] = m.GetColor(EmissionId);
            }

            var t = root.transform;
            body = JointOf(t, "Body");
            armL = JointOf(t, "ArmL");
            armR = JointOf(t, "ArmR");
            spear = look.throws ? FindDeep(t, "Spear") : null;
            spearTip = spear != null ? FindDeep(spear, "SpearTip") : null;
            weapon = look.boss ? JointOf(t, "Weapon") : null;

            string[] ids = look.quadruped ? new[] { "FL", "FR", "BL", "BR" } : new[] { "L", "R" };
            legs = new List<Leg>();
            for (int i = 0; i < ids.Length; i++)
            {
                var thigh = JointOf(t, "Thigh" + ids[i]);
                var shin = JointOf(t, "Shin" + ids[i]);
                var foot = JointOf(t, "Foot" + ids[i]);
                if (thigh == null || shin == null || foot == null) continue;
                // A limb turns about the axis the model really points along, hip -> knee -> ankle. It is measured
                // here instead of taken from the joint's own -Y: the import conversion turns the joints, so that
                // local axis is horizontal and using it swings every leg backwards.
                thigh.down = (shin.t.position - thigh.t.position).normalized;
                shin.down = (foot.t.position - shin.t.position).normalized;
                legs.Add(new Leg
                {
                    thigh = thigh, shin = shin, foot = foot,
                    hip = t.InverseTransformPoint(thigh.t.position),
                    rest = t.InverseTransformPoint(foot.t.position),
                    upper = Vector3.Distance(shin.t.position, thigh.t.position),
                    lower = Vector3.Distance(foot.t.position, shin.t.position),
                    offset = look.quadruped ? ((i == 0 || i == 3) ? 0f : 0.5f) : 0.5f * i,   // trot / opposite legs
                    knee = look.quadruped && i >= 2 ? -1f : 1f,                                 // rear legs of a crawler bend back
                    partner = look.quadruped ? (i + 1) % 2 + (i / 2) * 2 : 1 - i,
                    plant = foot.t.position,
                });
                // The modelled stance has the legs straight, so a step forward would be out of reach and the
                // foot would hover. The hips sit a little lower than that (the body and shoulders follow).
                thigh.t.localPosition = thigh.restPos - Vector3.up * look.crouch * scale;
            }
        }

        static Joint JointOf(Transform root, string name)
        {
            var t = FindDeep(root, name);
            if (t == null) return null;
            return new Joint
            {
                t = t, rest = t.rotation, restLocal = t.localRotation, down = t.TransformDirection(Vector3.down),
                restPos = t.localPosition
            };
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }

        // ---------------- set by the adapter ----------------

        /// <summary>Forget the lane position: the next March() does not count a step, and the feet move with the body (rift redirect).</summary>
        public void ResetTravel()
        {
            lastTraveled = -1f;
            replant = true;
        }

        /// <summary>Advance the gait clock by the lane distance covered since the last call.</summary>
        /// <summary>
        /// Advance the gait clock by the lane distance covered since the last call. A battle passes the rules'
        /// speed in metres per second: estimating it from frame deltas stutters there, because the lane distance
        /// only moves on simulation steps (zero frame after frame, then a jump), and feet land behind the body.
        /// </summary>
        public void March(float traveled, bool isMarching, float dt, float laneSpeed = -1f)
        {
            bool jumped = false;
            if (dt > 0f && lastTraveled >= 0f)
            {
                float d = traveled - lastTraveled;
                jumped = Mathf.Abs(d) >= 0.6f;
                if (!jumped && laneSpeed < 0f) speed = Mathf.Lerp(speed, d / dt, 0.3f);
            }
            lastTraveled = traveled;
            if (laneSpeed >= 0f) speed = jumped ? 0f : laneSpeed;
            if (jumped) replant = true;                          // a rift moved the unit: the feet come along
            marching = isMarching;
            cadence = marching ? Mathf.Clamp(speed / Mathf.Max(0.2f, look.stride), look.cadenceMin, 6f) : 0f;
            cycle = Mathf.Repeat(cycle + cadence * dt, 1f);
        }

        /// <summary>
        /// 断界将 has just come out of a gate: it is shown ahead of the rule position for a moment (EmergeM), with
        /// its feet under it and a flash. Called when it enters and when it breaks through to another gate.
        /// </summary>
        public void Emerge(float now)
        {
            emergeAt = now;
            replant = true;
            flashUntil = now + 0.45f;
        }

        // Through a rift link (the adapter writes these; Place draws them): see the note in Place.
        public float swallow;                 // 0..1 while the unit is drawn into the entry's opening
        public Vector3 swallowMouth;
        public float reform;                  // 1..0 while it steps out of the exit's opening
        public Vector3 reformMouth;
        public float reformAhead;             // metres ahead of the opening's foot that it comes down at, and walks off before it moves on
        Vector3 lastGround;
        bool hasLastGround;
        public const float ReformLen = 0.3f;  // seconds the way out of the opening takes

        /// <summary>
        /// It steps out of a link's exit: down from the opening (`mouth`, world) to the lane, `ahead` metres in front
        /// of the gate, where it stands until it has walked that distance off. The first step after the jump from
        /// the entry is not counted (until Q119 it was, and a jump of several metres along the lane cancelled the
        /// distance at once: the unit landed in the gate's frame again).
        /// </summary>
        public void ReformOut(Vector3 mouth, float ahead)
        {
            reform = 1f;
            reformMouth = mouth;
            reformAhead = ahead;
            hasLastGround = false;
        }

        // The parts of a unit going into a gate (swallow > 0) or coming out of one (reform > 0): called from Place while
        // that goes on. In: each part travels from where it stood to a point in the opening, turning as it goes, and
        // shrinks to nothing there. Out: each part starts in the opening and takes its place on its joint again.
        void PlacePieces(Vector3 mouth)
        {
            bool goingIn = swallow > 0f;
            float t = goingIn ? Mathf.Clamp01(swallow) : 1f - Mathf.Clamp01(reform);
            if (!piecesOut) BeginPieces(mouth, goingIn);
            for (int r = 0; r < pieceCount; r++)
            {
                int i = pieceRank[r];
                float s = pieceCount > 1 ? (float)r / (pieceCount - 1) : 0f;
                float k = Smooth(Mathf.Clamp01((t - 0.32f * s) / 0.68f));    // the part nearest the opening goes first; they follow close behind
                pieceK[i] = goingIn ? k : 1f - k;                          // its colour: the rift's as it goes in, its own again as it settles
                var tr = rends[i].transform;
                if (goingIn)
                {
                    tr.position = Vector3.Lerp(pieceFrom[i], mouth + pieceOff[i], k * k);   // gathers speed into the opening
                    tr.rotation = Quaternion.AngleAxis(170f * k, pieceAxis[i]) * pieceSpin[i];
                    tr.localScale = restScale[i] * Mathf.Max(0.01f, 1f - k);
                }
                else
                {
                    Transform par = tr.parent;
                    Vector3 nat = par != null ? par.TransformPoint(restPos[i]) : restPos[i];
                    Quaternion natQ = par != null ? par.rotation * restRot[i] : restRot[i];
                    float e = 1f - (1f - k) * (1f - k);                             // comes out fast and settles
                    tr.position = Vector3.Lerp(pieceFrom[i], nat, e);
                    tr.rotation = Quaternion.Slerp(pieceSpin[i], natQ, e);
                    tr.localScale = restScale[i] * Mathf.Max(0.01f, e);
                }
            }
            if (!goingIn && t >= 1f) RestorePieces();
        }

        void BeginPieces(Vector3 mouth, bool goingIn)
        {
            pieceCount = rends.Length;
            for (int i = 0; i < pieceCount; i++)
            {
                var tr = rends[i].transform;
                pieceRank[i] = i;
                pieceOff[i] = Jitter(i, 1) * 0.22f;                     // its own point in the opening
                pieceAxis[i] = Jitter(i, 2).normalized;
                pieceK[i] = 0f;
                if (goingIn)
                {
                    pieceFrom[i] = tr.position;                         // where it stands
                    pieceSpin[i] = tr.rotation;
                    pieceDist[i] = (pieceFrom[i] - mouth).magnitude;
                }
                else
                {
                    Transform par = tr.parent;
                    Vector3 nat = par != null ? par.TransformPoint(restPos[i]) : restPos[i];
                    pieceDist[i] = (nat - mouth).magnitude;
                    pieceFrom[i] = mouth + pieceOff[i];
                    pieceSpin[i] = Quaternion.AngleAxis(170f, pieceAxis[i]) * (par != null ? par.rotation * restRot[i] : restRot[i]);
                }
            }
            System.Array.Sort(pieceRank, (a, b) => pieceDist[a].CompareTo(pieceDist[b]));   // nearest to the opening first
            piecesOut = true;
        }

        // The parts are their joints' again.
        void RestorePieces()
        {
            for (int i = 0; i < rends.Length; i++)
            {
                var tr = rends[i].transform;
                tr.localPosition = restPos[i];
                tr.localRotation = restRot[i];
                tr.localScale = restScale[i];
                pieceK[i] = 0f;
            }
            piecesOut = false;
            appliedF = -1f;                 // tinted again next frame with the parts' own colours
        }

        // A repeatable pseudo-random vector in the unit cube about the origin, from an index and a salt.
        static Vector3 Jitter(int i, int salt)
        {
            float Frac(float v) => v - Mathf.Floor(v);
            return new Vector3(Frac(Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.5453f), Frac(Mathf.Sin(i * 39.3468f + salt * 11.135f) * 24634.6345f),
                               Frac(Mathf.Sin(i * 73.1562f + salt * 51.719f) * 12345.6789f)) * 2f - Vector3.one;
        }

        // At the forecourt (断界将, 2026-11-28): from the battle camera a Boss standing on the lane's last stretch is
        // half behind the core machine (Evidence/Q113_bossb/bosscore.png), so the adapter has it step up to the
        // core's side: `sideStep` (world metres, flat) is where, `sideStepOn` whether it stands there. Visual only.
        public Vector3 sideStep;
        public bool sideStepOn;
        float sideK;
        public const float SideStepLen = 0.8f;

        /// <summary>
        /// The surface under a world point, where a foot comes down (2026-11-28): on a stair the top of the step it
        /// is over, elsewhere the lane's height (WorldMap.SurfaceHeight). The body rides the pitch line
        /// (BattleController: WorldMap.LaneWorld), so on a stair the feet are up to half a step above or below it.
        /// Until Q130 this was the height of the nearest lane vertex: on a stair a step of the pitch line sampled
        /// every 0.8 m, so feet came down up to 0.3 m above the steps or through them. -bsFeetVertex keeps that, for
        /// a side-by-side.
        /// </summary>
        static readonly bool VertexFeet = BeyondSight.Boot.ShotRunner.Has("-bsFeetVertex");
        float GroundUnder(Vector3 world)
        {
            return VertexFeet ? WorldMap.NearestLaneHeight(new Vec2(world.x / WorldMap.S, world.z / WorldMap.S)) : WorldMap.SurfaceHeight(world);
        }

        public void Place(Vector3 lanePoint, Vector3 dir, float now, float dt)
        {
            ground = lanePoint;
            if (dir.sqrMagnitude > 1e-6f) facing = dir.normalized;
            lunge = Mathf.MoveTowards(lunge, 0f, 6f * dt);
            nudge = Mathf.MoveTowards(nudge, 0f, NudgeM * dt / 0.15f);
            flinch = Mathf.Max(0f, flinch - 6f * dt);
            Vector3 p = ground - facing * nudge + lungeDir * lunge;
            Quaternion yaw = Quaternion.LookRotation(facing);
            Quaternion q = yaw;
            float size = scale;
            float deathK = 0f;         // 0..1 how far the limbs have folded
            if (deathAt >= 0f)
            {
                float a = now - deathAt;
                if (killed)
                {
                    // A soldier goes down on its face, a crawler rolls onto its side. The turn follows gravity
                    // (slow at first), the body sags while it comes down and rests flat at its own thickness.
                    float f = Mathf.Clamp01(a / look.landAt);
                    float fall = f * f;
                    float settle = 0.04f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((a - look.landAt) / SettleLen));
                    q = yaw * Quaternion.AngleAxis(TipDeg * (fall - settle), look.quadruped ? Vector3.forward : Vector3.right);
                    float sag = look.quadruped ? 0.08f : -0.2f;
                    p.y += scale * (look.lieLift * fall + sag * fall * (1f - fall) * 4f);
                    float sink = Mathf.Clamp01((a - look.sinkAt) / SinkFall);
                    if (look.boss)
                    {
                        // A giant does not fit under the ground: it goes out like a flame, shrinking into its core.
                        float gone = Mathf.Clamp01((a - look.sinkAt) / (look.fallLen - look.sinkAt));
                        size *= Mathf.Max(0.01f, 1f - gone * gone);
                    }
                    else p.y -= 1.4f * sink * sink;
                    // A soldier's knees buckle and its legs straighten again as it comes down; a crawler tucks up.
                    deathK = look.quadruped ? Smooth(Mathf.Clamp01(a / FoldLen)) : Mathf.Sin(Mathf.PI * f);
                }
                else
                {
                    deathK = Mathf.Clamp01(a / SinkLen);
                    size *= Mathf.Max(0.01f, 1f - deathK);
                }
            }
            else if (emergeAt >= 0f)
            {
                float e = now - emergeAt;
                if (e >= EmergeLen) emergeAt = -1f;
                else p += facing * (EmergeM * scale * (1f - Smooth(e / EmergeLen)));
            }
            // A blow taken (2026-11-29, Punch): the body is shoved away from where the blow landed and swells for a
            // moment, then is back. A unit that is falling takes no shove.
            if (punchAt >= 0f)
            {
                float a = (now - punchAt) / PunchLen;
                if (a >= 1f) punchAt = -1f;
                else
                {
                    float shove = Mathf.Sin(a * Mathf.PI) * (1f - a) * punchK;
                    p += punchDir * (PunchM * scale * shove);
                    size *= 1f + 0.16f * shove;
                }
            }
            // At the forecourt it stands at the core's side (the adapter names the side and length: sideStep).
            if (sideK > 0f && deathAt < 0f) p += sideStep * Smooth(sideK);
            float sideWant = sideStepOn && deathAt < 0f ? 1f : 0f;
            if (sideK != sideWant)
            {
                sideK = Mathf.MoveTowards(sideK, sideWant, dt / SideStepLen);
                if (deathAt < 0f) replant = true;             // the feet come along: it is a sidestep, not a stride
            }
            // In and out of a rift link (2026-11-28). Swallow (0..1, written by the adapter): the unit is drawn into
            // the entry's opening, smaller and brighter as it goes, and is switched off there. Reform (1..0): it
            // steps out of the exit's opening the same way back, down onto the lane. The limbs keep their pose.
            // Out of the exit it comes down AHEAD of the opening (reformAhead metres, the adapter sets it): a unit
            // standing in a gate's frame is hidden by the frame from the battle camera (the first slow-motion
            // bursts, Evidence/Q117_slowa: nothing could be seen stepping out). It then walks that distance off
            // before it moves on: it lands, stands a moment, goes.
            bool inRift = swallow > 0f || reform > 0f;
            if (reformAhead > 0f)
            {
                p += facing * reformAhead;                 // also where it falls, if it is killed as it lands
                float step = hasLastGround ? Vector3.Dot(ground - lastGround, facing) : 0f;
                reformAhead = Mathf.Max(0f, reformAhead - step);
                if (deathAt < 0f) replant = true;          // set down and gathering itself: the feet come along, nothing strides
            }
            lastGround = ground;
            hasLastGround = true;
            // The parts move, not the figure (hasModel, not -bsCarry1): the figure stands where it is and comes apart.
            bool pieces = inRift && hasModel && !WholeCarry && restPos != null;
            Vector3 mouthW = swallow > 0f ? swallowMouth : reformMouth;
            if (inRift && !pieces)
            {
                float k = swallow > 0f ? swallow * swallow : reform * reform;
                Vector3 mouth = mouthW - Vector3.up * look.hitHeight * scale;
                if (swallow <= 0f) mouth += facing * reformAhead;      // it comes down where it will stand
                p = Vector3.Lerp(p, mouth, k);
                size *= Mathf.Max(swallow > 0f ? 0.02f : 0.08f, 1f - k);
                flashUntil = Mathf.Max(flashUntil, now + FlashLen * k);
            }
            go.transform.SetPositionAndRotation(p, q);
            go.transform.localScale = Vector3.one * size;
            if (pieces) PlacePieces(mouthW);
            else if (piecesOut) RestorePieces();
            if (inRift && swallow <= 0f) reform = Mathf.Max(0f, reform - dt / ReformLen);
            if (body == null) return;
            if (inRift) { Tint(now); return; }

            // ---- attack pose, on the rules' clock ----
            // w follows the charge (eased); after the strike the arm whips to the strike pose and eases back.
            poseW = Mathf.MoveTowards(poseW, windup, dt * 6f);
            // A new wind-up only shows its pose once the previous strike has fully recovered.
            if (strikeAt >= 0f && now - strikeAt > look.whip + look.recover && windup <= 0f) strikeAt = -1f;
            float armRAngle = 0f, armLAngle = 0f, pitch = 0f, twist = 0f, bodyY = -look.crouch * scale, wrist = 0f;
            float w = Smooth(poseW);
            // The free arm and the body: a minion draws its weapon arm back behind its head; the Boss raises its
            // halberd in front of it and lets the wrist turn the weapon back (Look.Boss).
            float armL0 = look.boss ? -25f : -15f, armL1 = look.boss ? -10f : -30f, pitch0 = look.boss ? -10f : -12f, twist0 = look.boss ? 0f : -22f;
            if (strikeAt < 0f)
            {
                armRAngle = look.windArm * w;
                armLAngle = armL0 * w;
                pitch = pitch0 * w;
                twist = twist0 * w;
                bodyY -= (look.boss ? 0.06f : 0.03f) * w;
                wrist = look.windWrist * w;
            }
            else
            {
                float s = now - strikeAt;
                if (s < look.whip)
                {
                    float a = EaseOut(s / look.whip);
                    armRAngle = Mathf.Lerp(look.windArm, look.hitArm, a);
                    armLAngle = Mathf.Lerp(armL0, armL1, a);
                    pitch = Mathf.Lerp(pitch0, 16f, a);
                    twist = Mathf.Lerp(twist0, 24f, a);
                    wrist = Mathf.Lerp(look.windWrist, look.hitWrist, a);
                }
                else
                {
                    float a = Smooth(Mathf.Clamp01((s - look.whip) / look.recover));
                    armRAngle = Mathf.Lerp(look.hitArm, 0f, a);      // follow-through eases back to rest
                    armLAngle = Mathf.Lerp(armL1, 0f, a);
                    pitch = Mathf.Lerp(16f, 0f, a);
                    twist = Mathf.Lerp(24f, 0f, a);
                    wrist = Mathf.Lerp(look.hitWrist, 0f, a);
                }
            }
            if (look.quadruped)
            {
                // A crawler rears back and pounces: the body does the acting, there are no arms.
                pitch = strikeAt < 0f ? -14f * w : pitch * 1.6f;
                bodyY -= strikeAt < 0f ? 0.05f * w : 0f;
            }
            pitch -= 9f * flinch;                                  // hit reaction: a short recoil
            if (deathK > 0f && killed)
            {
                // Going down: the arms come loose and the head drops.
                armRAngle = look.quadruped ? 0f : -35f * deathK;
                armLAngle = look.quadruped ? 0f : -45f * deathK;
                pitch = 10f * deathK;
                twist = 0f;
            }

            if (body.t != null)
            {
                float bob = marching ? 0.015f * scale * Mathf.Sin(cycle * Mathf.PI * 4f) : 0f;
                float fold = deathK > 0f && killed ? deathK : 0f;
                body.t.localRotation = Quaternion.AngleAxis(pitch + (look.quadruped ? -20f * fold : 0f), Vector3.right) *
                                       Quaternion.AngleAxis(twist, Vector3.up) * body.restLocal;
                body.t.localPosition = body.restPos + Vector3.up * (bodyY + bob - (look.quadruped ? 0.05f * fold : 0f));
            }
            if (armR != null && armR.t != null)
            {
                armR.t.rotation = yaw * Quaternion.AngleAxis(armRAngle, Vector3.right) * armR.rest;
                armR.t.localPosition = armR.restPos - Vector3.up * look.crouch * scale;
            }
            if (armL != null && armL.t != null)
            {
                armL.t.rotation = yaw * Quaternion.AngleAxis(armLAngle, Vector3.right) * armL.rest;
                armL.t.localPosition = armL.restPos - Vector3.up * look.crouch * scale;
            }
            // 断界将's wrist: the halberd turns about the hand with the arm's turn and with its own (one lateral axis).
            if (weapon != null && weapon.t != null)
                weapon.t.rotation = yaw * Quaternion.AngleAxis(armRAngle + wrist, Vector3.right) * weapon.rest;

            // ---- legs ----
            if (legs != null)
            {
                if (!placed || replant)
                {
                    // First placement, or the rules moved the unit in one step (a rift): the feet start under
                    // the body, not where the model was instantiated or where the unit was before.
                    foreach (var leg in legs)
                    {
                        leg.swinging = false;
                        leg.plant = go.transform.TransformPoint(leg.rest);
                        leg.plant.y = go.transform.position.y;
                    }
                    placed = true;
                    replant = false;
                }
                if (killed && deathAt >= 0f) FoldLegs(yaw, deathK);
                else
                {
                    Gait(dt, yaw);
                    // A planted foot out of reach (on a stair, at a fast pace) pulls the body down to it: the knees
                    // bend instead of the foot hanging in the air. It comes down at once and straightens slowly.
                    float need = 0f;
                    foreach (var leg in legs)
                    {
                        if (leg.swinging) continue;
                        Vector3 d = leg.plant - leg.thigh.t.position;
                        d.y += leg.rest.y * scale;
                        float h = new Vector2(d.x, d.z).magnitude, reach = (leg.upper + leg.lower) * 0.98f, v = -d.y;
                        if (v <= 0f || h >= reach) continue;
                        need = Mathf.Max(need, v - Mathf.Sqrt(reach * reach - h * h));
                    }
                    need = Mathf.Min(Mathf.Max(0f, need - 0.05f), (look.boss ? 0.6f : 0.3f) * scale);   // a giant's knees bend further on a stair
                    crouchNow = need > crouchNow ? Mathf.Lerp(crouchNow, need, 0.5f) : Mathf.MoveTowards(crouchNow, 0f, 3f * dt);
                    if (crouchNow > 0.001f) go.transform.position = p - Vector3.up * crouchNow;
                    foreach (var leg in legs) Solve(leg, yaw);
                }
            }
            if (spear != null && !spear.gameObject.activeSelf && now >= spearBackAt) spear.gameObject.SetActive(true);
            Tint(now);
        }

        public void Flash(float now)
        {
            flashUntil = now + FlashLen;
            flinch = 1f;
        }

        public void Nudge() => nudge = NudgeM;

        /// <summary>Hit within the last moments (about 1.8 s): its life bar is shown meanwhile (BattleController.DrawEnemyBars).</summary>
        public bool HurtRecently => flashUntil > Time.time - 1.8f + FlashLen;

        /// <summary>A white flash of the body for `seconds` from now (断界将 as it is struck down: BattleController.Boss); Flash(now) is the short one of a hit.</summary>
        public void FlashFor(float seconds) => flashUntil = Mathf.Max(flashUntil, Time.time + seconds);

        // A blow taken (2026-11-29): shoved away from `from` (where the blow landed) and made to swell a little, over
        // PunchLen; strength scales both. The rules have settled the hit already; this is the body answering it.
        float punchAt = -1f, punchK;
        Vector3 punchDir;
        public const float PunchLen = 0.22f, PunchM = 0.32f;
        public void Punch(Vector3 from, float strength = 1f)
        {
            if (deathAt >= 0f) return;
            Vector3 d = go.transform.position - from;
            d.y = 0f;
            punchDir = d.sqrMagnitude > 1e-4f ? d.normalized : -facing;
            punchK = strength;
            punchAt = Time.time;
        }

        /// <summary>The attack lands: a lunge toward the target (a crawler pounces farther than a thrower steps).</summary>
        public void Strike(Vector3 target, float now)
        {
            strikeAt = now;
            Vector3 d = target - go.transform.position;
            d.y = 0f;
            lungeDir = d.sqrMagnitude > 0.01f ? d.normalized : facing;
            lunge = look.quadruped ? 0.7f : look.throws ? 0.15f : look.boss ? 0.35f : 0.45f;
        }

        /// <summary>The spear left the hand: it is hidden until the thrower has "another one".</summary>
        public void HideSpear()
        {
            if (spear == null) return;
            spear.gameObject.SetActive(false);
            spearBackAt = Time.time + 0.5f;
        }

        public void BeginDeath(bool byGuard, float now)
        {
            if (deathAt >= 0f) return;
            killed = byGuard;
            deathAt = now;
            windup = 0f;
            reform = 0f;
            if (byGuard) flashUntil = now + 0.15f;
        }

        /// <summary>A dead rig is no longer placed with the enemies; this keeps its fall or shrink moving.</summary>
        public bool StepDeath(float now, float dt)
        {
            if (deathAt < 0f) return false;
            Place(ground, facing, now, dt);
            return now - deathAt >= (killed ? look.fallLen : SinkLen);
        }

        // Evidence: how far the legs are asked to reach. Above 1.0 the ankle cannot get there and the foot floats.
        static readonly Dictionary<string, float[]> Reach = new Dictionary<string, float[]>();

        void NoteReach(Leg leg, float asked)
        {
            if (!Reach.TryGetValue(look.id, out var s)) Reach[look.id] = s = new float[3];
            float reach = asked / Mathf.Max(0.01f, leg.upper + leg.lower);
            if (reach > s[0]) s[0] = reach;
            // "Floating" means the ankle is asked for further than 8% of a leg beyond reach.
            if (reach > 1.08f && !leg.swinging) s[marching ? 1 : 2] += 1f;
        }

        /// <summary>Per enemy type: the worst reach asked of a leg, and how many frames a planted foot was out of reach.</summary>
        public static string FeetStats()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in Reach)
                sb.Append(kv.Key).Append(":max=").Append(kv.Value[0].ToString("0.00"))
                  .Append(" floatWalk=").Append((int)kv.Value[1]).Append(" floatStand=").Append((int)kv.Value[2]);
            foreach (var kv in Tread)
                sb.Append(" [on stairs: feet down ").Append((int)kv.Value[2]).Append(" frames, off the step at most ").Append(kv.Value[0].ToString("0.00"))
                  .Append(" m, on average ").Append((kv.Value[1] / Mathf.Max(1f, kv.Value[2])).ToString("0.000")).Append(" m]");
            sb.Append("; ");
            return sb.ToString();
        }

        // Evidence (2026-11-28): how far a foot that is down is from the top of the step it stands on, on a stair.
        // Above a few centimetres the foot hangs in the air or is inside the step. { worst, sum, frames }
        static readonly Dictionary<string, float[]> Tread = new Dictionary<string, float[]>();
        void NoteTread(Leg leg)
        {
            if (lane < 0 || lastTraveled < 0f || !WorldMap.OnStair(lane, lastTraveled / WorldMap.S)) return;
            float err = Mathf.Abs(leg.plant.y - WorldMap.SurfaceHeight(leg.plant));
            if (!Tread.TryGetValue(look.id, out var s)) Tread[look.id] = s = new float[3];
            if (err > s[0]) s[0] = err;
            s[1] += err;
            s[2] += 1f;
        }

        /// <summary>Where the feet are relative to the hips, for evidence: "fwd" is along the facing, + = ahead.</summary>
        public string FeetReport()
        {
            if (legs == null || legs.Count == 0) return look.id + ":nolegs";
            var sb = new System.Text.StringBuilder(look.id);
            sb.Append(" march=").Append(marching ? 1 : 0).Append(" cad=").Append(cadence.ToString("0.00"));
            foreach (var leg in legs)
            {
                Vector3 d = leg.plant - leg.thigh.t.position;
                float fwd = Vector3.Dot(d, facing), side = Vector3.Dot(d, Vector3.Cross(Vector3.up, facing));
                sb.Append(' ').Append(leg.foot.t.name).Append('=').Append((fwd * 100f).ToString("+0;-0"))
                  .Append('/').Append((side * 100f).ToString("+0;-0"))
                  .Append('/').Append((d.y * 100f).ToString("+0;-0"))
                  .Append(leg.swinging ? "s" : "");
                // Out of reach: the ankle it is asked for is farther from the hip than the leg is long.
                Vector3 ankle = leg.plant;
                ankle.y += leg.rest.y * scale;
                if ((ankle - leg.thigh.t.position).magnitude > (leg.upper + leg.lower)) sb.Append('!');
            }
            return sb.ToString();
        }

        // ---------------- gait ----------------

        // Each foot that is down keeps its world position. When its swing window comes (and its partner foot is
        // down) it lifts and lands a stride ahead of where the hip will be, so stance feet never slide.
        void Gait(float dt, Quaternion yaw)
        {
            Vector3 fwd = facing;
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i];
                if (leg.swinging)
                {
                    leg.swing += dt / Mathf.Max(0.05f, leg.swingTime);
                    if (leg.swing >= 1f)
                    {
                        leg.swinging = false;
                        leg.plant = leg.to;
                        if (Footstep != null) Footstep();
                    }
                    continue;
                }
                Vector3 to = leg.plant;
                bool step = false;
                float window = 1f - look.duty;
                // A planted foot the body has pulled out of reach of catches up at once instead of dragging.
                Vector3 ankle = leg.plant;
                ankle.y += leg.rest.y * scale;
                bool stranded = (ankle - leg.thigh.t.position).magnitude > 0.98f * (leg.upper + leg.lower);
                if (marching && cadence > 0f && (stranded || Mathf.Repeat(cycle + leg.offset, 1f) < window))
                {
                    // Lands where the stance spot will be when the foot comes down: the body travels
                    // (1 - duty) x stride during the swing, so the foot ends its stance as far behind as it began ahead.
                    to = go.transform.TransformPoint(leg.rest) + fwd * (window * look.stride * scale);
                    to.y = GroundUnder(to);                     // on a stair the landing spot is higher than the body is now
                    step = true;
                }
                else if (!marching)
                {
                    // Standing: walk the feet back to their modelled stance, one foot at a time.
                    to = go.transform.TransformPoint(leg.rest);
                    to.y = GroundUnder(to);                     // on a stair the landing spot is higher than the body is now
                    if ((leg.plant - to).sqrMagnitude > 0.0016f * scale * scale) step = true;   // 4 cm
                }
                if (!step || (leg.partner < legs.Count && legs[leg.partner].swinging)) continue;
                leg.swinging = true;
                leg.swing = 0f;
                leg.from = leg.plant;
                leg.to = to;
                leg.swingTime = marching ? window / cadence : 0.22f;
            }
        }

        // Two-bone IK in the plane of travel: hip -> knee -> ankle. The knee bends to `leg.knee` (forward for a
        // soldier, backward for a crawler's rear legs).
        void Solve(Leg leg, Quaternion yaw)
        {
            Vector3 hip = leg.thigh.t.position;
            Vector3 foot = leg.plant;
            if (leg.swinging)
            {
                float s = Smooth(leg.swing);
                foot = Vector3.Lerp(leg.from, leg.to, s);
                foot.y = Mathf.Lerp(leg.from.y, leg.to.y, s) + look.lift * scale * Mathf.Sin(Mathf.PI * leg.swing);
            }
            foot.y += leg.rest.y * scale;
            Vector3 toAnkle = foot - hip;
            if (deathAt < 0f) NoteReach(leg, toAnkle.magnitude);
            if (deathAt < 0f && !leg.swinging) NoteTread(leg);
            float d = Mathf.Clamp(toAnkle.magnitude, 0.2f * (leg.upper + leg.lower), 0.98f * (leg.upper + leg.lower));
            Vector3 dir = toAnkle.sqrMagnitude > 1e-8f ? toAnkle.normalized : Vector3.down;
            float cosA = (leg.upper * leg.upper + d * d - leg.lower * leg.lower) / (2f * leg.upper * d);
            float a = Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f));
            Vector3 axis = Vector3.Cross(Vector3.up, facing);     // rotate about the lateral axis
            Vector3 thighDir = RotateAbout(dir, axis, -leg.knee * a);
            Vector3 knee = hip + thighDir * leg.upper;
            Vector3 shinDir = foot - knee;
            shinDir = shinDir.sqrMagnitude > 1e-8f ? shinDir.normalized : Vector3.down;
            leg.thigh.t.rotation = Quaternion.FromToRotation(leg.thigh.down, thighDir) * leg.thigh.rest;
            leg.shin.t.rotation = Quaternion.FromToRotation(leg.shin.down, shinDir) * leg.shin.rest;
            leg.foot.t.rotation = yaw * leg.foot.rest;           // the foot stays flat
        }

        // Death, killed by a guard. A crawler tucks its legs up under the shell as it rolls. A soldier's knees
        // buckle while it is going down (k rises and falls again), so it lands with its legs straight behind it.
        void FoldLegs(Quaternion yaw, float k)
        {
            float f = Smooth(k);
            foreach (var leg in legs)
            {
                leg.swinging = false;
                leg.plant = go.transform.TransformPoint(leg.rest);
                if (look.quadruped)
                {
                    leg.thigh.t.rotation = yaw * Quaternion.AngleAxis(-leg.knee * 70f * f, Vector3.forward) * leg.thigh.rest;
                    leg.shin.t.rotation = yaw * Quaternion.AngleAxis(leg.knee * 110f * f, Vector3.forward) * leg.shin.rest;
                }
                else
                {
                    leg.thigh.t.rotation = yaw * Quaternion.AngleAxis(-28f * f, Vector3.right) * leg.thigh.rest;
                    leg.shin.t.rotation = yaw * Quaternion.AngleAxis(60f * f, Vector3.right) * leg.shin.rest;
                }
                leg.foot.t.rotation = yaw * leg.foot.rest;
            }
        }

        static Vector3 RotateAbout(Vector3 v, Vector3 axis, float angle)   // Rodrigues
        {
            axis = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.right;
            return v * Mathf.Cos(angle) + Vector3.Cross(axis, v) * Mathf.Sin(angle) + axis * Vector3.Dot(axis, v) * (1f - Mathf.Cos(angle));
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        static float EaseOut(float x)
        {
            return 1f - (1f - Mathf.Clamp01(x)) * (1f - Mathf.Clamp01(x));
        }

        void Tint(float now)
        {
            float f = Mathf.Clamp01((flashUntil - now) / FlashLen);
            // 狂暴 pulses its glow every frame, so then nothing is left as it was drawn.
            if (tinted && Mathf.Approximately(f, appliedF) && slowed == appliedSlow && !piecesOut && !(anyGlow && phase >= 2)) return;
            tinted = true;
            appliedF = f;
            appliedSlow = slowed;
            for (int i = 0; i < rends.Length; i++)
            {
                Color b = baseColors[i];
                if (slowed) b = new Color(b.r * Frost.r, b.g * Frost.g, b.b * Frost.b);
                // The model flashes by over-brightening its own albedo; the capsule stand-in is lerped to white.
                Color want = hasModel ? new Color(b.r * (1f + 1.8f * f), b.g * (1f + 1.8f * f), b.b * (1f + 1.8f * f)) : Color.Lerp(b, Color.white, 0.85f * f);
                // A part on its way through a link goes the colour of the rift as it goes.
                if (piecesOut) want = Color.Lerp(want, BattleFx.Teal, 0.85f * pieceK[i]);
                mpb.SetColor(ColorId, want);
                if (glow != null)
                {
                    // The glowing parts (断界将's rift core, the cracks in its armour, its eyes): 狂暴 makes them burn
                    // and pulse; a flash lights them too. A material without the emission keyword ignores the value.
                    Color e = Color.black;
                    if (glow[i])
                    {
                        float k = (phase >= 2 ? 2.2f + 0.8f * Mathf.Sin(now * 11f) : phase == 1 ? 1.4f : 1f) * (1f + 2.5f * f);
                        e = baseEmit[i] * k;
                    }
                    mpb.SetColor(EmissionId, e);
                }
                rends[i].SetPropertyBlock(mpb);
            }
        }
    }
}
