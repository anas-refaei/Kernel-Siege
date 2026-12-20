using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // The spider Boss's body path for one move, cut into bursts (half gait cycles), and the tetrapod foot plan.
    // Same path as CampaignMotion.Tank (turn in place at a corner, then drive centre to centre), so the body
    // starts on tile a and ends exactly on tile b; each action is walked in bursts with a tiny pause after each.
    // Burst j swings leg group j % 2 (group 0 = L1 R2 L3 R4, group 1 = R1 L2 R3 L4) while the other group stays
    // planted. Everything is a pure function of the move progress u, so scrubbing and stepping stay exact.
    public sealed class CampaignGait
    {
        public struct Burst { public float U0, U1, Move; public Vector3 P0, P1; public Quaternion R0, R1; public bool Rotate; }
        public readonly List<Burst> Bursts = new List<Burst>();
        public readonly Vector3 Start, End;
        public readonly Quaternion StartRot, EndRot;
        readonly float ease;

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward; }

        public CampaignGait(CampaignMotion m, int a, int b, float turnWeight, AnimSpiderData d, float ease)
        {
            this.ease = ease;
            b = Mathf.Min(b, m.Count);
            Start = m.Center(a); StartRot = Quaternion.LookRotation(m.TankRestHeading(a));
            var acts = new List<KeyValuePair<float, Burst>>();     // weight, (P0,P1,R0,R1 of the whole action; U0 = burst count)
            for (int i = a; i < b; i++)
            {
                var from = i == a ? m.TankRestHeading(a) : Flat(m.Center(i) - m.Center(i - 1));
                var to = Flat(m.Center(i + 1) - m.Center(i));
                float angle = Vector3.Angle(from, to);
                if (angle > 1f)
                    acts.Add(new KeyValuePair<float, Burst>(turnWeight * angle / 90f, new Burst { P0 = m.Center(i), P1 = m.Center(i), R0 = Quaternion.LookRotation(from), R1 = Quaternion.LookRotation(to),
                        Rotate = true, U0 = Mathf.Max(1, Mathf.CeilToInt(angle / d.turnDegreesPerBurst - 0.01f)) }));
                acts.Add(new KeyValuePair<float, Burst>(1, new Burst { P0 = m.Center(i), P1 = m.Center(i + 1), R0 = Quaternion.LookRotation(to), R1 = Quaternion.LookRotation(to), U0 = d.driveBursts }));
            }
            float total = 0;
            foreach (var x in acts) total += x.Key;
            float u = 0;
            foreach (var x in acts)
            {
                int n = (int)x.Value.U0;
                float len = x.Key / total / n;
                for (int k = 0; k < n; k++)
                {
                    float f0 = (float)k / n, f1 = (float)(k + 1) / n;
                    Bursts.Add(new Burst
                    {
                        U0 = u, U1 = u + len, Move = 1 - d.burstPause, Rotate = x.Value.Rotate,
                        P0 = Vector3.Lerp(x.Value.P0, x.Value.P1, f0), P1 = Vector3.Lerp(x.Value.P0, x.Value.P1, f1),
                        R0 = Quaternion.Slerp(x.Value.R0, x.Value.R1, f0), R1 = Quaternion.Slerp(x.Value.R0, x.Value.R1, f1),
                    });
                    u += len;
                }
            }
            if (Bursts.Count > 0)
            {
                var last = Bursts[Bursts.Count - 1]; last.U1 = 1; Bursts[Bursts.Count - 1] = last;
                End = last.P1; EndRot = last.R1;
            }
            else { End = Start; EndRot = StartRot; }
        }

        // 0..1 while burst j moves, 1 during its pause and after, 0 before.
        public float Phase(int j, float u)
        {
            var b = Bursts[j];
            float move = (b.U1 - b.U0) * b.Move;
            if (u < b.U0) return 0;
            return move <= 1e-6f ? 1 : Mathf.Clamp01((u - b.U0) / move);
        }

        public int BurstAt(float u)
        {
            for (int j = 0; j < Bursts.Count; j++) if (u < Bursts[j].U1) return j;
            return Bursts.Count - 1;
        }

        // u at which burst j's feet land (the end of its moving part).
        public float LandAt(int j) { var b = Bursts[j]; return b.U0 + (b.U1 - b.U0) * b.Move; }

        public void Pose(float u, out Vector3 pos, out Quaternion rot)
        {
            if (Bursts.Count == 0 || u <= 0) { pos = Start; rot = StartRot; return; }
            if (u >= 1) { pos = End; rot = EndRot; return; }
            int j = BurstAt(u);
            var b = Bursts[j];
            float e = CampaignMotion.Ease(Phase(j, u), ease);
            pos = Vector3.Lerp(b.P0, b.P1, e); rot = Quaternion.Slerp(b.R0, b.R1, e);
        }

        // 0..1 body bob over the burst that is moving at u (0 while standing).
        public float Bob(float u)
        {
            if (Bursts.Count == 0 || u <= 0 || u >= 1) return 0;
            float ph = Phase(BurstAt(u), u);
            return ph > 0 && ph < 1 ? Mathf.Sin(Mathf.PI * ph) : 0;
        }

        // Foot of a leg in group g whose rest foot is `home` (offset from the body pose, unrotated, on the ground).
        // It stays planted (a fixed world point) except while its group swings; its last step lands on its home at End.
        public Vector3 Foot(int group, Vector3 home, float u, float stepHeight, float lead, out bool swinging)
        {
            swinging = false;
            Vector3 plant = Start + StartRot * home;
            int last = -1;
            for (int j = Bursts.Count - 1; j >= 0; j--) if (j % 2 == group) { last = j; break; }
            for (int j = group; j < Bursts.Count; j += 2)
            {
                var b = Bursts[j];
                if (u < b.U0) break;
                Vector3 target;
                if (j == last) target = End + EndRot * home;
                else
                {
                    var nb = Bursts[Mathf.Min(j + 1, Bursts.Count - 1)];
                    target = Vector3.Lerp(b.P1, nb.P1, lead) + Quaternion.Slerp(b.R1, nb.R1, lead) * home;
                }
                float ph = Phase(j, u);
                if (ph < 1)
                {
                    swinging = true;
                    return Vector3.Lerp(plant, target, CampaignMotion.Ease(ph, 2)) + Vector3.up * stepHeight * Mathf.Sin(Mathf.PI * Mathf.Pow(ph, 0.8f));
                }
                plant = target;
            }
            return plant;
        }
    }

    // The spider's legs (3 joints each, solved with IK so planted feet stay put), abdomen and pedipalps.
    // Works on the Blender rest pose: Leg_<side><n>_Femur > _Tibia > _Meta > _Foot, Abdomen, Palp_L / Palp_R.
    public sealed class CampaignSpiderRig
    {
        public sealed class Leg
        {
            public string Name; public int Index; public bool Left; public int Group;
            public Transform Femur, Tibia, Meta, Foot;
            public float L1, L2, L3;
            public Quaternion Q1, Q2, Q3, FemurRest, TibiaRest, MetaRest;
            public Vector3 Home;          // rest foot offset from the root, unrotated, world units, on the ground
            public Vector3 Outward;       // rest outward direction (root space, flat)
            public Vector3 Target;        // last foot target (world)
        }
        public readonly List<Leg> Legs = new List<Leg>();
        public Vector3 RearPivot { get; private set; }   // root-local point the body rears up around (rear hips)
        public float HipHeight { get; private set; }     // root-local hip height (model units)
        readonly Transform root, abdomen, palpL, palpR;
        readonly Quaternion abdomenRest, palpLRest, palpRRest;
        readonly Vector3 abdomenUp, abdomenRight, palpUp, palpRight;
        readonly float scale0;                           // femur scale when measured
        float abdomenYaw; bool abdomenSet;

        public static CampaignSpiderRig TryCreate(Transform root, Transform visual)
        {
            var femurs = new List<Transform>();
            Collect(visual, femurs);
            return femurs.Count == 8 ? new CampaignSpiderRig(root, visual, femurs) : null;
        }

        static void Collect(Transform t, List<Transform> list)
        {
            if (t.name.StartsWith("Leg_") && t.name.EndsWith("_Femur")) list.Add(t);
            foreach (Transform c in t) Collect(c, list);
        }

        // Built with the root upright (identity rotation) at its final scale.
        CampaignSpiderRig(Transform root, Transform visual, List<Transform> femurs)
        {
            this.root = root;
            foreach (var f in femurs)
            {
                string n = f.name.Substring(0, f.name.Length - "_Femur".Length);
                var leg = new Leg { Name = n, Femur = f, Tibia = TowerView.Find(f, n + "_Tibia") };
                leg.Meta = leg.Tibia != null ? TowerView.Find(leg.Tibia, n + "_Meta") : null;
                leg.Foot = leg.Meta != null ? TowerView.Find(leg.Meta, n + "_Foot") : null;
                if (leg.Foot == null) continue;
                Vector3 hip = f.position, knee = leg.Tibia.position, ankle = leg.Meta.position, foot = leg.Foot.position;
                leg.L1 = Vector3.Distance(hip, knee); leg.L2 = Vector3.Distance(knee, ankle); leg.L3 = Vector3.Distance(ankle, foot);
                var flat = foot - hip; flat.y = 0;
                leg.Outward = Quaternion.Inverse(root.rotation) * flat.normalized;
                var side = Vector3.Cross(Vector3.up, flat.normalized).normalized;
                leg.Q1 = RestFrame(f, knee - hip, side); leg.Q2 = RestFrame(leg.Tibia, ankle - knee, side); leg.Q3 = RestFrame(leg.Meta, foot - ankle, side);
                leg.FemurRest = f.localRotation; leg.TibiaRest = leg.Tibia.localRotation; leg.MetaRest = leg.Meta.localRotation;
                leg.Home = Quaternion.Inverse(root.rotation) * (foot - root.position); leg.Home.y = 0;
                leg.Left = Vector3.Dot(hip - root.position, root.right) < 0;
                leg.Target = foot;
                Legs.Add(leg);
            }
            // number legs 1..4 front to back on each side; tetrapod groups
            foreach (bool left in new[] { true, false })
            {
                var side = Legs.FindAll(l => l.Left == left);
                side.Sort((x, y) => Vector3.Dot(y.Femur.position - root.position, root.forward).CompareTo(Vector3.Dot(x.Femur.position - root.position, root.forward)));
                for (int i = 0; i < side.Count; i++) { side[i].Index = i + 1; side[i].Group = (left ? (i % 2) : ((i + 1) % 2)); }
            }
            scale0 = Legs.Count > 0 ? Mathf.Max(1e-5f, Legs[0].Femur.lossyScale.x) : 1;
            Legs.Sort((x, y) => (x.Left ? 0 : 1) * 10 + x.Index - ((y.Left ? 0 : 1) * 10 + y.Index));
            Vector3 rear = Vector3.zero; int nr = 0; float hipY = 0;
            foreach (var l in Legs) { hipY += root.InverseTransformPoint(l.Femur.position).y; if (l.Index == 4) { rear += root.InverseTransformPoint(l.Femur.position); nr++; } }
            RearPivot = nr > 0 ? rear / nr : Vector3.zero;
            HipHeight = Legs.Count > 0 ? hipY / Legs.Count : 0.4f;
            abdomen = TowerView.Find(visual, "Abdomen");
            palpL = TowerView.Find(visual, "Palp_L"); palpR = TowerView.Find(visual, "Palp_R");
            if (abdomen != null) { abdomenRest = abdomen.localRotation; abdomenUp = Quaternion.Inverse(abdomen.parent.rotation) * Vector3.up; abdomenRight = Quaternion.Inverse(abdomen.parent.rotation) * root.right; }
            if (palpL != null) { palpLRest = palpL.localRotation; palpUp = Quaternion.Inverse(palpL.parent.rotation) * Vector3.up; palpRight = Quaternion.Inverse(palpL.parent.rotation) * root.right; }
            if (palpR != null) palpRRest = palpR.localRotation;
        }

        // The segment's local frame: forward = towards the next joint, up = the leg plane's normal.
        static Quaternion RestFrame(Transform t, Vector3 along, Vector3 side)
        {
            return Quaternion.LookRotation(t.InverseTransformDirection(along.normalized), t.InverseTransformDirection(side));
        }

        // Leg group of a leg name such as "Leg_L1" (for tests and docs): 0 = L1 R2 L3 R4, 1 = R1 L2 R3 L4.
        public static int GroupOf(bool left, int index) { return left ? (index + 1) % 2 : index % 2; }

        // Three-joint IK in the vertical plane through hip and target: the metatarsus keeps a fixed slope,
        // femur + tibia reach the ankle with the knee up (above the body). Segment lengths follow the current scale.
        public void Solve(Leg leg, Vector3 target, float metaAngleDeg)
        {
            float k = leg.Femur.lossyScale.x / scale0, L1 = leg.L1 * k, L2 = leg.L2 * k, L3 = leg.L3 * k;
            Vector3 hip = leg.Femur.position, flat = target - hip; flat.y = 0;
            Vector3 o = flat.sqrMagnitude > 1e-8f ? flat.normalized : root.rotation * leg.Outward;
            float th = metaAngleDeg * Mathf.Deg2Rad;
            var foot2 = new Vector2(flat.magnitude, target.y - hip.y);
            var ank = foot2 - L3 * new Vector2(Mathf.Cos(th), Mathf.Sin(th));
            float d = Mathf.Clamp(ank.magnitude, Mathf.Abs(L1 - L2) + 1e-4f, L1 + L2 - 1e-4f);
            ank = (ank.sqrMagnitude > 1e-10f ? ank.normalized : Vector2.right) * d;
            float a = Mathf.Acos(Mathf.Clamp((L1 * L1 + d * d - L2 * L2) / (2 * L1 * d), -1, 1));
            float b = Mathf.Atan2(ank.y, ank.x);
            var knee = L1 * new Vector2(Mathf.Cos(b + a), Mathf.Sin(b + a));
            var md = foot2 - ank;
            md = md.sqrMagnitude > 1e-10f ? md.normalized : new Vector2(Mathf.Cos(th), Mathf.Sin(th));
            Vector3 K = hip + o * knee.x + Vector3.up * knee.y, A = hip + o * ank.x + Vector3.up * ank.y, F = A + (o * md.x + Vector3.up * md.y) * L3;
            var n = Vector3.Cross(Vector3.up, o).normalized;
            leg.Femur.rotation = Quaternion.LookRotation((K - hip).normalized, n) * Quaternion.Inverse(leg.Q1);
            leg.Tibia.rotation = Quaternion.LookRotation((A - K).normalized, n) * Quaternion.Inverse(leg.Q2);
            leg.Meta.rotation = Quaternion.LookRotation((F - A).normalized, n) * Quaternion.Inverse(leg.Q3);
        }

        public struct Frame
        {
            public CampaignGait Gait;     // null = the feet stay where they stand
            public float U;               // move progress
            public bool Moving;           // a move this turn (no idle twitches while walking)
            public float Dangle;          // 0..1 dropping in at the gate: legs hang from the body
            public bool Dying;            // no idle probing or twitches
            public float Time;            // animation clock (seconds, playback-speed scaled)
            public float Hit;             // 0..1 rear-up envelope: front legs lift and wave
            public float Curl;            // 0..1 dying: legs curl in under the body
            public float Scale;           // the enemy's scale (model units -> world)
        }

        public void Update(Frame f, AnimSpiderData d, float dt)
        {
            var rr = root.rotation;
            float s = f.Scale, k = Legs.Count > 0 ? Legs[0].Femur.lossyScale.x / scale0 : 1;
            bool idle = !f.Dying && (f.Gait == null || !f.Moving || f.U <= 0 || f.U >= 1);
            int twitchLeg = -1; float twitch = 0;
            if (idle && d.idleTwitch > 0)
            {
                float slot = f.Time / d.twitchSeconds, fr = slot - Mathf.Floor(slot);
                int h = Mathf.FloorToInt(slot) * 7919;
                twitchLeg = ((h % 6) + 6) % 6;             // one of the 6 non-front legs
                twitch = Mathf.Sin(Mathf.PI * fr);
            }
            int other = 0;
            foreach (var leg in Legs)
            {
                Vector3 t = leg.Target;
                if (f.Gait != null) { bool sw; t = f.Gait.Foot(leg.Group, leg.Home, f.U, d.stepHeight * s, d.lead, out sw); }
                leg.Target = t;                            // where the foot stands; the extras below do not stick
                if (f.Dangle > 0)
                    t = Vector3.Lerp(t, leg.Femur.position + rr * leg.Outward * (leg.L1 * 0.9f * k) + Vector3.down * ((leg.L2 + leg.L3 * 0.6f) * k), f.Dangle);
                if (idle && f.Dangle <= 0 && f.Curl <= 0)
                {
                    if (leg.Index == 1)
                    {
                        float ph = f.Time / d.probeSeconds + (leg.Left ? 0 : 0.5f);
                        float p = Mathf.Max(0, Mathf.Sin(2 * Mathf.PI * ph)); p *= p;
                        t += Vector3.up * d.probeHeight * s * p + rr * Vector3.forward * d.probeReach * s * p;
                    }
                    else
                    {
                        if (other == twitchLeg) t += Vector3.up * d.idleTwitch * s * twitch;
                        other++;
                    }
                }
                if (f.Hit > 0 && leg.Index <= 2)
                {
                    float w = leg.Index == 1 ? 1 : 0.55f;
                    var lifted = leg.Femur.position + rr * (Vector3.forward * 0.32f + leg.Outward * 0.18f) * s
                               + Vector3.up * (d.hitFrontLift + 0.04f * Mathf.Sin(f.Time * 22 + leg.Index)) * s;
                    t = Vector3.Lerp(t, lifted, f.Hit * w);
                }
                if (f.Curl > 0)
                {
                    var curled = leg.Femur.position + rr * leg.Outward * (0.1f * s) + Vector3.down * (0.04f * s);
                    t = Vector3.Lerp(t, curled, f.Curl);
                }
                Solve(leg, t, d.metaAngle);
            }

            // abdomen lags behind turns and sways with the steps; pedipalps twitch
            float bodyYaw = rr.eulerAngles.y;
            if (!abdomenSet) { abdomenYaw = bodyYaw; abdomenSet = true; }
            abdomenYaw = Mathf.LerpAngle(abdomenYaw, bodyYaw, 1 - Mathf.Exp(-d.abdomenLag * dt));
            float lag = Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, abdomenYaw), -25, 25);
            float sway = !idle && f.Gait != null ? d.abdomenSway * Mathf.Sin(2 * Mathf.PI * Mathf.Repeat(f.U * f.Gait.Bursts.Count * 0.5f, 1)) : 1.5f * Mathf.Sin(f.Time * 1.3f);
            float breathe = 2f * Mathf.Sin(f.Time * 2.1f) - 8 * f.Curl;
            if (abdomen != null) abdomen.localRotation = Quaternion.AngleAxis(lag + sway, abdomenUp) * Quaternion.AngleAxis(breathe, abdomenRight) * abdomenRest;
            float speed = f.Dying ? 6 : idle ? 3.5f : 1.5f;
            if (palpL != null) palpL.localRotation = Quaternion.AngleAxis(Twitch(f.Time * speed, 0.3f) * d.palpTwitch, palpRight) * Quaternion.AngleAxis(Twitch(f.Time * speed, 2.1f) * d.palpTwitch * 0.6f, palpUp) * palpLRest;
            if (palpR != null) palpR.localRotation = Quaternion.AngleAxis(Twitch(f.Time * speed, 5.7f) * d.palpTwitch, palpRight) * Quaternion.AngleAxis(Twitch(f.Time * speed, 8.3f) * d.palpTwitch * 0.6f, palpUp) * palpRRest;
        }

        static float Twitch(float t, float seed) { return (Mathf.PerlinNoise(t, seed) - 0.5f) * 2; }

        public void Restore()
        {
            foreach (var l in Legs) { l.Femur.localRotation = l.FemurRest; l.Tibia.localRotation = l.TibiaRest; l.Meta.localRotation = l.MetaRest; }
            if (abdomen != null) abdomen.localRotation = abdomenRest;
            if (palpL != null) palpL.localRotation = palpLRest;
            if (palpR != null) palpR.localRotation = palpRRest;
            abdomenSet = false;
        }
    }
}
