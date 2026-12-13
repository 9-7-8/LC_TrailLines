using System.Collections.Generic;
using UnityEngine;

namespace TrailLinesMod
{
    /// <summary>The two arrow looks (0.4.1, her ask 2026-12-12: "arrows showing which way is to the facility and which is to
    /// the ship"). Towards the facility (main entrance or fire exit): one v, in that door's colour. Towards the ship: two v's
    /// one behind the other, in the ship's colour. Same v as 0.4.0's arrow, flat, pointing forward.</summary>
    internal static class Chevron
    {
        const float Half = 0.5f, Back = -0.25f, Tip = 0.25f, Thick = 0.22f, TwinShift = 0.17f;

        /// <summary>Adds one look (twin: the ship's double v) at <paramref name="at"/>, lying in the plane of <paramref name="up"/>,
        /// pointing along <paramref name="forward"/>, <paramref name="width"/> wide.</summary>
        internal static void Add(List<Vector3> v, List<int> t, Vector3 at, Vector3 forward, Vector3 up, float width, bool twin)
        {
            var right = Vector3.Cross(up, forward).normalized;
            if (right.sqrMagnitude < 0.5f) return;
            var fwd = Vector3.Cross(right, up).normalized;
            if (!twin) { One(v, t, at, fwd, right, width); return; }
            One(v, t, at + fwd * (TwinShift * width), fwd, right, width);
            One(v, t, at - fwd * (TwinShift * width), fwd, right, width);
        }

        static void One(List<Vector3> v, List<int> t, Vector3 at, Vector3 fwd, Vector3 right, float w)
        {
            int b = v.Count;
            Vector3 P(float x, float z) => at + right * (x * w) + fwd * (z * w);
            v.Add(P(-Half, Back)); v.Add(P(0f, Tip)); v.Add(P(0f, Tip - Thick)); v.Add(P(-Half, Back - Thick));
            v.Add(P(Half, Back)); v.Add(P(0f, Tip)); v.Add(P(0f, Tip - Thick)); v.Add(P(Half, Back - Thick));
            t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            t.Add(b + 4); t.Add(b + 6); t.Add(b + 5); t.Add(b + 4); t.Add(b + 7); t.Add(b + 6);
        }

        /// <summary>One look as a mesh of its own, 1 wide, pointing +Z, lying in the XZ plane (the scan lines' markers).</summary>
        internal static Mesh Make(string name, bool twin)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Add(v, t, Vector3.zero, Vector3.forward, Vector3.up, 1f, twin);
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
