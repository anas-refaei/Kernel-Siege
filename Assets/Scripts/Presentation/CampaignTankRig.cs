using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Enemy_Tank_Anim parts: tread scrolling on the two tracks (UV V runs along each belt), road wheels that turn
    // with their track, the turret hatch, exhaust points. Each track moves by how far its side of the hull moved:
    // driving moves both forward, a pivot turn moves them in opposite directions.
    public sealed class CampaignTankRig
    {
        sealed class Track { public Renderer R; public float Lateral, Offset; }
        sealed class Wheel { public Transform T; public Quaternion Rest; public Vector3 Axis; public float Lateral, Angle; }
        readonly Transform root;
        readonly AnimTankData td;
        readonly List<Track> tracks = new List<Track>();
        readonly List<Wheel> wheels = new List<Wheel>();
        public readonly Transform Hatch;
        readonly Quaternion hatchRest; readonly Vector3 hatchAxis;
        public readonly List<Transform> Exhausts = new List<Transform>();
        readonly float scale;
        Vector3 lastPos, lastFwd; bool has;
        static Texture2D tread;
        static MaterialPropertyBlock block;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseMapST = Shader.PropertyToID("_BaseMap_ST");

        public static CampaignTankRig TryCreate(Transform root, Transform visual, AnimTankData td)
        {
            return TowerView.Find(visual, "Track_L") != null && TowerView.Find(visual, "Track_R") != null ? new CampaignTankRig(root, visual, td) : null;
        }

        // Built with the root upright (identity rotation) at its final scale.
        CampaignTankRig(Transform root, Transform visual, AnimTankData td)
        {
            this.root = root; this.td = td;
            if (block == null) block = new MaterialPropertyBlock();
            scale = Mathf.Max(0.01f, root.lossyScale.x);
            foreach (var name in new[] { "Track_L", "Track_R" })
            {
                var t = TowerView.Find(visual, name);
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                    tracks.Add(new Track { R = r, Lateral = Vector3.Dot(t.position - root.position, root.right) });
            }
            Collect(visual);
            Hatch = TowerView.Find(visual, "Hatch");
            if (Hatch != null) { hatchRest = Hatch.localRotation; hatchAxis = Quaternion.Inverse(Hatch.parent.rotation) * root.right; }
            foreach (var name in new[] { "ExhaustPoint", "ExhaustPoint2" }) { var e = TowerView.Find(visual, name); if (e != null) Exhausts.Add(e); }
            Apply();
        }

        void Collect(Transform t)
        {
            if (t.name.StartsWith("Wheel_"))
                wheels.Add(new Wheel { T = t, Rest = t.localRotation, Axis = Quaternion.Inverse(t.parent.rotation) * root.right, Lateral = Vector3.Dot(t.position - root.position, root.right) });
            foreach (Transform c in t) Collect(c);
        }

        // How far a track at `lateral` (world units right of the centre) moves forward when the hull drives `forward`
        // and turns `yawRadians` (positive = clockwise seen from above, i.e. to the right).
        public static float TrackDistance(float forward, float yawRadians, float lateral) { return forward - lateral * yawRadians; }

        // Call once per frame after the hull was placed.
        public void Move()
        {
            Vector3 pos = root.position, fwd = root.forward;
            if (!has) { lastPos = pos; lastFwd = fwd; has = true; return; }
            float forward = Vector3.Dot(pos - lastPos, (lastFwd + fwd).normalized);
            float yaw = Vector3.SignedAngle(lastFwd, fwd, Vector3.up) * Mathf.Deg2Rad;
            lastPos = pos; lastFwd = fwd;
            if (Mathf.Abs(forward) < 1e-6f && Mathf.Abs(yaw) < 1e-6f) return;
            foreach (var t in tracks) t.Offset = Mathf.Repeat(t.Offset + TrackDistance(forward, yaw, t.Lateral) / scale * td.treadUvPerUnit, 1000f);
            foreach (var w in wheels) w.Angle = Mathf.Repeat(w.Angle + TrackDistance(forward, yaw, w.Lateral) / (td.wheelRadius * scale) * Mathf.Rad2Deg, 360f);
            Apply();
        }

        void Apply()
        {
            var tex = Tread();
            foreach (var t in tracks)
            {
                if (t.R == null) continue;
                t.R.GetPropertyBlock(block, 0);
                block.SetTexture(BaseMap, tex);
                block.SetVector(BaseMapST, new Vector4(1, 1, 0, t.Offset));
                t.R.SetPropertyBlock(block, 0);
            }
            foreach (var w in wheels) if (w.T != null) w.T.localRotation = Quaternion.AngleAxis(w.Angle, w.Axis) * w.Rest;
        }

        // 0 = closed, 1 = flung open.
        public void SetHatch(float open)
        {
            if (Hatch != null) Hatch.localRotation = Quaternion.AngleAxis(-td.hatchDegrees * Mathf.Clamp01(open), hatchAxis) * hatchRest;
        }

        public void Restore()
        {
            foreach (var w in wheels) { w.Angle = 0; if (w.T != null) w.T.localRotation = w.Rest; }
            foreach (var t in tracks) t.Offset = 0;
            SetHatch(0);
            has = false;
            Apply();
        }

        // Tread plates: light bars on a dark belt (tinted by the track material's colour). V repeats along the belt.
        static Texture2D Tread()
        {
            if (tread != null) return tread;
            tread = new Texture2D(4, 16, TextureFormat.RGBA32, false) { name = "TankTread", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 16; y++)
            {
                float v = y < 5 ? 1f : y == 5 || y == 15 ? 0.6f : 0.3f;
                for (int x = 0; x < 4; x++) tread.SetPixel(x, y, new Color(v, v, v, 1));
            }
            tread.Apply();
            return tread;
        }
    }
}
