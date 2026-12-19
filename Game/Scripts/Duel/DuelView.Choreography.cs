using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private void DrawChoreography() {
        if (SharedExchange is { } exchange) {
            // Video strikes already contain their blade trails. Keep the common
            // contact flash, without painting the old portrait's synthetic blade.
            if(videoGeometry.ContainsKey(playerRender.Texture))return;
            // Both strike trails are attached to the actual transformed weapon tips. Their
            // brief connecting glints converge at the same marker used by the reveal.
            if (!ReducedMotion && SharedTime <= exchange.Contact + .065 && exchange.Contact > 0) {
                float phase = (float)Math.Clamp(SharedTime / exchange.Contact, 0, 1);
                float pulse = phase * phase * (3 - 2 * phase);
                float reach = Mathf.SmoothStep(.35f, 1f, phase);
                float after = SharedTime > exchange.Contact ? (float)Math.Clamp(1 - (SharedTime - exchange.Contact) / .065, 0, 1) : 1;
                ArenaTransform(Vector2.Zero);
                foreach (bool player in new[] { true, false }) {
                    // The supplied knight artwork already contains its red strike arc.
                    // Its blade points backwards in several frames, so connecting that
                    // tip to the contact point would draw a false line across its body.
                    if (player) continue;
                    Vector2 hand = WeaponPoint(player, true), tip = WeaponPoint(player, false);
                    string actor = player ? "player" : "enemy";
                    var segment = simultaneous.SegmentAt(actor, SharedTime)!;
                    var clip = animationData.Clip(segment.Coin.Clip);
                    Color accent = clip.Color == "blue" ? Blue : clip.Color == "red" ? Red : Gold;
                    float facing = player ? 1 : -1;
                    // The sweep recedes behind the blade, giving each flat sprite a readable
                    // forward action without playing extra preparation clips. The chosen
                    // clip still supplies its own colour and directional effect.
                    Vector2 sweep = clip.Effect switch {
                        "diagonal" => new Vector2(facing * 39, 31),
                        "horizontal" => new Vector2(facing * 48, 2),
                        "vertical" => new Vector2(facing * 12, 42),
                        "thrust" => new Vector2(facing * 52, 5),
                        "guard_arc" => new Vector2(facing * 19, -35),
                        "crescent" => new Vector2(facing * 30, -36),
                        "burst" => new Vector2(facing * 43, -16),
                        _ => new Vector2(facing * 35, 14)
                    };
                    Vector2 trail = tip - sweep * (.45f + .55f * pulse);
                    float strength = pulse * after;
                    if (strength > .01f) {
                        DrawLine(trail, tip, new Color(accent, .38f * strength), clip.Effect == "thrust" ? 6 : 9, true);
                        DrawLine(trail, tip, new Color(Pale, .8f * strength), 2, true);
                        if (clip.Effect is "horizontal" or "thrust" or "burst") {
                            var side = new Vector2(-sweep.Y, sweep.X).Normalized() * 6;
                            DrawLine(trail + side, tip, new Color(accent, .32f * strength), 2, true);
                            DrawLine(trail - side, tip, new Color(accent, .32f * strength), 2, true);
                        }
                        DrawLine(hand, tip, new Color(accent, .24f * strength), 5, true);
                    }
                    // A brief glint starts exactly at the visible blade tip; avoid a
                    // degenerate polygon when the tip already meets the contact marker.
                    Vector2 meeting = tip.Lerp(WeaponContactPoint, reach);
                    float width = (2 + pulse * 2) * after;
                    float glow = reach * after;
                    if (glow > .01f && width > .01f && tip.DistanceSquaredTo(meeting) > .01f) {
                        DrawLine(tip, meeting, new Color(accent, .50f * glow), width * 2, true);
                        DrawLine(tip, meeting, new Color(Pale, .78f * glow), 1.5f, true);
                    }
                }
                LocalTransform(Vector2.Zero, 0, Vector2.One);
            }
            return;
        }
        if (activeStep is null || activeStep.Clip.StartsWith('@') || activeRig?.Definition is null) return;
        if(activeStep.Skill!="angel_special")DrawCoinMotion(activeStep.Actor, activeRig!.Definition!, activeRig.Pose);

    }
    private void DrawCoinMotion(string actor, AnimationClipDefinition clip, MotionPose pose) {
        float facing = actor == "player" ? 1 : -1;
        var place = actor == "player" ? arenaPlacement.Player : arenaPlacement.Enemy;
        Vector2 center = new(place.X + facing * 80, place.Y - 124);
        Color color = clip.Color == "blue" ? Blue : clip.Color == "red" ? Red : Gold;
        float alpha = Math.Clamp(pose.Trail, 0, 1);
        ArenaTransform(Vector2.Zero);
        if (!ReducedMotion && alpha > .02) {
            Color glow = new(color, alpha * .85f);
            switch (clip.Effect) {
                case "diagonal":
                    DrawLine(center + new Vector2(-75 * facing, -85), center + new Vector2(90 * facing, 55), new Color(color, alpha * .2f), 23, true);
                    DrawLine(center + new Vector2(-75 * facing, -85), center + new Vector2(90 * facing, 55), glow, 5, true); break;
                case "horizontal":
                    for (int i = -1; i <= 1; i++) DrawLine(center + new Vector2(-115 * facing, 35 + i * 13), center + new Vector2(115 * facing, 25 + i * 13), new Color(color, alpha * (i == 0 ? .9f : .3f)), i == 0 ? 6 : 2, true); break;
                case "vertical":
                    DrawArc(center, 90, facing > 0 ? -1.5f : 1.6f, facing > 0 ? 1.4f : 4.6f, 45, new Color(color, alpha * .2f), 24, true);
                    DrawArc(center, 90, facing > 0 ? -1.5f : 1.6f, facing > 0 ? 1.4f : 4.6f, 45, glow, 5, true); break;
                case "thrust":
                    DrawColoredPolygon([center + new Vector2(-65 * facing, -12), center + new Vector2(145 * facing, 5), center + new Vector2(-65 * facing, 17)], new Color(color, alpha * .5f));
                    DrawLine(center - new Vector2(70 * facing, 0), center + new Vector2(145 * facing, 5), glow, 3, true); break;
                case "guard_arc":
                    DrawArc(center, 70, -1.6f, 1.6f, 42, glow, 6, true);
                    DrawArc(center, 82, -1.3f, 1.3f, 36, new Color(color, alpha * .35f), 3, true); break;
                case "crescent": case "burst":
                    DrawArc(center, 130, -2.6f, 2.5f, 64, new Color(color, alpha * .25f), 25, true);
                    DrawArc(center, 130, -2.6f, 2.5f, 64, glow, 7, true);
                    DrawArc(center, 150, -1.6f, 1.6f, 50, new Color(color, alpha * .5f), 3, true); break;
            }
            if (clock - contactAt < .16) {
                Vector2 point = SharedExchange is not null ? WeaponContactPoint : center;
                for (int i = 0; i < 7; i++) { float a = i * Mathf.Tau / 7; DrawLine(point + Vector2.FromAngle(a) * 10, point + Vector2.FromAngle(a) * 43, glow, 2, true); }
                if (SharedExchange is not null) DrawArc(point, 35, -1.8f, 1.8f, 28, new Color(Blue, alpha * .6f), 3, true);
            }
        }
        LocalTransform(Vector2.Zero, 0, Vector2.One);
    }
}
