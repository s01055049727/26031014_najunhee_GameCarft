using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

// 이미지와 글꼴 로딩, 전투 화면과 메뉴 표시
sealed class UIManager : IDisposable
{
    private static readonly Color4 White = new(1, 1, 1, 1);
    private static readonly Color4 Panel = new(0.035f, 0.055f, 0.075f, 0.87f);
    private static readonly Color4 Mint = new(0.44f, 1, 0.78f, 1);
    private readonly ID2D1HwndRenderTarget _target;
    private readonly ID2D1SolidColorBrush _brush;
    private readonly G2Font _text;
    private readonly G2Font _title;
    private readonly List<G2Texture> _textures = new();
    private readonly G2Texture _background, _panel, _start, _restart, _over, _clear;
    private readonly G2Texture _heart, _emptyHeart, _slime, _slimeIdle, _soldier;
    private readonly int _idleFrames;
    private readonly Rect _screen;
    private readonly Rect _action;

    public UIManager(GameMain app)
    {
        _target = app.RenderTarget;
        _screen = new Rect(0, 0, app.ScreenSize.Width, app.ScreenSize.Height);
        _action = new Rect(_screen.Width / 2 - 98, 385, 196, 60);
        _brush = _target.CreateSolidColorBrush(White);
        _text = new G2Font("Segoe UI", 22, textAlignment: TextAlignment.Center,
            paragraphAlignment: ParagraphAlignment.Center);
        _title = new G2Font("Segoe UI", 43, textAlignment: TextAlignment.Center,
            paragraphAlignment: ParagraphAlignment.Center);

        try
        {
            _background = Load("bg/backgraund.png");
            _panel = Load("ui/menu.png");
            _start = Load("button/start_button.png");
            _restart = Load("button/restart_button.png");
            _over = Load("ui/game_over.png");
            _clear = Load("ui/gmae_clear.png");
            _heart = Load("hp/heart.png");
            _emptyHeart = Load("hp/empty_heart.png");
            _slime = Load("player/Monster_Slime_Walk-Sheet.png");
            _slimeIdle = Load("player/Monster_Slime_Idle-Sheet.png");
            using var idleSheet = System.Drawing.Image.FromFile(_slimeIdle.FilePath);
            _idleFrames = idleSheet.Width / 96;
            _soldier = Load("enemy/Human_Soldier_Sword_Shield_Walk-Sheet.png");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private G2Texture Load(string path)
    {
        var texture = new G2Texture($"resource/{path}");
        _textures.Add(texture);
        return texture;
    }

    public bool ActionContains(PointF point) => Contains(_action, point);

    // 클릭 위치로 강화 카드 번호 확인
    public int UpgradeAt(PointF point, int optionCount)
    {
        for (int index = 0; index < optionCount; index++)
        {
            if (Contains(UpgradeCard(index), point))
                return index;
        }
        return -1;
    }

    private static bool Contains(Rect rect, PointF point) =>
        point.X >= rect.X && point.X < rect.X + rect.Width &&
        point.Y >= rect.Y && point.Y < rect.Y + rect.Height;

    private Rect UpgradeCard(int index) => new(_screen.Width / 2 - 382 + 260 * index, 285, 244, 112);

    public void Draw(GameManager game, PointF pointer)
    {
        _background.Draw(_screen, new Rect(0, 0, 1672, 941));
        if (game.State != GameState.Menu)
        {
            DrawArena(game);
            DrawHud(game);
        }
        if (game.State == GameState.LevelUp)
            DrawUpgradeChoices(game, pointer);
        else if (game.State != GameState.Playing)
            DrawOverlay(game);
    }

    // 전투 화면 표시 순서: 구슬, 적, 플레이어, 투사체
    private void DrawArena(GameManager game)
    {
        int frame = (int)(game.Elapsed * 12) % 8;
        foreach (ExperienceOrb orb in game.Orbs)
        {
            (Color4 color, float radius) = orb.Kind switch
            {
                EnemyKind.Boss => (new Color4(1, 0.47f, 0.9f, 1), 10f),
                EnemyKind.Strong => (new Color4(1, 0.78f, 0.25f, 1), 7f),
                _ => (new Color4(0.35f, 0.79f, 1, 1), 5f)
            };
            Oval(orb.Position, radius + 2, radius + 2, Panel);
            Oval(orb.Position, radius, radius, color);
            Oval(orb.Position + new Vector2(-1, -1), radius * 0.35f, radius * 0.35f, White);
        }

        foreach (Enemy enemy in game.Enemies)
        {
            float size = enemy.Radius * 3.4f;
            Color4 aura = enemy.Kind switch
            {
                EnemyKind.Boss => new Color4(0.98f, 0.17f, 0.35f, 0.85f),
                EnemyKind.Strong => new Color4(1, 0.63f, 0.16f, 0.8f),
                _ => new Color4(0.07f, 0.13f, 0.21f, 0.66f)
            };
            Oval(enemy.Position + new Vector2(0, enemy.Radius * 0.65f), enemy.Radius, enemy.Radius * 0.45f, aura);
            Sprite(_soldier, enemy.Position, size, frame, enemy.FacingLeft);
        }

        Player player = game.Player;
        Oval(player.Position + new Vector2(0, 9), 16, 7, new Color4(0.05f, 0.2f, 0.17f, 0.8f));
        int idleFrame = (int)(game.Elapsed * 7) % _idleFrames;
        Sprite(player.Moving ? _slime : _slimeIdle, player.Position, 63, player.Moving ? frame : idleFrame);

        foreach (Projectile shot in game.Projectiles)
        {
            Oval(shot.Position, 9, 9, new Color4(0.2f, 1, 0.66f, 0.35f));
            Oval(shot.Position, Projectile.Radius, Projectile.Radius, Mint);
            Oval(shot.Position, 2.5f, 2.5f, White);
        }
    }

    // 스프라이트 시트에서 현재 프레임을 잘라 표시하고 좌우 반전
    private void Sprite(G2Texture texture, Vector2 position, float size, int frame, bool flip = false)
    {
        Matrix3x2 transform = _target.Transform;
        if (flip)
            _target.Transform = Matrix3x2.CreateScale(-1, 1, position) * transform;
        texture.Draw(new Rect(position.X - size / 2, position.Y - size / 2, size, size),
            new Rect(frame * 96 + 32, 32, 32, 32), interpolationMode: BitmapInterpolationMode.NearestNeighbor);
        _target.Transform = transform;
    }

    // 체력, 레벨, 경험치, 점수, 남은 시간 표시
    private void DrawHud(GameManager game)
    {
        Rect hp = new(18, 18, 218, 48);
        Fill(hp, Panel);
        G2Texture heart = game.Player.HP > 0 ? _heart : _emptyHeart;
        heart.Draw(new Rect(27, 26, 27, 27), new Rect(0, 0, 32, 32),
            interpolationMode: BitmapInterpolationMode.NearestNeighbor);
        Fill(new Rect(61, 52, 160, 5), new Color4(0.31f, 0.15f, 0.19f, 1));
        if (game.Player.HP > 0)
            Fill(new Rect(61, 52, 160f * game.Player.HP / Player.MaxHP, 5),
                new Color4(1, 0.3f, 0.4f, 1));
        _text.DrawText($"HP {game.Player.HP} / 100", new Rect(56, 19, 168, 34), White);

        Rect score = new(_screen.Width - 210, 18, 192, 48);
        Fill(score, Panel);
        _text.DrawText($"SCORE {game.Score:N0}", score, White);

        Rect xp = new(_screen.Width / 2 - 142, 18, 284, 48);
        Fill(xp, Panel);
        _text.DrawText($"LV {game.Level}   XP {game.Experience:0.#} / {game.ExperienceRequired}",
            new Rect(xp.X, 19, xp.Width, 34), White);
        Fill(new Rect(xp.X + 12, 53, 260, 5), new Color4(0.15f, 0.28f, 0.34f, 1));
        float progress = Math.Min(1f, (float)game.Experience / game.ExperienceRequired);
        if (progress > 0)
            Fill(new Rect(xp.X + 12, 53, 260 * progress, 5), Mint);

        Rect timer = new(_screen.Width / 2 - 70, _screen.Height - 65, 140, 47);
        Fill(timer, Panel);
        int seconds = (int)Math.Ceiling(GameManager.Duration - game.Elapsed);
        _text.DrawText($"{seconds / 60:00}:{seconds % 60:00}", timer, seconds <= 10 ? new Color4(1, 0.41f, 0.39f, 1) : White);
    }

    // 배경 어둡게 처리, 강화 카드 표시, 마우스를 올린 카드 강조
    private void DrawUpgradeChoices(GameManager game, PointF pointer)
    {
        Fill(_screen, new Color4(0.02f, 0.03f, 0.04f, 0.74f));
        float center = _screen.Width / 2;
        _title.DrawText($"레벨 {game.Level}", new Rect(center - 270, 152, 540, 65), Mint);
        _text.DrawText("강화를 선택하세요", new Rect(center - 270, 217, 540, 44), White);

        for (int index = 0; index < game.UpgradeChoices.Count; index++)
        {
            (string title, string effect) = game.UpgradeChoices[index] switch
            {
                Upgrade.Pierce => ("추가 관통", "관통 대상 +1"),
                Upgrade.Projectile => ("추가 투사체", "공격당 투사체 +1"),
                Upgrade.MoveSpeed => ("이동 속도 증가", "기본 이동 속도 +10%"),
                Upgrade.Experience => ("경험치 획득량 증가", "기본 획득량 +10%"),
                Upgrade.AttackSpeed => ("공격 속도 증가", "기본 공격 속도 +15%"),
                _ => throw new InvalidOperationException("Unknown upgrade")
            };
            Rect card = UpgradeCard(index);
            bool hover = Contains(card, pointer);
            Fill(card, hover ? Mint : new Color4(0.36f, 0.57f, 0.59f, 1));
            Fill(new Rect(card.X + 2, card.Y + 2, card.Width - 4, card.Height - 4),
                hover ? new Color4(0.11f, 0.28f, 0.27f, 1) : Panel);
            _text.DrawText(title, new Rect(card.X, card.Y + 13, card.Width, 37), Mint);
            _text.DrawText(effect, new Rect(card.X, card.Y + 57, card.Width, 37), White);
        }
    }

    // 시작 화면 또는 승패, 최종 점수, 재시작 버튼 표시
    private void DrawOverlay(GameManager game)
    {
        Fill(_screen, new Color4(0.02f, 0.03f, 0.04f, 0.58f));
        float center = _screen.Width / 2;
        _panel.Draw(new Rect(center - 262, 145, 524, 350), new Rect(0, 0, 543, 541));
        if (game.State == GameState.Menu)
        {
            _title.DrawText("WORLD DISASTER", new Rect(center - 240, 203, 480, 78), White);
            _text.DrawText("WASD  Move     ESC  Exit", new Rect(center - 220, 303, 440, 42), White);
            _start.Draw(_action, new Rect(0, 0, 168, 54));
            return;
        }

        if (game.State == GameState.Cleared)
            _clear.Draw(new Rect(center - 198, 224, 396, 53), new Rect(0, 0, 655, 87));
        else
            _over.Draw(new Rect(center - 198, 221, 396, 59), new Rect(0, 0, 834, 124));
        _text.DrawText($"FINAL SCORE   {game.Score:N0}", new Rect(center - 220, 302, 440, 48), White);
        _restart.Draw(_action, new Rect(0, 0, 451, 137));
    }

    private void Fill(Rect rect, Color4 color)
    {
        _brush.Color = color;
        _target.FillRectangle(rect, _brush);
    }

    private void Oval(Vector2 position, float radiusX, float radiusY, Color4 color)
    {
        _brush.Color = color;
        _target.FillEllipse(new Ellipse(position, radiusX, radiusY), _brush);
    }

    public void Dispose()
    {
        foreach (G2Texture texture in _textures)
            texture.Dispose();
        _title.Dispose();
        _text.Dispose();
        _brush.Dispose();
    }
}
