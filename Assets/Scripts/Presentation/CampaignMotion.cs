using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Paths along the road for the campaign animations. Display only, and exact: a move from tile a to
    // tile b starts inside tile a and ends inside tile b (the tile the simulation recorded). In between:
    //  - light units ease along the road and take corners on an arc (a quadratic curve inside the corner tile);
    //  - tanks drive straight from centre to centre and turn in place at a corner tile ("turn, then drive"),
    //    the turn and the drive sharing the same move window of the turn.
    public sealed class CampaignMotion
    {
        readonly List<Vector3> centers;
        readonly Vector3 vaultIn;          // where a thief stops at the Crystal Tower ("tile" = Count)

        public CampaignMotion(IList<Vector3> roadCenters, Vector3 vaultApproach)
        {
            centers = new List<Vector3>(roadCenters);
            vaultIn = vaultApproach;
        }

        public int Count { get { return centers.Count; } }

        public Vector3 Center(int i) { return i <= 0 ? centers[0] : i >= Count ? vaultIn : centers[i]; }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward; }
        public Vector3 DirOut(int i) { i = Mathf.Max(0, i); return i >= Count ? Flat(vaultIn - centers[Count - 1]) : Flat(Center(i + 1) - Center(i)); }
        public Vector3 DirIn(int i) { return i <= 0 ? DirOut(0) : Flat(Center(i) - Center(i - 1)); }
        public bool IsCorner(int i) { return i > 0 && i < Count && Vector3.Angle(DirIn(i), DirOut(i)) > 1f; }

        // Slow in / slow out. power 1 = linear.
        public static float Ease(float u, float power)
        {
            u = Mathf.Clamp01(u);
            if (power <= 1.001f) return u;
            return u < 0.5f ? 0.5f * Mathf.Pow(2 * u, power) : 1 - 0.5f * Mathf.Pow(2 * (1 - u), power);
        }

        // Position at a fractional tile, with arcs through corner tiles.
        public Vector3 Point(float t)
        {
            int last = Count - 1;
            if (t <= 0) return centers[0];
            if (t >= last) return Vector3.Lerp(centers[last], vaultIn, Mathf.Clamp01(t - last));
            int c = Mathf.RoundToInt(t);
            float s = t - c;                               // -0.5 .. 0.5 inside tile c
            if (IsCorner(c))
            {
                Vector3 p0 = (Center(c - 1) + Center(c)) * 0.5f, p1 = Center(c), p2 = (Center(c) + Center(c + 1)) * 0.5f;
                float q = s + 0.5f, r = 1 - q;
                return r * r * p0 + 2 * r * q * p1 + q * q * p2;
            }
            return s >= 0 ? Vector3.Lerp(Center(c), Center(c + 1), s) : Vector3.Lerp(Center(c), Center(c - 1), -s);
        }

        // Direction of travel at a fractional tile (follows the arc).
        public Vector3 Tangent(float t)
        {
            var d = Point(t + 0.02f) - Point(t - 0.02f);
            d.y = 0;
            return d.sqrMagnitude > 1e-8f ? d.normalized : DirOut(Mathf.RoundToInt(t));
        }

        // Light units: eased progress u (0..1 of the move window) from tile a to tile b.
        public float LightTile(int a, int b, float u, float ease) { return a + (b - a) * Ease(u, ease); }

        public struct TankPose
        {
            public Vector3 Position, Heading;
            public bool Rotating;
            public float TurnSign;      // +1 turning right, -1 left (while rotating)
            public float Local;         // progress inside the current action (eased 0..1)
            public float Velocity;      // drive speed in tiles per move window (for suspension); 0 while rotating
        }

        // Heading of a tank standing on tile a before it moves: the way it drove in.
        public Vector3 TankRestHeading(int a) { return a <= 0 ? DirOut(0) : DirIn(Mathf.Min(a, Count)); }

        // Tanks: for each tile crossed, turn in place if the road bends there, then drive to the next centre.
        // Each action gets a share of the move window (drive = 1, turn = turnWeight per 90 degrees) and its own easing,
        // so the turn and the drive both finish inside the turn, and u = 1 ends exactly on tile b.
        public TankPose Tank(int a, int b, float u, float ease, float turnWeight)
        {
            b = Mathf.Min(b, Count);
            var pose = new TankPose { Position = Center(a), Heading = TankRestHeading(a) };
            if (b <= a) return pose;
            float total = 0;
            for (int i = a; i < b; i++) total += TurnWeight(i, a, turnWeight) + 1;
            float at = Mathf.Clamp01(u) * total;
            Vector3 heading = TankRestHeading(a);
            for (int i = a; i < b; i++)
            {
                float tw = TurnWeight(i, a, turnWeight);
                var dirOut = Flat(Center(i + 1) - Center(i));
                if (tw > 0)
                {
                    if (at <= tw)
                    {
                        float l = Ease(at / tw, ease);
                        pose.Position = Center(i);
                        pose.Heading = Quaternion.Slerp(Quaternion.LookRotation(heading), Quaternion.LookRotation(dirOut), l) * Vector3.forward;
                        pose.Rotating = true; pose.Local = l;
                        pose.TurnSign = Vector3.SignedAngle(heading, dirOut, Vector3.up) >= 0 ? 1 : -1;
                        return pose;
                    }
                    at -= tw;
                }
                if (at <= 1 || i == b - 1)
                {
                    float x = Mathf.Clamp01(at), l = Ease(x, ease);
                    pose.Position = Vector3.Lerp(Center(i), Center(i + 1), l);
                    pose.Heading = dirOut; pose.Local = l;
                    float d = 0.02f;
                    pose.Velocity = (Ease(Mathf.Min(1, x + d), ease) - Ease(Mathf.Max(0, x - d), ease)) / (2 * d);
                    return pose;
                }
                at -= 1;
                heading = dirOut;
            }
            return pose;
        }

        float TurnWeight(int i, int a, float turnWeight)
        {
            var from = i == a ? TankRestHeading(a) : Flat(Center(i) - Center(i - 1));
            var to = Flat(Center(i + 1) - Center(i));
            float angle = Vector3.Angle(from, to);
            return angle > 1f ? turnWeight * angle / 90f : 0;
        }

        // Inside the tile's square (tiles are 1 unit), on the ground plane.
        public bool InsideTile(Vector3 p, int tile, float tolerance = 0.5f)
        {
            var c = Center(tile);
            return Mathf.Abs(p.x - c.x) < tolerance && Mathf.Abs(p.z - c.z) < tolerance;
        }
    }
}
