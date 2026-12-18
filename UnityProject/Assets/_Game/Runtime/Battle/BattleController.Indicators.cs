using BeyondSight.Boot;
using BeyondSight.Spatial;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        // Scene-space, collider-free. Rank in a fixed buffer so a crowd can't flood either eye.
        struct Readout
        {
            public float priority, life, width, distance;
            public Vector3 point;
            public Material ink;
            public bool alarm;
        }

        readonly Readout[] _readouts = new Readout[7];
        readonly LineRenderer[] _strips = new LineRenderer[15];
        Material _dark, _red, _ice, _mint, _amber;
        int _shown;

        LineRenderer Strip(int index, Material ink, float width, int count)
        {
            var line = _strips[index];
            if (line == null)
            {
                line = _strips[index] = new GameObject("Tactical indicator").AddComponent<LineRenderer>();
                line.transform.SetParent(_root, false);
                line.useWorldSpace = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            line.enabled = true;
            line.sharedMaterial = ink;
            line.widthMultiplier = width;
            line.positionCount = count;
            return line;
        }

        void OnDestroy()
        {
            foreach (var m in new[] { _dark, _red, _ice, _mint, _amber, _arRangeMaterial })
                if (m != null) Destroy(m);
            if (_arRange != null) Destroy(_arRange.gameObject);
            foreach (var line in _strips) if (line != null) Destroy(line.gameObject);
        }

        void Offer(Vector3 point, float hp, int rank, Material ink, float width, float scale, bool alarm = false)
        {
            Vector3 diff = point - _cam.transform.position;
            float distance = diff.magnitude;
            float metres = distance * scale;
            if (metres < .18f || metres > 3.8f || Vector3.Dot(_cam.transform.forward, diff) < .82f * distance) return;
            float score = rank - metres * .2f;
            int k = _shown;
            while (k > 0 && _readouts[k-1].priority < score)
            {
                if (k < _readouts.Length) _readouts[k] = _readouts[k-1];
                k--;
            }
            if (k >= _readouts.Length) return;
            _readouts[k] = new Readout { point = point, priority = score, distance = distance,
                life = Mathf.Clamp01(hp), ink = ink, width = width, alarm = alarm };
            _shown = Mathf.Min(_shown + 1, _readouts.Length);
        }

        public void ArIndicators(Ar.ArBattleInterface ui, Ray ray, float scale, bool placed)
        {
            if (_cam == null || !SpatialBattlefieldView.LinesDraw || _state == null) return;
            if (_dark == null)
            {
                Shader shader = SpatialBattlefieldView.ResolveShader();
                if (shader == null) return;
                _dark = new Material(shader) { color = new Color(.015f,.034f,.05f) };
                _red = new Material(shader) { color = new Color(1f,.14f,.08f) };
                _ice = new Material(shader) { color = new Color(.28f,.8f,1f) };
                _mint = new Material(shader) { color = new Color(.14f,1f,.58f) };
                _amber = new Material(shader) { color = new Color(1f,.66f,.1f) };
            }
            bool visible = placed && !ui.BattlefieldBlocked && ui.Snapshot != null;
            if (!ui.DraggingCard && _arRange != null) _arRange.enabled = false;
            _shown = 0;
            if (visible)
            {
                foreach (var kv in _rigs)
                {
                    var v = kv.Value;
                    if (v.Hidden || v.DeathStarted || v.go == null) continue;
                    Vector3 delta = v.HitPoint - ray.origin;
                    bool aimed = !ui.UiTookTheRay && !ui.PointerLost && Vector3.Dot(delta, ray.direction) > 0 &&
                        Vector3.Cross(delta, ray.direction).magnitude * scale < .024f;
                    bool boss = v.look.boss;
                    bool danger = v.windup > 0 || (boss && (_state.BossSlamTelegraph || _state.BossBreakTelegraph));
                    int rank = boss ? 10 : aimed ? 9 : danger ? 7 : v.HurtRecently ? 6 : v.slowed ? 4 : v.hpFrac < .99f ? 3 : 0;
                    if (rank == 0 && Vector3.Distance(_cam.transform.position, v.HitPoint)*scale > .65f) continue;
                    Offer(v.BarPoint, boss ? ui.Snapshot.BossHp01 : v.hpFrac, rank,
                        v.slowed ? _ice : v.hpFrac < .32f ? _red : _amber, boss ? .071f : .033f, scale, danger);
                }
                for (int i = 0; i < _state.Guards.Length; i++)
                {
                    var guard = _state.Guards[i];
                    if (guard == null || !guard.alive || !_towers.ContainsKey(i)) continue;
                    bool picked = ui.ContextTarget?.Index == i;
                    if (picked && !ui.DraggingCard)
                        DrawArRange(TowerPos(i), _state.Config.guards[guard.type].range * WorldMap.S, _mint.color);
                    bool threatened = _state.BossSlamTelegraph && _state.BossSlamSlot == i;
                    float life = (guard.hp + SpearHeld(i)) / _state.Config.guardMaxHp;
                    if (picked || threatened || life < .999f)
                        Offer(TowerPos(i) + Vector3.up * _towerTop[i], life,
                            threatened || picked ? 9 : Time.time < _guardHurtUntil[i] ? 7 : 4,
                            life < .3f ? _red : _mint, .046f, scale, threatened);
                }
                if (_core != null && (_state.CoreHpFraction <= .35f || (_state.BossSlamTelegraph && _state.BossSlamSlot < 0)))
                    Offer(_core.position + Vector3.up*5f, _state.CoreHpFraction, 11, _red, .065f, scale, true);
            }

            var right = _cam.transform.right;
            for (int i = 0; i < _shown; i++)
            {
                var bar = _readouts[i];
                float size = Mathf.Clamp(bar.distance, .55f / scale, 1.65f / scale);
                var half = right * (size * bar.width * .5f);
                Vector3 centre = bar.point + _cam.transform.up * (.008f * size);
                var back = Strip(i*2, bar.alarm && Mathf.Sin(Time.time*12f)>0 ? _red : _dark, size*.0065f, 2);
                back.SetPosition(0, centre-half*1.08f);
                back.SetPosition(1, centre+half*1.08f);
                var fill = Strip(i*2+1, bar.ink, size*.0037f, 2);
                centre -= _cam.transform.forward * (.0008f * size);
                fill.SetPosition(0, centre-half);
                fill.SetPosition(1, centre-half+2f*bar.life*half);
            }
            for (int i = _shown*2; i < 14; i++) if (_strips[i] != null) _strips[i].enabled = false;
            var route = visible && !ui.Snapshot.LinkActive ? ui.PreviewRoute : null;
            if (route == null) { if (_strips[14] != null) _strips[14].enabled = false; return; }
            Vector3 a = GateMouth(route.Entry), b = GateMouth(route.Exit);
            var arrow = Strip(14, route.Ready ? _mint : _amber, .003f/scale, 15);
            Vector3 arch = Vector3.up * (.055f/scale);
            for (int i = 0; i <= 11; i++)
            {
                float t = i/11f;
                arrow.SetPosition(i, Vector3.Lerp(a,b,t) + arch*(4*t*(1-t)));
            }
            var backStep = (arrow.GetPosition(10)-b).normalized * (.022f/scale);
            var wing = Vector3.Cross(backStep,_cam.transform.forward).normalized * (.011f/scale);
            arrow.SetPosition(12,b+backStep+wing);
            arrow.SetPosition(13,b);
            arrow.SetPosition(14,b+backStep-wing);
        }
    }
}
