using Godot;

public partial class CinematicHudView
{
    private void Card(CinemaCardData? card, Rect2 bounds, Color accent, float alpha)
    {
        IAPunkTheme.DrawFrame(this, IAPunkTile.Card, bounds, alpha);
        if (card is null)
        {
            Text("SEM CARTA", bounds, 22, new Color(Paper, alpha), HorizontalAlignment.Center);
            return;
        }

        float pad = Math.Min(Math.Max(18, 14 * Unit), Math.Min(bounds.Size.X, bounds.Size.Y) * .22f);
        var inner = bounds.Grow(-pad);
        float side = Math.Min(inner.Size.Y, inner.Size.X * .24f);
        var art = new Rect2(inner.Position.X, inner.GetCenter().Y - side / 2, side, side);
        if (card.Art is { } texture)
        {
            if (!artRegions.TryGetValue(texture, out var used))
            {
                using var image = texture.GetImage();
                var region = image.GetUsedRect();
                artRegions[texture] = used = new Rect2(region.Position, region.Size);
            }
            float fit = Math.Min(side / Math.Max(1, used.Size.X), side / Math.Max(1, used.Size.Y));
            var size = used.Size * fit;
            DrawTextureRectRegion(texture, new Rect2(art.GetCenter() - size / 2, size), used, new Color(1, 1, 1, alpha));
        }
        else
        {
            DrawLine(art.Position + new Vector2(.20f, .80f) * side,
                art.Position + new Vector2(.80f, .15f) * side, new Color(accent, alpha), 5 * Unit, true);
            DrawLine(art.GetCenter() - new Vector2(.25f, 0) * side,
                art.GetCenter() + new Vector2(.10f, .25f) * side, new Color(accent, alpha), 3 * Unit, true);
        }

        float x = art.End.X + Math.Min(10 * Unit, inner.Size.X * .06f);
        float w = inner.End.X - x;
        float y = inner.Position.Y;
        float h = inner.Size.Y;
        float textScale = h / Math.Max(.1f, Unit);
        Text(card.Name, new Rect2(x, y, w, h * .35f), Math.Min(24, textScale * .34f), new Color(Paper, alpha));
        DrawLine(new Vector2(x, y + h * .39f), new Vector2(inner.End.X, y + h * .39f), new Color(Gold, alpha * .8f), Unit);
        float spacing = Math.Min(23 * Unit, w / Math.Max(1, card.CoinCount));
        float radius = Math.Min(Math.Min(7 * Unit, h * .11f), spacing * .37f);
        for (int i = 0; i < card.CoinCount; i++)
        {
            bool destroyed = card.Coins.FirstOrDefault(coin => coin.Index == i + 1)?.Destroyed == true;
            var center = new Vector2(x + (i + .5f) * spacing, y + h * .57f);
            DrawCircle(center, radius, new Color(destroyed ? new Color("44372c") : Gold, alpha));
            if (destroyed)
            {
                var mark = new Vector2(radius, radius) * .66f;
                DrawLine(center - mark, center + mark, new Color(Red, alpha), 2 * Unit);
            }
        }
        Text(card.Element, new Rect2(x, y + h * .72f, w * .46f, h * .28f),
            Math.Min(13, textScale * .24f), new Color(Gold, alpha));
        Text($"PODER {card.CurrentPower}", new Rect2(x + w * .46f, y + h * .72f, w * .54f, h * .28f),
            Math.Min(18, textScale * .26f), new Color(Paper, alpha), HorizontalAlignment.Right);
    }

    private void DrawIAPunkHeader(CinemaHudData data, float top, float shift, float alpha)
    {
        float y = 4 * Unit - shift;
        float h = Math.Max(1, top - 8 * Unit);
        DrawIAPunkVitals(new Rect2(Size.X * .014f, y, Size.X * .348f, h),
            data.PlayerName, data.PlayerHp, data.PlayerMax, data.PlayerSp, data.PlayerStatus, true, alpha);
        DrawIAPunkVitals(new Rect2(Size.X * .638f, y, Size.X * .348f, h),
            data.EnemyName, data.EnemyHp, data.EnemyMax, data.EnemySp, data.EnemyStatus, false, alpha);

        var plate = new Rect2(Size.X * .375f, y, Size.X * .25f, h);
        IAPunkTheme.DrawFrame(this, IAPunkTile.Clash, plate, alpha);
        string count = $"CLASH {Math.Max(1, Director.Clash):00} / {Math.Max(1, Director.ClashCount):00}";
        Text(count, new Rect2(plate.Position.X + 12 * Unit, y + h * .12f, plate.Size.X - 24 * Unit, h * .37f),
            Math.Min(27, h / Math.Max(.1f, Unit) * .38f), new Color(IAPunkTheme.Paper, alpha), HorizontalAlignment.Center);

        string compare = data.PlayerCoin is { Spinning: false, Value: int left } &&
            data.EnemyCoin is { Spinning: false, Value: int right }
            ? $"{left} × {right}" : $"RODADA {data.Round:00}";
        Text(compare, new Rect2(plate.Position.X + 12 * Unit, y + h * .55f, plate.Size.X - 24 * Unit, h * .26f),
            Math.Min(21, h / Math.Max(.1f, Unit) * .32f), new Color(IAPunkTheme.Amber, alpha), HorizontalAlignment.Center);
    }

    private void DrawIAPunkVitals(Rect2 box, string name, int hp, int max, int? spirit, string status, bool player, float alpha)
    {
        var tile = player ? IAPunkTile.Player : IAPunkTile.Rival;
        IAPunkTheme.DrawFrame(this, tile, box, alpha);
        float pad = Math.Max(15 * Unit, 13);
        float x = box.Position.X + pad;
        float width = Math.Max(1, box.Size.X - 2 * pad);
        float height = box.Size.Y;
        float y = box.Position.Y;
        float unit = Math.Max(.1f, Unit);

        Text(name.ToUpperInvariant(), new Rect2(x, y + height * .07f, width, height * .25f),
            Math.Min(Settings.NameSize, height / unit * .29f), new Color(player ? IAPunkTheme.Player : IAPunkTheme.Rival, alpha));
        Text($"HP {hp}/{max}", new Rect2(x, y + height * .35f, width * .43f, height * .22f),
            Math.Min(Settings.StatusSize, height / unit * .25f), new Color(IAPunkTheme.Paper, alpha));
        Hp(new Rect2(x + width * .46f, y + height * .39f, width * .54f, Math.Max(8 * Unit, height * .13f)),
            hp, max, IAPunkTheme.Health, alpha);

        if (spirit is int sp)
        {
            Text($"SP {sp:+0;-0;0}", new Rect2(x, y + height * .65f, width * .25f, height * .20f),
                Math.Min(Settings.StatusSize, height / unit * .23f), new Color(IAPunkTheme.Cyan, alpha));
            DuelSpMeter.DrawFor(this, new Rect2(x + width * .26f, y + height * .71f, width * .37f, Math.Max(3, height * .08f)),
                sp, alpha);
        }
        float statusLeft = spirit.HasValue ? .65f : 0;
        Text(status, new Rect2(x + width * statusLeft, y + height * .65f, width * (1 - statusLeft), height * .20f),
            Math.Min(14, height / unit * .18f), new Color(IAPunkTheme.Muted, alpha), HorizontalAlignment.Right);
    }
}

