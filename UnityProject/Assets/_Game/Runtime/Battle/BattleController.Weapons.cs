// The weapons' fire (2026-11-29, the Polish Phase): wind-up, release, flight, impact, and the enemies' answer.
//
// What the player said of the first version: the attacks have no force, no speed and no machine at work; a bolt was
// a small ball that flew, a piercer's shot a flash, and nothing showed a crossbow being drawn or a shell bursting.
// The tactical camera sees a metre as 18 to 24 pixels and a unit as about 25, so everything here is sized for that
// eye, and everything is drawn to be seen over pale sandstone and white cloud:
//   a BODY of saturated colour that replaces what is behind it (alpha-blended: jade, amber, ice) - light added to
//   pale stone only makes paler stone, and the first try (additive everything, twice as bright) came out as white
//   dots (Evidence/Q168_wbolt_nobloom);
//   a LIGHT at the centre, small and short (additive, BeyondSight/ParticleAdd): the hot point of a flash, a spark's head;
//   shapes that keep their width on screen at any distance (BattleFx beams, rings and discs).
//
// The sequence of each shot, all of it on the rules' clock and none of it rule state:
//   wind-up   the rules know when a guard may fire next (GuardState.nextShotAt) and at whom (targetEnemyId). Over
//             the last third of a second before that the head draws back (TowerView.Charge): the ballista's string is
//             pulled, the repeater's muzzles light up, the frost instrument's crystal gathers motes.
//   release   the head snaps forward into its kick; a flash at the muzzle, sparks down the barrel, a puff of dust;
//             the string goes forward and the rail the bolt takes is shown for a blink.
//   flight    a shell that glows and trails smoke and light, a tracer with a tail of light, a shard of ice that sparkles.
//   impact    the rules settled the hit on the tick of the release; the view shows it when the shot lands: the burst
//             on the ground (a flash under it, two rings, light thrown outward, chips and dust), the field of frost a
//             chill leaves for as long as its slow lasts.
//   answer    the units hit by that one shot (the rules log them together) are shoved away from the shooter, swell for
//             a moment and flash; a piercer's bolt is seen to go on through the units behind the first.
// A unit that is slowed shows it without words: frost under its feet, ice settling on it.
// -bsWeapons0 is the fire of Q164 and before (SpawnGuardShot_Q164), for a side-by-side.
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        static readonly bool WeaponsOld = ShotRunner.Has("-bsWeapons0");
        BattleParticles _light;                 // additive: the hot centres (bodies go through _particles, alpha)
        readonly float[] _wind = new float[Battlefield.Slots.Length];         // each guard's wind-up, 0..1
        readonly bool[] _windOn = new bool[Battlefield.Slots.Length];         // ... and whether its wind-up is on (its sound is given once, as it begins)
        readonly float[] _stringPull = new float[Battlefield.Slots.Length];   // the ballista's string, eased (it snaps forward at the shot)
        readonly float[] _firedAt = new float[Battlefield.Slots.Length];      // Time.time of a guard's last shot
        readonly float[] _moteAt = new float[Battlefield.Slots.Length];       // wind-up: when motes were last given out
        readonly Renderer[] _towerGlowAt = new Renderer[Battlefield.Slots.Length];
        readonly Color[] _towerGlowBase = new Color[Battlefield.Slots.Length];
        MaterialPropertyBlock _towerBlock;
        readonly Dictionary<int, float> _frostAt = new Dictionary<int, float>();     // slowed units: when frost was last shown on them
        readonly Dictionary<int, float> _answerWait = new Dictionary<int, float>();  // units whose shot has landed and whose answer is due in a moment
        int _lightMax;                         // the most light particles alive at once, for the end-of-run line
        Material _shellBody, _shellCore, _tracerBody, _tracerCore, _shardBody, _shardCore;

        // The ballista's bow, in the head's frame (Tools/blender/model_twr_piercer.py: the limb tips 1.324 either side,
        // 0.84 ahead of the axle, the string between them). The string is drawn straight back towards the stock.
        static readonly Vector3 BowTipL = new Vector3(-1.324f, 0.02f, 0.839f), BowTipR = new Vector3(1.324f, 0.02f, 0.839f);
        const float StringDrawM = 0.62f;
        // How long before its shot a guard is seen to wind up.
        const float WindBoltS = 0.30f, WindPierceS = 0.42f, WindFrostS = 0.36f;

        // Bodies: saturated, in the colours they should have on screen (sRGB), turned into the linear values a vertex
        // colour and a material take (the particle system does not convert them; the pastel first version was pale
        // because its values were taken as linear and came out near white over the pale stone). Lights: additive,
        // near white, small.
        static readonly Color JadeBody = new Color(0.00f, 0.76f, 0.58f, 0.97f).linear;
        static readonly Color JadeLight = new Color(0.80f, 1.0f, 0.94f, 0.95f);
        static readonly Color GoldBody = new Color(1.0f, 0.60f, 0.08f, 0.97f).linear;
        static readonly Color GoldLight = new Color(1.0f, 0.93f, 0.72f, 0.95f);
        static readonly Color IceBody = new Color(0.46f, 0.82f, 1.0f, 0.97f).linear;
        static readonly Color IceLight = new Color(0.94f, 0.99f, 1.0f, 0.95f);
        static readonly Color Mist = new Color(0.62f, 0.86f, 1f, 0.42f).linear;
        static readonly Color White = new Color(1f, 1f, 1f, 0.95f);
        // The saturated colours of the rings and beams the overlay draws (they go in as sRGB, the overlay turns them).
        static readonly Color JadeLine = new Color(0.00f, 0.80f, 0.60f);
        static readonly Color GoldLine = new Color(1.0f, 0.64f, 0.12f);
        static readonly Color IceLine = new Color(0.52f, 0.86f, 1.0f);
        // The pressure wave under a shell's burst: a dark jade ring just outside the bright one, so that the burst
        // reads on pale stone (a bright line on a bright ground needs a shadow to be seen).
        static readonly Color JadeDark = new Color(0.00f, 0.20f, 0.16f);

        void EnsureWeapons()
        {
            if (_light != null) return;
            FirstUse.Mark("weapons:light");
            _light = new BattleParticles(_root, _cam, 900, true);
            Shader add = Shader.Find("BeyondSight/ParticleAdd");
            Shader body = BattleParticles.FindUnlitShader();
            if (body != null)
            {
                _shellBody = BodyOf(body, "ShellJade", JadeBody);
                _tracerBody = BodyOf(body, "TracerGold", GoldBody);
                _shardBody = BodyOf(body, "ShardIce", IceBody);
            }
            if (add != null)
            {
                _shellCore = LightOf(add, "ShellCore", JadeLight, 1.1f);
                _tracerCore = LightOf(add, "TracerCore", GoldLight, 1.1f);
                _shardCore = LightOf(add, "ShardCore", IceLight, 1.1f);
            }
            if (_shellBody == null) { _shellBody = _shotMat; _tracerBody = _pierceMat; _shardBody = _frostMat; }
            if (_towerBlock == null) _towerBlock = new MaterialPropertyBlock();
        }

        // A projectile's body: the plain unlit shader of the particles (found at run time, BattleParticles) with a
        // saturated tint, depth tested, so that it is hidden behind a tower and seen over pale stone.
        static Material BodyOf(Shader shader, string name, Color c)
        {
            var m = new Material(shader) { name = name, renderQueue = (int)RenderQueue.Transparent + 5 };
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetTexture("_MainTex", Texture2D.whiteTexture);
            return m;
        }

        // Its hot centre: additive light, a child of the pooled object, made once and switched with it.
        static Material LightOf(Shader shader, string name, Color c, float gain)
        {
            var m = new Material(shader) { name = name, renderQueue = (int)RenderQueue.Transparent + 6 };
            m.SetTexture("_MainTex", Texture2D.whiteTexture);
            m.SetColor("_Color", c);
            m.SetFloat("_Gain", gain);
            return m;
        }

        // The hot centre of a projectile (2026-11-29): a child of the pooled object, thinner and shorter than its
        // body, additive. Made the first time and kept; the old fire switches it off (SpawnShot).
        static void CoreOf(GameObject go, bool capsule, Material core)
        {
            var t = go.transform.Find("Core");
            GameObject child;
            if (t == null)
            {
                child = GameObject.CreatePrimitive(capsule ? PrimitiveType.Capsule : PrimitiveType.Sphere);
                child.name = "Core";
                Object.Destroy(child.GetComponent<Collider>());
                child.transform.SetParent(go.transform, false);
            }
            else child = t.gameObject;
            child.SetActive(true);
            child.GetComponent<Renderer>().sharedMaterial = core;
            child.transform.localPosition = Vector3.zero;
            child.transform.localScale = capsule ? new Vector3(0.40f, 0.85f, 0.40f) : Vector3.one * 0.42f;
        }

        // A flash: a body of the weapon's colour that goes out in `life`, and a point of white light inside it.
        void Flash(Vector3 at, Color body, float size, float life, float light = 0.35f)
        {
            _particles.Emit(at, Vector3.zero, body, size, life, 0f, 0f, 0f, size * 0.25f);
            if (light > 0f) _light.Emit(at, Vector3.zero, White, size * light, life * 0.7f, 0f, 0f, 0f, size * light * 0.2f);
        }

        // A spark: a streak of the weapon's colour, and the light at its head for the first third of its flight.
        void Spark(Vector3 at, Vector3 vel, Color body, float size, float life, float gravity = 0f, float drag = 0f, float stretch = 0.1f, bool light = true)
        {
            _particles.Emit(at, vel, body, size, life, gravity, drag, stretch, size * 0.3f);
            if (light) _light.Emit(at, vel, White, size * 0.8f, life * 0.3f, gravity, drag, stretch * 0.6f);
        }

        // ---------------------------------------------------------------- wind-up

        /// <summary>
        /// Called once a frame for each standing guard, after its head was aimed: how far it is into the wind-up of
        /// its next shot, read from the rules' clock, and what that looks like on this kind of tower.
        /// </summary>
        void UpdateWindup(int s, TowerView view, GuardState g, string kind)
        {
            if (view == null || WeaponsOld || g == null) return;
            bool target = g.targetEnemyId >= 0 && _rigs.TryGetValue(g.targetEnemyId, out var tr) && !tr.DeathStarted;
            float left = g.nextShotAt - _state.Time;
            float windS = kind == "piercer" ? WindPierceS : kind == "frost" ? WindFrostS : WindBoltS;
            float charge = target && left > 0f && left < windS ? 1f - left / windS : 0f;
            // The breath after a shot is no wind-up (the clock runs from the shot; the head is still kicking).
            if (Time.time - _firedAt[s] < 0.15f) charge = 0f;
            _wind[s] = charge;
            view.Charge = charge;
            // The sound of the wind-up, once as it begins (2026-11-29): the ballista's ratchet and creak, the frost
            // instrument's glass filling with light, the bolt tower's prime (SoundKit). It lasts as long as the wind-up.
            bool winding = charge > 0f;
            if (winding && !_windOn[s]) SndAt((kind == "piercer" ? "pierce" : kind) + "_wind", view.Muzzle, 1f);   // the tower's kind is "piercer", the sound pierce_wind (Q177_sound1xb: it was never asked for)
            _windOn[s] = winding;
            if (charge <= 0f && _stringPull[s] <= 0f) { SetTowerGlow(s, 0f); return; }
            EnsureWeapons();
            float t = Time.time;
            if (kind == "piercer")
            {
                // Drawn at the speed of the wind-up; let go at the shot, which is six times faster.
                _stringPull[s] = Mathf.MoveTowards(_stringPull[s], charge, (charge > _stringPull[s] ? 3f : 18f) * Time.deltaTime);
                return;
            }
            SetTowerGlow(s, charge);
            if (charge <= 0.03f) return;
            if (kind == "bolt")
            {
                // The two muzzles light up: a bead of jade that grows, with a point of light in it.
                for (int i = 0; i < 2; i++)
                {
                    Vector3 at = view.LocalToWorld(new Vector3(0.20f * (i == 0 ? -1f : 1f), 0.30f, 1.12f));
                    _particles.Emit(at, Vector3.zero, JadeBody, 0.25f + 0.65f * charge, 0.05f, 0f, 0f, 0f, 0.05f);
                    _light.Emit(at, Vector3.zero, JadeLight, 0.12f + 0.35f * charge, 0.05f);
                }
            }
            else if (t >= _moteAt[s])
            {
                // Frost gathers: two motes a moment, falling in towards the crystal from a ring round it.
                _moteAt[s] = t + 0.05f;
                Vector3 crystal = view.LocalToWorld(new Vector3(0f, 0.84f, 0f));
                for (int i = 0; i < 2; i++)
                {
                    Vector3 side = WeaponFx.Scatter(Vector3.up, 1.2f);
                    Vector3 from = crystal + side * 0.85f;
                    float life = 0.16f;
                    _particles.Emit(from, (crystal - from) / life, IceBody, 0.15f, life, 0f, 0f, 0.05f, 0.04f);
                }
            }
        }

        // The crystal of a tower (BS_JadeGlow, BS_FrostGlow): found once, its light raised with the wind-up.
        void FindTowerGlow(int s, Transform tower)
        {
            _towerGlowAt[s] = null;
            _towerGlowBase[s] = Color.black;
            if (tower == null) return;
            foreach (var r in tower.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.IndexOf("Glow", System.StringComparison.OrdinalIgnoreCase) >= 0 && m.HasProperty(CoreEmissionId))
                    {
                        _towerGlowAt[s] = r;
                        _towerGlowBase[s] = m.GetColor(CoreEmissionId);
                        return;
                    }
        }

        void SetTowerGlow(int s, float k)
        {
            var r = _towerGlowAt[s];
            if (r == null || _towerBlock == null) return;
            _towerBlock.SetColor(CoreEmissionId, _towerGlowBase[s] * (1f + 2.6f * k));
            r.SetPropertyBlock(_towerBlock);
        }

        // What the weapons hold in the world for as long as it is asked for again each frame (BattleFx.Flush drops it
        // otherwise): the ballista's string and its nocked bolt. Called from Update before the flush.
        void QueueWeaponOverlays()
        {
            if (WeaponsOld) return;
            for (int s = 0; s < _views.Length; s++)
            {
                var view = _views[s];
                if (view == null || view.Kind != "piercer") continue;
                float pull = _stringPull[s];
                if (pull <= 0.01f) continue;
                EnsureWeapons();
                float w = HudSkin.S;
                Vector3 nock = view.LocalToWorld(new Vector3(0f, 0.02f, 0.839f + StringDrawM * pull));
                // The string: a line of amber with a thread of white in it.
                _fx.Hold(view.LocalToWorld(BowTipL), nock, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.35f + 0.65f * pull), 3.2f * w);
                _fx.Hold(nock, view.LocalToWorld(BowTipR), new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.35f + 0.65f * pull), 3.2f * w);
                _fx.Hold(view.LocalToWorld(BowTipL), nock, new Color(1f, 0.95f, 0.80f, 0.30f + 0.60f * pull), 1.3f * w);
                _fx.Hold(nock, view.LocalToWorld(BowTipR), new Color(1f, 0.95f, 0.80f, 0.30f + 0.60f * pull), 1.3f * w);
                // The bolt on the stock, drawn back with the string.
                _fx.Hold(nock, view.LocalToWorld(new Vector3(0f, 0.20f, 0.839f + StringDrawM * pull + 2.1f)), new Color(0.95f, 0.66f, 0.22f, 0.60f + 0.40f * pull), 3.6f * w);
                _particles.Emit(nock, Vector3.zero, GoldBody, 0.18f + 0.55f * pull, 0.05f, 0f, 0f, 0f, 0.05f);
                _light.Emit(nock, Vector3.zero, GoldLight, 0.12f + 0.30f * pull, 0.05f);
            }
        }

        // ---------------------------------------------------------------- the shot

        // Fires one shot of the guard on `slot` at `enemyId`, and gives the shot back (the damage the rules settled is
        // written into it by the caller, for the number that rises from the unit when the shot lands).
        Shot SpawnGuardShot(int slot, int enemyId, string guardId)
        {
            _firedWeapon++;
            if (WeaponsOld) return null;
            EnsureWeapons();
            var rig = _rigs[enemyId];
            var view = _views[slot];
            Vector3 from = view != null ? view.Muzzle : TowerPos(slot) + Vector3.up * 1.4f;
            if (view != null) view.Fire();
            Vector3 to = rig.HitPoint;
            float d = Vector3.Distance(from, to);
            Vector3 dir = d > 1e-3f ? (to - from) / d : Vector3.forward;
            OpenFxGate(guardId == "piercer" ? "fxpierce" : guardId == "frost" ? "fxfrost" : "fxbolt", from, to);
            _firedAt[slot] = Time.time;
            if (view != null) view.Charge = 0f;
            _wind[slot] = 0f;
            var guard = _state.Guards[slot];
            int type = guard != null ? guard.type : 0;
            var def = _state.Config.guards[type];
            Shot shot;
            if (guardId == "piercer")
            {
                SndAt("pierce_fire", from);
                // A heavy bolt: an amber tracer with a tail of light, faster than the eye can follow the string that let it go.
                shot = SpawnShot(_tracerBody, from, to, Mathf.Clamp(d / 105f, 0.045f, 0.10f), enemyId, null, 0.22f, 1.8f);
                CoreOf(shot.go, true, _tracerCore);
                shot.kind = "pierce"; shot.dir = dir; shot.slot = slot;
                shot.onLand = () => PierceLands(shot);
                MuzzleBurst(from, dir, GoldBody, 1.5f);
                // The rail it took, shown for a blink: amber with a thread of white.
                _fx.Beam(from, to, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.55f), 3.2f * HudSkin.S, 0.17f);
                _fx.Beam(from, to, new Color(1f, 0.95f, 0.80f, 0.55f), 1.3f * HudSkin.S, 0.12f);
            }
            else if (guardId == "frost")
            {
                SndAt("frost_fire", from);
                shot = SpawnShot(_shardBody, from, to, Mathf.Clamp(d / 36f, 0.18f, 0.30f), enemyId, null, 0.40f);
                CoreOf(shot.go, false, _shardCore);
                shot.kind = "frost"; shot.dir = dir; shot.slot = slot;
                shot.arc = 0.30f;                              // floats up, then settles on the target
                shot.onLand = () => FrostLands(shot, def);
                MuzzleBurst(from, dir, IceBody, 1.1f);
            }
            else
            {
                SndAt("bolt_fire", from);
                float splash = def.aoeRadius * WorldMap.S;
                shot = SpawnShot(_shellBody, from, to, Mathf.Clamp(d / 30f, 0.20f, 0.28f), enemyId, null, 0.52f);
                CoreOf(shot.go, false, _shellCore);
                shot.kind = "bolt"; shot.dir = dir; shot.slot = slot;
                shot.arc = Mathf.Clamp(d * 0.12f, 0.5f, 1.8f);    // a lob: higher over a longer distance
                shot.splash = true; shot.splashR = splash;
                shot.onLand = () => BoltLands(shot, splash);
                MuzzleBurst(from, dir, JadeBody, 1.3f);
            }
            shot.frame = Time.frameCount;
            shot.prevPos = from;
            shot.groundY = rig.Position.y;      // where its burst lies: the pavement under the unit
            return shot;
        }

        // The number of the damage the rules settled on a unit, rising from it when the shot lands (2026-11-29). The
        // rules settled it on the tick of the fire; it is shown with the impact it belongs to. In the weapon's colour:
        // jade for the bolt, gold for the piercer, ice for the frost instrument. A small number: a unit is 25 pixels.
        void DamageNumber(int enemy, float dmg, string kind)
        {
            if (dmg <= 0f || WeaponsOld || !_rigs.TryGetValue(enemy, out var r) || r.go == null) return;
            Color ink = kind == "pierce" ? new Color(1f, 0.84f, 0.50f) : kind == "frost" ? new Color(0.80f, 0.94f, 1f) : new Color(0.86f, 1f, 0.90f);
            string text = dmg >= 19.95f ? Mathf.RoundToInt(dmg).ToString() : dmg.ToString("0.#");
            _fx.Note(r.HitPoint, text, ink, true);
        }

        // The flash at the muzzle: a burst of the weapon's colour with white at its heart, a jet down the barrel,
        // sparks thrown forward, a puff of dust.
        void MuzzleBurst(Vector3 at, Vector3 dir, Color body, float size)
        {
            Flash(at, body, 1.0f * size, 0.11f, 0.55f);
            _particles.Emit(at, dir * 9f, body, 0.5f * size, 0.14f, 0f, 5f, 0.14f, 0.1f);
            _light.Emit(at, dir * 10f, White, 0.28f * size, 0.07f, 0f, 6f, 0.14f);
            for (int i = 0; i < 9; i++)
                Spark(at, WeaponFx.Scatter(dir, 0.35f) * WeaponFx.Range(6f, 12f), body, 0.16f, WeaponFx.Range(0.12f, 0.20f), 4f, 2f, 0.10f);
            for (int i = 0; i < 3; i++)
                _particles.Emit(at, WeaponFx.Scatter(dir, 0.7f) * WeaponFx.Range(1.2f, 2.4f) + Vector3.up * 0.6f, WeaponFx.Dust, 0.42f * size, WeaponFx.Range(0.30f, 0.45f), -0.3f, 3f, 0f, 1.1f * size);
        }

        // What a shot in flight leaves, every frame it is drawn.
        void FlightFx(Shot s, Vector3 pos)
        {
            float w = HudSkin.S;
            Vector3 dir = pos - s.prevPos;
            dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : s.dir;
            s.prevPos = pos;
            float t = Time.time;
            if (s.kind == "core")
            {
                // The core's bolt (2026-11-30, BattleController.Core.cs): a tail of jade light with a thread of white, a
                // point of light at its head, and jade sparks that fall out of it behind. Nothing else is left along its
                // path (its trail is not asked for): the lance of the release already drew the line.
                _fx.Beam(pos - dir * 2.6f, pos, new Color(JadeLine.r, JadeLine.g, JadeLine.b, 0.95f), 6f * w, 0.10f);
                _fx.Beam(pos - dir * 1.8f, pos, new Color(1f, 0.98f, 0.92f, 0.92f), 2.2f * w, 0.10f);
                _light.Emit(pos, Vector3.zero, JadeLight, 0.7f, 0.05f);
                if (t >= s.nextTrail)
                {
                    s.nextTrail = t + 0.018f;
                    Spark(pos, -dir * WeaponFx.Range(1.2f, 2.2f) + WeaponFx.Scatter(Vector3.up, 1f) * 1.2f, JadeBody, 0.22f, WeaponFx.Range(0.22f, 0.32f), -0.5f, 2f, 0.08f);
                }
                return;
            }
            if (s.kind == "pierce")
            {
                // The tail of the tracer: three metres of amber with a thread of white, on screen five pixels wide.
                _fx.Beam(pos - dir * 3.2f, pos, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.95f), 5f * w, 0.08f);
                _fx.Beam(pos - dir * 2.4f, pos, new Color(1f, 0.95f, 0.80f, 0.90f), 1.8f * w, 0.08f);
                return;
            }
            Color body = s.kind == "bolt" ? JadeBody : IceBody;
            Color light = s.kind == "bolt" ? JadeLight : IceLight;
            // A halo of the weapon's colour round it, and a point of light: made anew every frame (each lives a blink).
            _particles.Emit(pos, Vector3.zero, new Color(body.r, body.g, body.b, 0.60f), s.kind == "bolt" ? 1.5f : 1.3f, 0.05f);
            _light.Emit(pos, Vector3.zero, light, 0.45f, 0.05f);
            if (t >= s.nextTrail)
            {
                s.nextTrail = t + (s.kind == "bolt" ? 0.016f : 0.03f);
                if (s.kind == "bolt")
                    Spark(pos, -dir * 3f + WeaponFx.Scatter(Vector3.up, 1f) * 0.6f, body, 0.40f, 0.20f, 0f, 2.5f, 0.12f);
                else
                {
                    Spark(pos + WeaponFx.Scatter(Vector3.up, 1f) * 0.25f, Vector3.up * 0.3f + WeaponFx.Scatter(Vector3.up, 1f) * 0.8f, body, 0.20f, 0.42f, -0.4f, 1.5f, 0.05f);
                    _particles.Emit(pos, Vector3.up * 0.2f, Mist, 0.5f, 0.40f, -0.2f, 2f, 0f, 1.2f);
                }
            }
            if (s.kind == "bolt" && t >= s.nextPuff)
            {
                s.nextPuff = t + 0.045f;
                _particles.Emit(pos, Vector3.up * 0.5f, new Color(WeaponFx.Dust.r, WeaponFx.Dust.g, WeaponFx.Dust.b, 0.42f), 0.5f, 0.45f, -0.15f, 2f, 0f, 1.0f);
            }
        }

        // ---------------------------------------------------------------- impacts

        // A shell lands: the ground under it lights up jade, two rings run out to the edge of its blast, light and
        // chips are thrown outward, dust rises. The units it caught answer in UpdateShots and LandAlso.
        void BoltLands(Shot s, float splash)
        {
            float w = HudSkin.S;
            Vector3 at = s.last, ground = new Vector3(at.x, s.groundY, at.z);
            // The blast's footprint on the ground: jade, then two rings run out to its edge with a dark one behind them.
            _fx.Disc(ground + Vector3.up * 0.06f, splash * 1.05f, new Color(JadeLine.r, JadeLine.g, JadeLine.b, 0.66f), 0.34f);
            _fx.Burst(ground, splash * 1.12f, new Color(JadeDark.r, JadeDark.g, JadeDark.b, 0.55f), 0.34f, 13f * w);
            _fx.Burst(ground, splash, new Color(JadeLine.r, JadeLine.g, JadeLine.b, 1f), 0.26f, 9f * w);
            _fx.Burst(ground, splash * 0.55f, new Color(1f, 1f, 1f, 0.85f), 0.18f, 4f * w);
            _fx.Burst(ground, splash * 1.3f, new Color(JadeLine.r, JadeLine.g, JadeLine.b, 0.40f), 0.55f, 4f * w);
            Flash(at, JadeBody, 2.4f, 0.15f, 0.30f);
            _particles.Emit(ground + Vector3.up * 0.3f, Vector3.zero, new Color(JadeBody.r, JadeBody.g, JadeBody.b, 0.75f), 2.2f, 0.26f, 0f, 0f, 0f, 0.4f);
            for (int i = 0; i < 16; i++)
            {
                Vector3 a = Flat(WeaponFx.Scatter(Vector3.up, 1f));
                Spark(ground + Vector3.up * 0.15f, a * WeaponFx.Range(7f, 12f) + Vector3.up * WeaponFx.Range(1.5f, 4f), JadeBody, 0.26f, WeaponFx.Range(0.28f, 0.42f), 9.8f, 1.2f, 0.14f, i < 6);
            }
            for (int i = 0; i < 12; i++)
            {
                Vector3 a = Flat(WeaponFx.Scatter(Vector3.up, 1f));
                _particles.Emit(ground + Vector3.up * 0.2f, a * WeaponFx.Range(2.5f, 5.5f) + Vector3.up * WeaponFx.Range(2f, 5f), WeaponFx.Chip, 0.20f, WeaponFx.Range(0.38f, 0.55f), 12f, 0.5f, 0.05f);
            }
            for (int i = 0; i < 5; i++)
            {
                Vector3 a = Flat(WeaponFx.Scatter(Vector3.up, 1f));
                _particles.Emit(ground + Vector3.up * 0.3f, a * WeaponFx.Range(0.6f, 1.6f) + Vector3.up * WeaponFx.Range(0.5f, 1.2f), WeaponFx.Dust, WeaponFx.Range(0.8f, 1.1f), WeaponFx.Range(0.45f, 0.65f), 0f, 3.5f, 0f, WeaponFx.Range(2.2f, 3.0f));
            }
            SndAt("hit_stone", ground);
        }

        // The first unit a piercer's bolt goes through: a sharp flash, sparks thrown back along the bolt's path, a
        // streak through it. The units behind (LandAlso) are shown the bolt going on.
        void PierceLands(Shot s)
        {
            Vector3 at = s.last, dir = s.dir;
            float w = HudSkin.S;
            Flash(at, GoldBody, 1.9f, 0.10f, 0.3f);
            _fx.Beam(at - dir * 2.4f, at + dir * 1.6f, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.90f), 4.5f * w, 0.12f);
            _fx.Beam(at - dir * 2.0f, at + dir * 1.3f, new Color(1f, 0.95f, 0.80f, 0.90f), 1.6f * w, 0.10f);
            Spark(at - dir * 0.5f, dir * 18f, GoldBody, 0.16f, 0.11f, 0f, 0f, 0.12f);
            for (int i = 0; i < 14; i++)
            {
                Vector3 v = WeaponFx.Scatter(-dir, 0.7f);
                v.y = Mathf.Abs(v.y) * 0.6f + 0.15f;
                Spark(at, v * WeaponFx.Range(7f, 13f), GoldBody, 0.17f, WeaponFx.Range(0.14f, 0.24f), 5f, 2f, 0.10f, i < 6);
            }
            SndAt("hit_metal", at);
        }

        // A shard of ice lands: a field of frost lies where the chill spreads (for as long as the slow lasts), a ring
        // runs out to its edge, cold mist rises, shards are thrown out flat.
        void FrostLands(Shot s, GuardDef def)
        {
            float w = HudSkin.S;
            Vector3 at = s.last, ground = new Vector3(at.x, s.groundY, at.z);
            float radius = Mathf.Max(1.2f, _state.Config.frostSplash * WorldMap.S);
            float last = Mathf.Max(1.2f, def.slowDurationS);
            // The field of frost, with a dark rim round it so that it reads on pale stone.
            _fx.Burst(ground, radius * 1.08f, new Color(0.06f, 0.26f, 0.46f, 0.62f), last * 0.8f, 12f * w);
            _fx.Disc(ground + Vector3.up * 0.05f, radius, new Color(0.36f, 0.76f, 1.0f, 0.78f), last);
            _fx.Disc(ground + Vector3.up * 0.07f, radius * 0.55f, new Color(IceLine.r, IceLine.g, IceLine.b, 0.62f), 0.40f);
            _fx.Burst(ground, radius, new Color(IceLine.r, IceLine.g, IceLine.b, 1f), 0.42f, 6f * w);
            Flash(at, IceBody, 2.0f, 0.13f, 0.3f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = WeaponFx.Scatter(Vector3.up, 1f);
                v = new Vector3(v.x, Mathf.Abs(v.y) * 0.4f + 0.1f, v.z);
                _particles.Emit(ground + Vector3.up * 0.2f, v * WeaponFx.Range(0.8f, 1.5f), Mist, WeaponFx.Range(0.7f, 1.0f), WeaponFx.Range(0.50f, 0.75f), -0.3f, 4f, 0f, WeaponFx.Range(2.0f, 2.8f));
            }
            for (int i = 0; i < 14; i++)
                Spark(at, WeaponFx.Scatter(Vector3.up, 1f) * WeaponFx.Range(0.6f, 2.0f), IceBody, 0.17f, WeaponFx.Range(0.45f, 0.75f), -0.6f, 2f, 0.05f, i < 5);
            for (int i = 0; i < 8; i++)
            {
                Vector3 a = Flat(WeaponFx.Scatter(Vector3.up, 1f));
                _particles.Emit(ground + Vector3.up * 0.2f, a * WeaponFx.Range(3f, 4.8f) + Vector3.up * WeaponFx.Range(0.8f, 1.8f), IceBody, 0.16f, 0.30f, 6f, 0.5f, 0.07f);
            }
            SndAt("hit_ice", at);
        }

        // The units the same shot hit after the first: shown one after another in the order the rules logged them, a
        // few hundredths apart, so that the eye sees the bolt go on and the chill spread.
        void LandAlso(Shot s)
        {
            Vector3 prev = s.last;
            for (int i = 0; i < s.also.Count; i++)
            {
                int enemy = s.also[i].enemy;
                float dmg = s.also[i].dmg;
                Vector3 from = prev;
                bool pierce = s.kind == "pierce", frost = s.kind == "frost" && s.alsoChill;
                float delay = 0.045f * (i + 1);
                if (_rigs.TryGetValue(enemy, out var now)) prev = now.HitPoint;
                _answerWait[enemy] = Time.time + delay + 0.08f;
                float w = HudSkin.S;
                _pending.Add(new Pending { at = Time.time + delay, run = () =>
                {
                    _answerWait.Remove(enemy);
                    if (!_rigs.TryGetValue(enemy, out var r)) return;
                    Vector3 at = r.HitPoint;
                    if (pierce)
                    {
                        // The bolt goes on: light runs from the last unit to this one and a shorter streak through it.
                        _fx.Beam(from, at, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.95f), 4.6f * w, 0.14f);
                        _fx.Beam(from, at, new Color(1f, 0.95f, 0.80f, 0.90f), 1.6f * w, 0.12f);
                        _fx.Beam(at - s.dir * 1.8f, at + s.dir * 1.2f, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.85f), 3.4f * w, 0.11f);
                        Flash(at, GoldBody, 1.4f, 0.09f, 0.3f);
                        for (int k = 0; k < 6; k++)
                        {
                            Vector3 v = WeaponFx.Scatter(-s.dir, 0.7f);
                            v.y = Mathf.Abs(v.y) * 0.6f + 0.15f;
                            Spark(at, v * WeaponFx.Range(6f, 10f), GoldBody, 0.15f, WeaponFx.Range(0.12f, 0.2f), 5f, 2f, 0.10f, k < 3);
                        }
                    }
                    else if (frost)
                    {
                        _fx.Beam(from, at, new Color(IceLine.r, IceLine.g, IceLine.b, 0.70f), 6f * w, 0.24f);
                        _fx.Disc(new Vector3(at.x, r.Position.y, at.z) + Vector3.up * 0.05f, 1.0f, new Color(IceLine.r, IceLine.g, IceLine.b, 0.50f), 1.0f);
                    }
                    // The unit answers where the shot came from: shoved away from the shooter, a flash, a swell; and
                    // the damage settled on it rises from it.
                    DamageNumber(enemy, dmg, s.kind);
                    if (!r.DeathStarted) { r.Flash(Time.time); r.Punch(s.from, frost ? 0.6f : 0.9f); }
                    if (_heldDeath.Remove(enemy) && !r.Killed) BeginGuardKill(r);
                } });
            }
        }

        // A unit that is slowed shows it: frost under its feet and ice settling on it, for as long as the slow lasts.
        void UpdateFrostMarks()
        {
            if (WeaponsOld) return;
            float t = Time.time;
            foreach (var kv in _rigs)
            {
                var v = kv.Value;
                if (!v.slowed || v.Hidden || v.DeathStarted || v.go == null) continue;
                if (!_frostAt.TryGetValue(kv.Key, out float next) || t < next) continue;
                _frostAt[kv.Key] = t + 0.16f;
                EnsureWeapons();
                Vector3 foot = v.Position, body = v.HitPoint;
                _fx.Disc(foot + Vector3.up * 0.04f, 0.52f * v.scale, new Color(0.36f, 0.76f, 1.0f, 0.80f), 0.55f);
                Spark(foot + new Vector3(0f, (body.y - foot.y) * WeaponFx.Range(0.15f, 1.0f), 0f) + Flat(WeaponFx.Scatter(Vector3.up, 1f)) * 0.25f * v.scale,
                    Vector3.up * 0.35f + WeaponFx.Scatter(Vector3.up, 1f) * 0.3f, IceBody, 0.14f, WeaponFx.Range(0.35f, 0.55f), -0.5f, 2f, 0.03f);
            }
            if (_frostAt.Count > 256) _frostAt.Clear();   // ids of units long gone
        }
    }
}
