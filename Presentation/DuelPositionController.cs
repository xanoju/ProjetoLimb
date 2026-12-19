namespace Threadbound.Presentation;

public sealed record VisualBounds(float Left, float Top, float Right, float Bottom) {
    public VisualBounds Offset(float x, float y) => new(Left + x, Top + y, Right + x, Bottom + y);
}
public sealed record ActorRenderInput(float RootX, float FloorY, float Aspect, ActorVisualDefinition Definition, MotionPose Motion, float Angle, int Facing);
public sealed record ActorRenderPlacement(float X, float Y, VisualBounds Bounds);
public sealed record DuelRenderPlacement(ActorRenderPlacement Player, ActorRenderPlacement Enemy);
public sealed record DuelCameraFrame(float Center, float Zoom);

// Conservative bounds include the complete transformed sprite rectangle, not just its torso.
public static class DuelPositionController {
    public const float VisibleLeft = 140, VisibleRight = 1300, VisibleTop = 145, VisibleBottom = 565;
    public static VisualBounds RelativeBounds(ActorRenderInput actor) {
        float width = actor.Definition.Height * actor.Aspect, height = actor.Definition.Height;
        float left = -actor.Definition.PivotX * width, top = -actor.Definition.PivotY * height;
        float c = MathF.Cos(actor.Angle), s = MathF.Sin(actor.Angle);
        var points = new[] { (left, top), (left + width, top), (left, top + height), (left + width, top + height) }
            .Select(p => (X: p.Item1 * actor.Motion.ScaleX * c - p.Item2 * actor.Motion.ScaleY * s, Y: p.Item1 * actor.Motion.ScaleX * s + p.Item2 * actor.Motion.ScaleY * c)).ToArray();
        return new(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }
    public static DuelRenderPlacement Place(ActorRenderInput player, ActorRenderInput enemy, string? soloAttacker) {
        var p = RelativeBounds(player); var e = RelativeBounds(enemy);
        float px = player.RootX + player.Motion.X * player.Facing, ex = enemy.RootX + enemy.Motion.X * enemy.Facing;
        float py = Math.Clamp(player.FloorY + player.Motion.Y, VisibleTop - p.Top, VisibleBottom - p.Bottom);
        float ey = Math.Clamp(enemy.FloorY + enemy.Motion.Y, VisibleTop - e.Top, VisibleBottom - e.Bottom);
        float overlap = px + p.Right + Math.Max(player.Definition.Clearance, enemy.Definition.Clearance) - ex - e.Left;
        if (overlap > 0) {
            if (soloAttacker == "player") px -= overlap;
            else if (soloAttacker == "enemy") ex += overlap;
            else { px -= overlap / 2; ex += overlap / 2; }
        }
        float shift = Math.Max(0, VisibleLeft - (px + p.Left)); px += shift; ex += shift;
        shift = Math.Max(0, ex + e.Right - VisibleRight); px -= shift; ex -= shift;
        if (px + p.Left < VisibleLeft - .01f) throw new InvalidDataException("Sprites não cabem na arena com os pivôs e escalas configurados.");
        return new(new(px, py, p.Offset(px, py)), new(ex, ey, e.Offset(ex, ey)));
    }
}
public static class DuelCameraDirector {
    public static DuelCameraFrame Frame(DuelRenderPlacement placement, float desiredCenter, float desiredZoom) {
        float left = placement.Player.Bounds.Left, right = placement.Enemy.Bounds.Right;
        float top = Math.Min(placement.Player.Bounds.Top, placement.Enemy.Bounds.Top);
        float zoom = Math.Min(Math.Min(desiredZoom, 1320 / Math.Max(1, right - left)), 411 / Math.Max(1, 556 - top));
        zoom = Math.Clamp(zoom, .65f, 1.24f);
        float half = 660 / zoom;
        float minimum = right - half, maximum = left + half;
        float center = minimum > maximum ? (left + right) / 2 : Math.Clamp(desiredCenter, minimum, maximum);
        return new(center, zoom);
    }
}
