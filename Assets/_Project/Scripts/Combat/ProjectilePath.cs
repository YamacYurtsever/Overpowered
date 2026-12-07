using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The route of a projectile that flies straight until a wall, worked out once when it is launched. It bounces off
    /// the center mirror and stops at anything else. Every machine builds the same route from the same launch message,
    /// so nothing about a bounce is sent over the network. Distances are measured along the route.
    /// </summary>
    public class ProjectilePath
    {
        public struct Leg
        {
            public Vector2 from, dir;
            public float start, length;
        }

        public const int MaxBounces = 4;

        private readonly List<Leg> legs = new List<Leg>();

        /// <summary>How far it can go in total (the range, or less if a wall stops it).</summary>
        public float Length { get; private set; }
        /// <summary>The distance at which it first bounces (infinity if it never does).</summary>
        public float FirstBounceAt => legs.Count > 1 ? legs[1].start : float.PositiveInfinity;
        public int Bounces => legs.Count - 1;

        /// <summary>
        /// Builds the route. `radius` is the projectile's reach for touching walls; `ignore` skips colliders that should
        /// not stop it here (Memo's mountains are handled while the verse flies).
        /// </summary>
        public static ProjectilePath Build(Vector2 origin, Vector2 dir, float range, float radius, Func<Collider2D, bool> ignore = null)
        {
            var path = new ProjectilePath();
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            float traveled = 0f, remaining = Mathf.Max(0f, range);
            for (int i = 0; ; i++)
            {
                float best = remaining;
                RaycastHit2D bestHit = default;
                bool mirror = false;
                if (remaining > 0f)
                    foreach (var hit in Physics2D.CircleCastAll(origin, radius, dir, remaining))
                    {
                        var col = hit.collider;
                        if (col.isTrigger || col.attachedRigidbody != null || (ignore != null && ignore(col))) continue;
                        if (hit.distance >= best) continue;
                        best = hit.distance;
                        bestHit = hit;
                        mirror = CenterMirror.IsMirror(col);
                    }
                path.legs.Add(new Leg { from = origin, dir = dir, start = traveled, length = best });
                traveled += best;
                remaining -= best;
                if (!mirror || i >= MaxBounces || remaining <= 0.05f) break;

                Vector2 n = bestHit.normal.sqrMagnitude > 0.0001f ? bestHit.normal.normalized : -dir;
                dir = Vector2.Reflect(dir, n).normalized;
                origin = bestHit.centroid + n * 0.03f; // just off the surface, so the next leg does not start inside it
            }
            path.Length = traveled;
            return path;
        }

        private int LegAt(float dist)
        {
            int i = 0;
            while (i < legs.Count - 1 && dist > legs[i].start + legs[i].length) i++;
            return i;
        }

        /// <summary>Where it is after travelling `dist` (it stays at the end of its route).</summary>
        public Vector2 PointAt(float dist)
        {
            var leg = legs[LegAt(dist)];
            return leg.from + leg.dir * Mathf.Clamp(dist - leg.start, 0f, leg.length);
        }

        /// <summary>Which way it is heading after travelling `dist`.</summary>
        public Vector2 DirAt(float dist) => legs[LegAt(dist)].dir;

        /// <summary>True once it has bounced at least once by `dist`.</summary>
        public bool BouncedBy(float dist) => dist >= FirstBounceAt;

        /// <summary>How many bounces lie behind it at `dist`.</summary>
        public int BouncesBehind(float dist)
        {
            int n = 0;
            for (int i = 1; i < legs.Count; i++) if (dist >= legs[i].start) n++;
            return n;
        }

        /// <summary>Where the `n`th bounce (1 is the first) happens.</summary>
        public Vector2 BouncePoint(int n) => legs[Mathf.Clamp(n, 1, legs.Count - 1)].from;
    }
}
