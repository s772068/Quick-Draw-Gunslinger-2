using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The campaign loops through the target twice. The lesson keeps its guided path.
/// </summary>
public static class AimTrajectory
{
    public const float ShakeLimit = 1.1f;

    public static float SweepRadius(float bodyWidth, float radius) =>
        Mathf.Max(bodyWidth * .61f, radius);

    public enum WaypointSelection
    {
        OppositeQuadrants = 0,
        LegacyQuadrants = 1,
        ClockFace = 2
    }

    public struct Path
    {
        public Vector2 Middle;
        public Vector2 First;
        public float Radius;
        public Vector2 Start;
        public Vector2 Second;
        public Vector2 Third;
        public float Speed;
        public List<Vector2> Samples;
        public float LengthToFirst;
        public float LengthToMiddle;
        public float TotalLength;

        public void Recenter(Vector2 middle)
        {
            Vector2 shift = middle - Middle;
            Middle = middle;
            Start += shift;
            Second += shift;
            Third += shift;
            for (int i = 0; i < Samples.Count; i++)
                Samples[i] += shift;
        }
    }

    // Roll the shape only once per encounter. A new pose or opponent can then
    // change the two contact points without rolling a different curve or clock.
    public sealed class DoublePass
    {
        private const int Steps = 40;
        private readonly float direction, nearHeight, farHeight, timeToMiddle;
        private readonly Vector2 nearTangent, firstTangent, farTangent, returnTangent;
        private readonly List<Vector2> points = new List<Vector2>(4 * Steps + 1);

        public DoublePass(WaypointSelection selection, float timeToMiddle)
        {
            this.timeToMiddle = Mathf.Max(.05f, timeToMiddle);
            PickSecondThird(Vector2.zero, 1f, selection, out var a, out var b);
            direction = Random.value < .5f ? -1f : 1f;
            // Keep the side turns outside the body. The waypoint heights,
            // tangent directions and independent loop widths vary each duel.
            nearHeight = .52f * a.y - .12f;
            farHeight = .52f * b.y - .12f;
            nearTangent = Vector2.up * Random.Range(.32f, .62f) * (a.x < 0f ? -1f : 1f);
            farTangent = Vector2.up * Random.Range(.32f, .62f) * (b.x < 0f ? -1f : 1f);
            firstTangent = new Vector2(direction * Random.Range(.38f, .65f), Random.Range(-.34f, .34f));
            returnTangent = new Vector2(-direction * Random.Range(.38f, .65f), Random.Range(-.42f, .42f));
        }

        public Path Fit(Rect body, float radius, Vector2 first, Vector2 middle)
        {
            float r = SweepRadius(body.width, radius);
            Vector2 start = Turn(-direction, nearHeight);
            Vector2 far = Turn(direction, farHeight);
            points.Clear();
            points.Add(start);
            // Shared tangents keep the joins smooth, including the loop seam.
            Segment(start, nearTangent, first, firstTangent);
            Segment(first, firstTangent, far, farTangent);
            Segment(far, farTangent, middle, returnTangent);
            Segment(middle, returnTangent, start, nearTangent);
            float firstLength = PolyLength(points, 0, Steps);
            float middleLength = firstLength + PolyLength(points, Steps, 3 * Steps);
            return new Path
            {
                Middle = middle, First = first, Radius = r, Start = start, Second = far, Third = first,
                Samples = points, LengthToFirst = firstLength, LengthToMiddle = middleLength,
                TotalLength = middleLength + PolyLength(points, 3 * Steps, 4 * Steps),
                Speed = middleLength / timeToMiddle
            };

            Vector2 Turn(float side, float height)
            {
                float extent = Mathf.Max(body.width * .54f, r * Mathf.Sqrt(1f - height * height));
                return new Vector2(body.center.x + side * extent, middle.y + height * r);
            }

            void Segment(Vector2 from, Vector2 outgoing, Vector2 to, Vector2 incoming)
            {
                Vector2 c1 = from + r * outgoing;
                Vector2 c2 = to - r * incoming;
                for (int i = 1; i < Steps; i++)
                {
                    float t = i / (float)Steps;
                    float u = 1f - t;
                    Vector2 p = u * u * u * from + 3f * u * u * t * c1
                        + 3f * u * t * t * c2 + t * t * t * to;
                    points.Add(middle + Vector2.ClampMagnitude(p - middle, r * ShakeLimit));
                }
                points.Add(to);
            }
        }
    }

    public static Path Build(RectTransform enemyBody, float radius, float timeToMiddle,
        WaypointSelection waypointSelection)
    {
        Vector2 middle = MiddlePointLocal(enemyBody);
        float r = Mathf.Max(40f, radius);
        float startAngle = waypointSelection == WaypointSelection.ClockFace ? ClockAngle(8) : 225f * Mathf.Deg2Rad;
        Vector2 start = PointOnCircle(middle, r, startAngle);

        PickSecondThird(middle, r, waypointSelection, out Vector2 second, out Vector2 third);

        var samples = new List<Vector2>(256);
        AppendArc(samples, start, second, r, middle);
        AppendArc(samples, second, middle, r, middle);
        int middleIndex = samples.Count - 1;
        samples[middleIndex] = middle;
        AppendArc(samples, middle, third, r, middle);
        AppendArc(samples, third, start, r, middle);

        float lengthToMiddle = PolyLength(samples, 0, middleIndex);
        float total = PolyLength(samples, 0, samples.Count - 1);
        float t = Mathf.Max(0.05f, timeToMiddle);
        float speed = lengthToMiddle / t;

        return new Path
        {
            Middle = middle,
            Radius = r,
            Start = start,
            Second = second,
            Third = third,
            Speed = Mathf.Max(10f, speed),
            Samples = samples,
            LengthToMiddle = lengthToMiddle,
            TotalLength = Mathf.Max(0.01f, total)
        };
    }

    public static Vector2 SampleAtDistance(Path path, float distance)
    {
        if (path.Samples == null || path.Samples.Count == 0)
            return Vector2.zero;

        float loop = path.TotalLength;
        float d = distance % loop;
        if (d < 0f)
            d += loop;

        float walked = 0f;
        for (int i = 0; i < path.Samples.Count - 1; i++)
        {
            Vector2 a = path.Samples[i];
            Vector2 b = path.Samples[i + 1];
            float seg = Vector2.Distance(a, b);
            if (walked + seg >= d)
            {
                float t = seg > 0.0001f ? (d - walked) / seg : 0f;
                return Vector2.Lerp(a, b, t);
            }
            walked += seg;
        }

        return path.Samples[path.Samples.Count - 1];
    }

    public static Vector2 ClampToAllowedCircle(Path path, Vector2 pos)
    {
        Vector2 delta = pos - path.Middle;
        float max = path.Radius * ShakeLimit;
        float mag = delta.magnitude;
        if (mag <= max || mag < 0.0001f)
            return pos;
        return path.Middle + delta / mag * max;
    }

    public static Vector2 MiddlePointLocal(RectTransform enemyBody) =>
        enemyBody == null ? Vector2.zero : MiddlePointLocal(enemyBody.rect);

    public static Vector2 MiddlePointLocal(Rect rect) =>
        new Vector2(rect.center.x, rect.yMax - rect.height * .33f);

    private static void PickSecondThird(Vector2 middle, float r, WaypointSelection waypointSelection,
        out Vector2 second, out Vector2 third)
    {
        if (waypointSelection == WaypointSelection.ClockFace)
        {
            // -2 represents 10 o'clock, and 0 represents 12 o'clock.
            float secondHour = Random.Range(-2f, 5f);
            float thirdHour = secondHour + 6f + Random.Range(-1.5f, 1.5f);
            second = PointOnCircle(middle, r, ClockAngle(secondHour));
            third = PointOnCircle(middle, r, ClockAngle(thirdHour));
            return;
        }

        if (waypointSelection == WaypointSelection.OppositeQuadrants)
        {
            // Keep both points inside their quadrants when Random.Range lands on an endpoint.
            const float angleInset = 0.001f;
            bool secondIsUpperRight = Random.Range(0, 2) == 0;
            float secondMinAngle = secondIsUpperRight ? 0f : -90f;
            float thirdMinAngle = secondMinAngle + 180f;
            float secondAngle = secondMinAngle + Random.Range(angleInset, 90f - angleInset);
            float thirdAngle = thirdMinAngle + Random.Range(angleInset, 90f - angleInset);
            second = PointOnCircle(middle, r, secondAngle * Mathf.Deg2Rad);
            third = PointOnCircle(middle, r, thirdAngle * Mathf.Deg2Rad);
            return;
        }

        // Allowed quadrants: TL (90-180), TR (0-90), BR (270-360). Not BL (180-270).
        int qA = Random.Range(0, 3);
        int qB = (qA + 1 + Random.Range(0, 2)) % 3;
        second = PointOnCircle(middle, r, RandomAngleInQuadrant(qA));
        third = PointOnCircle(middle, r, RandomAngleInQuadrant(qB));
    }

    private static float RandomAngleInQuadrant(int q)
    {
        // 0 = TR, 1 = TL, 2 = BR
        switch (q)
        {
            case 1: return Random.Range(90f, 180f) * Mathf.Deg2Rad;
            case 2: return Random.Range(270f, 360f) * Mathf.Deg2Rad;
            default: return Random.Range(0f, 90f) * Mathf.Deg2Rad;
        }
    }

    private static float ClockAngle(float hour) => (90f - hour * 30f) * Mathf.Deg2Rad;

    private static Vector2 PointOnCircle(Vector2 c, float r, float rad)
    {
        return c + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * r;
    }

    private static void AppendArc(List<Vector2> samples, Vector2 from, Vector2 to, float radiusLimit, Vector2 circleCenter)
    {
        Vector2 mid = (from + to) * 0.5f;
        Vector2 chord = to - from;
        Vector2 n = chord.sqrMagnitude > 0.01f
            ? new Vector2(-chord.y, chord.x).normalized
            : Vector2.up;
        // Bulge outward from chord, preferring away from circle center for figure-eight feel.
        Vector2 away = mid - circleCenter;
        float side = away.sqrMagnitude > 0.01f ? Mathf.Sign(Vector2.Dot(away, n)) : 1f;
        if (Mathf.Abs(side) < 0.1f)
            side = 1f;
        Vector2 ctrl = mid + n * side * Vector2.Distance(from, to) * 0.4f;

        int steps = 28;
        int startIdx = samples.Count == 0 ? 0 : 1;
        for (int i = startIdx; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector2 p = Quad(from, ctrl, to, t);
            Vector2 d = p - circleCenter;
            float max = radiusLimit * ShakeLimit;
            if (d.magnitude > max)
                p = circleCenter + d.normalized * max;
            samples.Add(p);
        }
    }

    private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    private static float PolyLength(List<Vector2> pts, int from, int to)
    {
        float len = 0f;
        int end = Mathf.Min(to, pts.Count - 1);
        for (int i = from; i < end; i++)
            len += Vector2.Distance(pts[i], pts[i + 1]);
        return len;
    }
}
