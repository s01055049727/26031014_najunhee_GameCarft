using System.Numerics;

// 현재 화면과 전투 진행 여부를 결정하는 게임 상태
enum GameState { Menu, Playing, LevelUp, GameOver, Cleared }
enum EnemyKind { Normal, Strong, Boss }
enum GameSound { Shot, EnemyHit, EnemyDown, PlayerHit, Defeat, Victory }
enum Upgrade { Pierce, Projectile, MoveSpeed, Experience, AttackSpeed }

// 구슬의 위치, 적 등급, 기본 경험치
readonly record struct ExperienceOrb(Vector2 Position, EnemyKind Kind, int Value);

// 플레이어와 적의 공통 속성인 위치, 체력, 충돌 반경
abstract class Character(Vector2 position, int hp, float radius)
{
    public Vector2 Position { get; protected set; } = position;
    public int HP { get; private set; } = hp;
    public float Radius { get; } = radius;

    public void Damage(int amount) => HP = Math.Max(0, HP - amount);

    protected void RestoreHealth(int amount, int maximum) => HP = Math.Min(maximum, HP + amount);
}

// 플레이어 이동과 레벨업 능력치 관리
sealed class Player(Vector2 position) : Character(position, MaxHP, 16)
{
    public const int MaxHP = 100;
    public bool Moving { get; private set; }
    public int ExtraPierce { get; private set; }
    public int ProjectileCount { get; private set; } = 1;
    public float MoveSpeed { get; private set; } = 225;
    public decimal ExperienceMultiplier { get; private set; } = 1;
    public float AttackSpeedMultiplier { get; private set; } = 1;

    public void RecoverOnLevelUp() => RestoreHealth(MaxHP / 10, MaxHP);

    public void ApplyUpgrade(Upgrade upgrade)
    {
        switch (upgrade)
        {
            case Upgrade.Pierce: ExtraPierce++; break;
            case Upgrade.Projectile: ProjectileCount++; break;
            case Upgrade.MoveSpeed: MoveSpeed += 22.5f; break;
            case Upgrade.Experience: ExperienceMultiplier += 0.1m; break;
            case Upgrade.AttackSpeed: AttackSpeedMultiplier += 0.15f; break;
        }
    }

    public void Move(Vector2 direction, Vector2 bounds, float dt)
    {
        Moving = direction != Vector2.Zero;
        // 대각선 이동 속도 보정과 맵 경계 제한
        if (Moving)
            Position = Vector2.Clamp(Position + Vector2.Normalize(direction) * MoveSpeed * dt,
                new Vector2(Radius), bounds - new Vector2(Radius));
    }
}

// 적의 플레이어 추적, 접촉 피해, 처치 점수
sealed class Enemy(Vector2 position, EnemyKind kind, int hp, float radius, float speed, int damage, int points)
    : Character(position, hp, radius)
{
    public EnemyKind Kind { get; } = kind;
    public int ContactDamage { get; } = damage;
    public int Points { get; } = points;
    public bool FacingLeft { get; private set; }

    public void Chase(Vector2 target, float difficulty, float dt)
    {
        Vector2 offset = target - Position;
        float distance = offset.Length();
        if (distance > 0)
        {
            if (offset.X != 0)
                FacingLeft = offset.X < 0;
            Position += offset / distance * Math.Min(distance, speed * difficulty * dt);
        }
    }
}

// 맞힌 적을 기록해 관통 중 중복 피해 방지
sealed class Projectile(Vector2 position, Vector2 velocity, int damage, int extraPierce)
{
    public const float Radius = 6;
    private readonly HashSet<Enemy> _hitEnemies = new();
    public Vector2 Position { get; private set; } = position;
    public int Damage { get; } = damage;
    public bool IsSpent => _hitEnemies.Count > extraPierce;

    public void Move(float dt) => Position += velocity * dt;
    public bool RegisterHit(Enemy enemy) => _hitEnemies.Add(enemy);
}

// 맵 외곽의 무작위 위치에 등급별 적 생성
sealed class EnemySpawner(Vector2 bounds)
{
    public Enemy Spawn(EnemyKind kind)
    {
        const float margin = 32;
        float x = Random.Shared.NextSingle() * bounds.X;
        float y = Random.Shared.NextSingle() * bounds.Y;
        Vector2 position = Random.Shared.Next(4) switch
        {
            0 => new(x, -margin),
            1 => new(x, bounds.Y + margin),
            2 => new(-margin, y),
            _ => new(bounds.X + margin, y)
        };

        return kind switch
        {
            EnemyKind.Boss => new Enemy(position, kind, 168, 31, 77, 26, 1000),
            EnemyKind.Strong => new Enemy(position, kind, 56, 19, 70, 16, 300),
            _ => new Enemy(position, kind, 24, 13, 106, 8, 100)
        };
    }
}

// 한 판의 전투, 타이머, 점수, 경험치, 승패 관리
sealed class GameManager(Vector2 bounds, Action<GameSound> playSound)
{
    public const float Duration = 180;
    private const float SpawnRateMultiplier = 3.5f;
    private readonly EnemySpawner _spawner = new(bounds);
    private readonly List<Enemy> _enemies = new();
    private readonly List<Projectile> _projectiles = new();
    private readonly List<ExperienceOrb> _orbs = new();
    private Upgrade[] _upgradeChoices = [];
    private float _nextSpawn;
    private float _attackCooldown;
    private float _hurtCooldown;
    private bool _bossSpawned;

    public GameState State { get; private set; }
    public Player Player { get; private set; } = new(bounds / 2);
    public float Elapsed { get; private set; }
    public int Score { get; private set; }
    public int Level { get; private set; } = 1;
    public decimal Experience { get; private set; }
    // 레벨이 높아질수록 커지는 경험치 요구량 증가폭
    public int ExperienceRequired => 25 + 15 * (Level - 1) + 2 * (Level - 1) * (Level - 2);
    public IReadOnlyList<Enemy> Enemies => _enemies;
    public IReadOnlyList<Projectile> Projectiles => _projectiles;
    public IReadOnlyList<ExperienceOrb> Orbs => _orbs;
    public IReadOnlyList<Upgrade> UpgradeChoices => _upgradeChoices;

    // 시작과 재시작에 공통으로 사용하는 초기화
    public void Start()
    {
        State = GameState.Playing;
        Player = new Player(bounds / 2);
        _enemies.Clear();
        _projectiles.Clear();
        _orbs.Clear();
        _upgradeChoices = [];
        Elapsed = 0;
        Score = 0;
        Level = 1;
        Experience = 0;
        _nextSpawn = 0.25f;
        _attackCooldown = 0;
        _hurtCooldown = 0;
        _bossSpawned = false;
    }

    public void ChooseUpgrade(int index)
    {
        if (State != GameState.LevelUp || index < 0 || index >= _upgradeChoices.Length)
            return;

        Player.ApplyUpgrade(_upgradeChoices[index]);
        _upgradeChoices = [];
        State = GameState.Playing;
        // 남은 경험치가 충분하면 다음 강화 선택창 열기
        CheckExperience();
    }

    public void Update(Vector2 movement, float dt)
    {
        while (dt > 0 && State == GameState.Playing)
        {
            // 충돌 누락을 줄이기 위해 긴 프레임을 짧은 단위로 분할
            float step = Math.Min(dt, Math.Min(1f / 120, Duration - Elapsed));
            Step(movement, step);
            dt -= step;
        }
    }

    private void Step(Vector2 movement, float dt)
    {
        Elapsed = Math.Min(Duration, Elapsed + dt);
        float progress = Elapsed / Duration;
        Player.Move(movement, bounds, dt);
        // 시간이 지날수록 적 생성 간격 단축, 강한 적 비율 증가
        if (Elapsed >= _nextSpawn)
        {
            bool strong = Elapsed >= 12 && Random.Shared.NextSingle() < 0.15f + 0.25f * progress;
            _enemies.Add(_spawner.Spawn(strong ? EnemyKind.Strong : EnemyKind.Normal));
            float spawnInterval = (1.05f - 0.8f * progress) / SpawnRateMultiplier;
            _nextSpawn = Elapsed + spawnInterval;
        }
        if (!_bossSpawned && Elapsed >= 38)
        {
            _enemies.Add(_spawner.Spawn(EnemyKind.Boss));
            _bossSpawned = true;
        }

        foreach (Enemy enemy in _enemies)
            enemy.Chase(Player.Position, 1 + 0.65f * progress, dt);

        _attackCooldown -= dt;
        if (_attackCooldown <= 0)
            FireAtNearestEnemy();
        UpdateProjectiles(dt);
        if (State == GameState.LevelUp)
            return;
        CollectExperience();
        if (State == GameState.LevelUp)
            return;

        // 여러 적과 겹칠 때 연속 피해를 막는 피격 대기 시간
        _hurtCooldown -= dt;
        if (_hurtCooldown <= 0)
        {
            foreach (Enemy enemy in _enemies)
            {
                if (!Overlaps(Player.Position, Player.Radius, enemy.Position, enemy.Radius))
                    continue;

                Player.Damage(enemy.ContactDamage);
                _hurtCooldown = 0.6f;
                playSound(GameSound.PlayerHit);
                break;
            }
        }

        if (Player.HP == 0)
        {
            State = GameState.GameOver;
            playSound(GameSound.Defeat);
        }
        else if (Elapsed >= Duration)
        {
            State = GameState.Cleared;
            playSound(GameSound.Victory);
        }
    }

    // 가장 가까운 적을 조준하고 추가 투사체는 양옆으로 발사
    private void FireAtNearestEnemy()
    {
        Enemy? target = _enemies.MinBy(enemy => Vector2.DistanceSquared(Player.Position, enemy.Position));
        if (target is null)
            return;

        Vector2 offset = target.Position - Player.Position;
        Vector2 direction = offset == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(offset);
        int scoreTier = Math.Min(3, Score / 1000);
        int count = Player.ProjectileCount;
        float angle = MathF.Atan2(direction.Y, direction.X);
        float spacing = Math.Min(MathF.PI / 15, (MathF.PI / 2) / Math.Max(1, count - 1));
        for (int index = 0; index < count; index++)
        {
            int offsetIndex = (index + 1) / 2 * (index % 2 == 0 ? -1 : 1);
            float shotAngle = angle + offsetIndex * spacing;
            Vector2 velocity = new Vector2(MathF.Cos(shotAngle), MathF.Sin(shotAngle)) * 560;
            _projectiles.Add(new Projectile(Player.Position, velocity, 28 + 4 * scoreTier, Player.ExtraPierce));
        }
        _attackCooldown = (0.96f - 0.10f * scoreTier) / Player.AttackSpeedMultiplier;
        playSound(GameSound.Shot);
    }

    // 투사체 이동, 피격, 관통, 맵 밖 투사체 제거
    private void UpdateProjectiles(float dt)
    {
        for (int shotIndex = _projectiles.Count - 1; shotIndex >= 0; shotIndex--)
        {
            Projectile shot = _projectiles[shotIndex];
            shot.Move(dt);
            const float margin = 70;
            if (shot.Position.X < -margin || shot.Position.Y < -margin ||
                shot.Position.X > bounds.X + margin || shot.Position.Y > bounds.Y + margin)
            {
                _projectiles.RemoveAt(shotIndex);
                continue;
            }

            int enemyIndex = 0;
            while (enemyIndex < _enemies.Count && !shot.IsSpent)
            {
                Enemy enemy = _enemies[enemyIndex];
                if (!Overlaps(shot.Position, Projectile.Radius, enemy.Position, enemy.Radius)
                    || !shot.RegisterHit(enemy))
                {
                    enemyIndex++;
                    continue;
                }

                enemy.Damage(shot.Damage);
                playSound(GameSound.EnemyHit);
                if (enemy.HP == 0)
                {
                    _enemies.RemoveAt(enemyIndex);
                    OnEnemyDefeated(enemy);
                    if (State == GameState.LevelUp)
                        break;
                }
                else
                {
                    enemyIndex++;
                }
            }

            if (shot.IsSpent)
                _projectiles.RemoveAt(shotIndex);
            if (State == GameState.LevelUp)
                return;
        }
    }

    // 처치 점수 지급, 등급별 구슬 드랍, 보스 처치 시 즉시 레벨업
    private void OnEnemyDefeated(Enemy enemy)
    {
        Score += enemy.Points;
        int value = enemy.Kind switch
        {
            EnemyKind.Boss => 40,
            EnemyKind.Strong => 15,
            _ => 5
        };
        Vector2 position = Vector2.Clamp(enemy.Position, new Vector2(8), bounds - new Vector2(8));
        _orbs.Add(new ExperienceOrb(position, enemy.Kind, value));
        playSound(GameSound.EnemyDown);

        if (enemy.Kind == EnemyKind.Boss)
            LevelUp();
    }

    // 닿은 구슬 회수와 경험치 획득량 강화 적용
    private void CollectExperience()
    {
        for (int index = _orbs.Count - 1; index >= 0; index--)
        {
            ExperienceOrb orb = _orbs[index];
            if (!Overlaps(Player.Position, Player.Radius, orb.Position, 12))
                continue;

            Experience += orb.Value * Player.ExperienceMultiplier;
            _orbs.RemoveAt(index);
        }
        CheckExperience();
    }

    private void CheckExperience()
    {
        if (Experience < ExperienceRequired)
            return;

        Experience -= ExperienceRequired;
        LevelUp();
    }

    // 체력 회복, 강화 3개 무작위 선택, 전투 일시 정지
    private void LevelUp()
    {
        Level++;
        Player.RecoverOnLevelUp();
        Upgrade[] options = Enum.GetValues<Upgrade>();
        Random.Shared.Shuffle(options);
        _upgradeChoices = options[..3];
        State = GameState.LevelUp;
    }

    private static bool Overlaps(Vector2 first, float firstRadius, Vector2 second, float secondRadius)
    {
        float radius = firstRadius + secondRadius;
        return Vector2.DistanceSquared(first, second) <= radius * radius;
    }
}
