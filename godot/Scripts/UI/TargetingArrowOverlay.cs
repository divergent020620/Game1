using Godot;

/// <summary>
/// StS2-style quadratic Bezier targeting arrow drawn over the combat viewport when dragging
/// or aiming a single-target card or potion. Pure Vector2 _Draw(), zero art assets.
/// </summary>
public partial class TargetingArrowOverlay : Control
{
    public bool IsArrowActive { get; private set; }
    public Vector2 OriginGlobal { get; private set; }
    public Vector2 TargetGlobal { get; private set; }
    public bool IsTargetLocked { get; private set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 100;
    }

    public void ShowArrow(Vector2 originGlobal, Vector2 targetGlobal, bool isTargetLocked)
    {
        IsArrowActive = true;
        OriginGlobal = originGlobal;
        TargetGlobal = targetGlobal;
        IsTargetLocked = isTargetLocked;
        QueueRedraw();
    }

    public void HideArrow()
    {
        if (!IsArrowActive) return;
        IsArrowActive = false;
        IsTargetLocked = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!IsArrowActive) return;

        Transform2D inv = GetGlobalTransformWithCanvas().AffineInverse();
        Vector2 start = inv * OriginGlobal;
        Vector2 end = inv * TargetGlobal;

        Vector2 mid = (start + end) * 0.5f;
        float lift = Mathf.Clamp(start.DistanceTo(end) * 0.35f, 40f, 180f);
        Vector2 control = new Vector2(mid.X, Mathf.Min(start.Y, end.Y) - lift);

        Color arrowColor = IsTargetLocked
            ? new Color("e84a3c") // Locked crimson
            : new Color("d9b45b"); // Aiming gold

        const int segments = 18;
        Vector2 prev = start;
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 pt = SampleQuadratic(start, control, end, t);
            float radius = Mathf.Lerp(3.5f, 7.5f, t);
            DrawCircle(pt, radius, arrowColor);
            if (i < segments)
            {
                DrawLine(prev, pt, arrowColor with { A = 0.45f }, 2.5f, antialiased: true);
            }
            prev = pt;
        }

        // Arrowhead aligned with final tangent
        Vector2 tangent = (end - SampleQuadratic(start, control, end, 0.92f)).Normalized();
        if (tangent.LengthSquared() < 0.001f) tangent = Vector2.Up;
        Vector2 perp = new Vector2(-tangent.Y, tangent.X);

        Vector2 tip = end + tangent * 10f;
        Vector2 left = end - tangent * 14f + perp * 11f;
        Vector2 right = end - tangent * 14f - perp * 11f;
        DrawColoredPolygon([tip, left, right], arrowColor);
    }

    private static Vector2 SampleQuadratic(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }
}
