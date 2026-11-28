using System.Numerics;

// 게임 프레임워크와 전투 로직 연결, 입력·화면·효과음 처리
class GameMain : G2AppBase
{
    private readonly Dictionary<GameSound, G2Audio> _sounds = new();
    private GameManager _game = null!;
    private UIManager? _ui;

    public override Size ScreenSize => GameGlobal.ScreenSize;
    public override string GameName => GameGlobal.GameName;

    protected override void Initialize()
    {
        _game = new GameManager(new Vector2(ScreenSize.Width, ScreenSize.Height), PlaySound);
        _ui = new UIManager(this);

        // 오디오 장치가 없으면 효과음 로딩 생략
        if (G2AudioContext.Instance?.Audio is null)
            return;

        LoadSound(GameSound.Shot, "Retro/throw.wav");
        LoadSound(GameSound.EnemyHit, "Combat and Gore/punch_2.wav");
        LoadSound(GameSound.EnemyDown, "Retro/explosion_small.wav");
        LoadSound(GameSound.PlayerHit, "Retro/hurt.wav");
        LoadSound(GameSound.Defeat, "Retro/lose.wav");
        LoadSound(GameSound.Victory, "Musical Effects/8_bit_level_complete.wav");
    }

    private void LoadSound(GameSound sound, string path) =>
        _sounds.Add(sound, new G2Audio($"resource/sound/400 Sounds Pack/{path}"));

    private void PlaySound(GameSound sound)
    {
        if (_sounds.TryGetValue(sound, out G2Audio? audio))
            audio.Play();
    }

    protected override void Update()
    {
        if (Input.IsKeyDown(Keys.Escape))
        {
            Close();
            return;
        }

        // 전투와 타이머를 멈춘 상태에서 강화 선택 처리
        if (_game.State == GameState.LevelUp)
        {
            if (Input.IsButtonDown(MouseButtons.Left))
                _game.ChooseUpgrade(_ui!.UpgradeAt(Input.MousePosition, _game.UpgradeChoices.Count));
            return;
        }

        // 시작 화면과 결과 화면의 새 게임 버튼 처리
        if (_game.State != GameState.Playing)
        {
            if (Input.IsButtonDown(MouseButtons.Left) && _ui!.ActionContains(Input.MousePosition))
            {
                foreach (G2Audio sound in _sounds.Values)
                    sound.Stop();
                _game.Start();
            }
            return;
        }

        Vector2 movement = new(Axis(Keys.D, Keys.A), Axis(Keys.S, Keys.W));
        _game.Update(movement, (float)DeltaTime);
    }

    // 반대 방향 키 입력을 하나의 이동 축으로 합산
    private int Axis(Keys positive, Keys negative) =>
        (Input.IsKeyPress(positive) || Input.IsKeyDown(positive) ? 1 : 0) -
        (Input.IsKeyPress(negative) || Input.IsKeyDown(negative) ? 1 : 0);

    protected override void Render() => _ui!.Draw(_game, Input.MousePosition);

    public override void Dispose()
    {
        foreach (G2Audio sound in _sounds.Values)
            sound.Dispose();
        _ui?.Dispose();
        base.Dispose();
    }
}
