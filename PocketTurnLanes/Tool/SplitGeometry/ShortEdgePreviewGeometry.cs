using Colossal.Mathematics;
using Unity.Mathematics;

namespace PocketTurnLanes.Tool.SplitGeometry
{
    internal struct ShortEdgePreviewGeometry
    {
        public Bezier4x3 Pocket;
        public Bezier4x3 Outer;
        public float3 Split;
        public float PocketLength;
        public float OuterLength;

        // The merge follows the source or the opposite target. Each preview definition
        // still follows its own edge direction, including any target inversion.
        public static bool TryCreate(
            Bezier4x3 merged, float splitPosition, bool intersectionAtStart,
            bool pocketStartsAtSplit, bool outerStartsAtSplit, out ShortEdgePreviewGeometry geometry)
        {
            geometry = default;
            if (!(splitPosition > 0f && splitPosition < 1f))
            {
                return false;
            }

            MathUtils.Divide(merged, out Bezier4x3 first, out Bezier4x3 second, splitPosition);
            Bezier4x3 pocket = intersectionAtStart ? first : MathUtils.Invert(second);
            Bezier4x3 outer = intersectionAtStart ? second : MathUtils.Invert(first);
            if (!Usable(pocket) || !Usable(outer))
            {
                return false;
            }

            geometry.Split = pocket.d;
            geometry.Pocket = pocketStartsAtSplit ? MathUtils.Invert(pocket) : pocket;
            geometry.Outer = outerStartsAtSplit ? outer : MathUtils.Invert(outer);
            geometry.PocketLength = MathUtils.Length(pocket);
            geometry.OuterLength = MathUtils.Length(outer);
            return math.isfinite(geometry.PocketLength) && math.isfinite(geometry.OuterLength) &&
                   geometry.PocketLength > 0.01f && geometry.OuterLength > 0.01f;
        }

        private static bool Usable(Bezier4x3 curve)
        {
            return math.all(math.isfinite(curve.a)) && math.all(math.isfinite(curve.b)) &&
                   math.all(math.isfinite(curve.c)) && math.all(math.isfinite(curve.d)) &&
                   math.lengthsq((curve.b - curve.a).xz) > 1e-6f &&
                   math.lengthsq((curve.d - curve.c).xz) > 1e-6f;
        }
    }
}
