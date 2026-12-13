using System.Drawing.Drawing2D;

namespace TaskbarQuotaBar;

internal enum CatCoat
{
    Orange = 0,
    White = 1,
    Black = 2,
    Calico = 3,
    Persian = 4
}

internal enum CatAction
{
    SitIdle,
    Walking,
    Grooming,
    Stretching,
    BellyRoll,
    HappyPet,
    EatingFish,
    EatingCan,
    PlayingYarn,
    PlayingFeather,
    Sleeping,
    Startled,
    Hungry
}

internal sealed class PetConfig
{
    public int Species { get; set; } = (int)PetSpecies.Cat;
    public int Coat { get; set; } = (int)CatCoat.Orange;
    public double Hunger { get; set; } = 85.0;
    public double Mood { get; set; } = 85.0;
}

internal sealed class CatPet
{
    private static readonly Random SharedRng = new();
    private DateTimeOffset _actionUntil = DateTimeOffset.MinValue;
    private DateTimeOffset _lastInteraction = DateTimeOffset.Now;
    private DateTimeOffset _lastDecay = DateTimeOffset.Now;
    private DateTimeOffset _lastPetTime = DateTimeOffset.MinValue;
    private DateTimeOffset _socialCooldownUntil = DateTimeOffset.MinValue;
    private int _petCombo;
    private int _tick;
    private int _blinkCountdown = 16;
    private bool _isBlinking;

    public float X { get; set; } = 36f;
    public int WalkDir { get; set; } = 1; // 1 = right, -1 = left
    private float _gazeX;
    private float _gazeY;

    public PetSpecies Species { get; set; } = PetSpecies.Cat;
    public double Hunger { get; private set; } = 85.0;
    public double Mood { get; private set; } = 85.0;
    public int Variant { get; set; } = 0;
    public CatCoat Coat
    {
        get => Enum.IsDefined(typeof(CatCoat), Variant) ? (CatCoat)Variant : CatCoat.Orange;
        set => Variant = (int)value;
    }
    public CatAction CurrentAction { get; private set; } = CatAction.SitIdle;
    public bool IsSocializing { get; private set; }

    public CatPet()
    {
        _tick = SharedRng.Next(0, 20);
        _blinkCountdown = SharedRng.Next(10, 26);
        WalkDir = SharedRng.Next(2) == 0 ? 1 : -1;
    }

    public void LoadFromConfig(PetConfig cfg, float startX)
    {
        Species = Enum.IsDefined(typeof(PetSpecies), cfg.Species) ? (PetSpecies)cfg.Species : PetSpecies.Cat;
        var variants = GetVariants(Species);
        Variant = MathEx.Clamp(cfg.Coat, 0, Math.Max(0, variants.Length - 1));
        Hunger = MathEx.Clamp(cfg.Hunger, 5.0, 100.0);
        Mood = MathEx.Clamp(cfg.Mood, 10.0, 100.0);
        X = startX;
        _lastDecay = DateTimeOffset.Now;
    }

    public PetConfig ToConfig() => new()
    {
        Species = (int)Species,
        Coat = Variant,
        Hunger = Math.Round(Hunger, 1),
        Mood = Math.Round(Mood, 1)
    };

    public void UpdateGaze(float dx, float dy)
    {
        float dist = MathEx.Sqrt(dx * dx + dy * dy);
        if (dist > 260f || dist < 1f)
        {
            _gazeX = 0f;
            _gazeY = 0f;
            return;
        }
        _gazeX = MathEx.Clamp(dx / 90f, -1f, 1f);
        _gazeY = MathEx.Clamp(dy / 90f, -1f, 1f);
    }

    public void Pet()
    {
        var now = DateTimeOffset.Now;
        _lastInteraction = now;
        IsSocializing = false;

        if (Species == PetSpecies.Plant)
        {
            FeedFish(); // Lightly water/cheer up plant on single click
            return;
        }

        if (CurrentAction == CatAction.Sleeping)
        {
            CurrentAction = CatAction.Startled;
            _actionUntil = now.AddSeconds(1.2);
            _petCombo = 0;
            return;
        }

        if ((now - _lastPetTime).TotalSeconds <= 5.0) _petCombo++;
        else _petCombo = 1;
        _lastPetTime = now;

        Mood = MathEx.Clamp(Mood + 14.0, 10.0, 100.0);

        if (_petCombo >= 3)
        {
            CurrentAction = CatAction.BellyRoll;
            _actionUntil = now.AddSeconds(3.6);
            _petCombo = 0;
        }
        else
        {
            CurrentAction = CatAction.HappyPet;
            _actionUntil = now.AddSeconds(2.6);
        }
    }

    public void BellyRub()
    {
        _lastInteraction = DateTimeOffset.Now;
        IsSocializing = false;
        Mood = MathEx.Clamp(Mood + 20.0, 10.0, 100.0);
        CurrentAction = CatAction.BellyRoll;
        _actionUntil = DateTimeOffset.Now.AddSeconds(3.8);
    }

    public void FeedFish()
    {
        _lastInteraction = DateTimeOffset.Now;
        IsSocializing = false;
        Hunger = MathEx.Clamp(Hunger + 38.0, 5.0, 100.0);
        Mood = MathEx.Clamp(Mood + 10.0, 10.0, 100.0);
        CurrentAction = CatAction.EatingFish;
        _actionUntil = DateTimeOffset.Now.AddSeconds(3.6);
    }

    public void FeedCan()
    {
        _lastInteraction = DateTimeOffset.Now;
        IsSocializing = false;
        Hunger = MathEx.Clamp(Hunger + 70.0, 5.0, 100.0);
        Mood = MathEx.Clamp(Mood + 22.0, 10.0, 100.0);
        CurrentAction = CatAction.EatingCan;
        _actionUntil = DateTimeOffset.Now.AddSeconds(4.2);
    }

    public void PlayYarn()
    {
        _lastInteraction = DateTimeOffset.Now;
        IsSocializing = false;
        Mood = MathEx.Clamp(Mood + 18.0, 10.0, 100.0);
        if (Species != PetSpecies.Plant) Hunger = MathEx.Clamp(Hunger - 2.0, 5.0, 100.0);
        CurrentAction = CatAction.PlayingYarn;
        _actionUntil = DateTimeOffset.Now.AddSeconds(4.5);
    }

    public void PlayFeather()
    {
        _lastInteraction = DateTimeOffset.Now;
        IsSocializing = false;
        Mood = MathEx.Clamp(Mood + 18.0, 10.0, 100.0);
        if (Species != PetSpecies.Plant) Hunger = MathEx.Clamp(Hunger - 2.0, 5.0, 100.0);
        CurrentAction = CatAction.PlayingFeather;
        _actionUntil = DateTimeOffset.Now.AddSeconds(4.5);
    }

    public bool CanSocialize(DateTimeOffset now)
    {
        return now >= _socialCooldownUntil
            && CurrentAction is CatAction.Walking or CatAction.SitIdle or CatAction.Grooming;
    }

    public void StartSocialWith(CatPet other, DateTimeOffset now)
    {
        WalkDir = other.X >= X ? 1 : -1;
        IsSocializing = true;
        Mood = MathEx.Clamp(Mood + 6.0, 10.0, 100.0);
        _socialCooldownUntil = now.AddSeconds(SharedRng.Next(12, 22));

        if (Species == PetSpecies.Plant)
        {
            CurrentAction = CatAction.PlayingFeather; // Happy bloom & sun sway
        }
        else if (other.Species == PetSpecies.Plant)
        {
            CurrentAction = CatAction.HappyPet; // Sniffing flower happily
        }
        else
        {
            int r = SharedRng.Next(3);
            CurrentAction = r switch
            {
                0 => CatAction.HappyPet,
                1 => CatAction.PlayingFeather,
                _ => CatAction.BellyRoll
            };
        }
        _actionUntil = now.AddSeconds(3.0);
    }

    public void Tick(float playfieldWidth)
    {
        _tick++;
        var now = DateTimeOffset.Now;

        if ((now - _lastDecay).TotalSeconds >= 60)
        {
            double mins = (now - _lastDecay).TotalMinutes;
            _lastDecay = now;
            double rate = Species == PetSpecies.Plant ? 0.12 : 0.20;
            Hunger = MathEx.Clamp(Hunger - mins * rate, 5.0, 100.0);
            Mood = MathEx.Clamp(Mood - mins * 0.12, 15.0, 100.0);
        }

        if (now >= _actionUntil)
        {
            IsSocializing = false;
            if (Species == PetSpecies.Plant)
            {
                if (Hunger < 25.0)
                {
                    CurrentAction = CatAction.Hungry;
                    _actionUntil = now.AddSeconds(6.0);
                }
                else
                {
                    int pr = SharedRng.Next(100);
                    CurrentAction = pr switch
                    {
                        < 30 => CatAction.PlayingYarn,    // 自己曬太陽
                        < 55 => CatAction.PlayingFeather, // 葉子閃閃發光
                        < 75 => CatAction.BellyRoll,      // 開心搖擺開花
                        _ => CatAction.SitIdle
                    };
                    _actionUntil = now.AddSeconds(SharedRng.Next(4, 7));
                }
            }
            else if (Hunger < 25.0)
            {
                CurrentAction = CatAction.Hungry;
                _actionUntil = now.AddSeconds(5.0);
            }
            else if ((now - _lastInteraction).TotalMinutes >= 6.0 && Hunger >= 45.0 && SharedRng.Next(100) < 25)
            {
                CurrentAction = CatAction.Sleeping;
                _actionUntil = now.AddSeconds(SharedRng.Next(12, 22));
            }
            else
            {
                // Auto-cycle rich lively actions so pets entertain themselves without manual clicks!
                int roll = SharedRng.Next(100);
                if (roll < 28)
                {
                    CurrentAction = CatAction.Walking;
                    if (X < 28f) WalkDir = 1;
                    else if (X > playfieldWidth - 28f) WalkDir = -1;
                    else WalkDir = SharedRng.Next(2) == 0 ? 1 : -1;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 6));
                }
                else if (roll < 44)
                {
                    CurrentAction = CatAction.PlayingYarn;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 6));
                }
                else if (roll < 60)
                {
                    CurrentAction = CatAction.PlayingFeather;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 6));
                }
                else if (roll < 74)
                {
                    CurrentAction = CatAction.BellyRoll;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 5));
                }
                else if (roll < 84)
                {
                    CurrentAction = CatAction.Grooming;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 5));
                }
                else if (roll < 92)
                {
                    CurrentAction = CatAction.Stretching;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 5));
                }
                else
                {
                    CurrentAction = CatAction.SitIdle;
                    _actionUntil = now.AddSeconds(SharedRng.Next(3, 5));
                }
            }
        }

        // Autonomous movement across the shared playfield
        if (CurrentAction == CatAction.Walking && Species != PetSpecies.Plant)
        {
            float speed = Species switch
            {
                PetSpecies.Turtle => 0.85f,
                PetSpecies.Frog => 2.6f,
                PetSpecies.Fish => 2.1f,
                PetSpecies.Dog => 2.3f,
                _ => 1.8f
            };
            X += WalkDir * speed;
            float minX = 20f;
            float maxX = Math.Max(minX + 4f, playfieldWidth - 20f);
            if (X <= minX) { X = minX; WalkDir = 1; }
            else if (X >= maxX) { X = maxX; WalkDir = -1; }
        }
        else
        {
            X = MathEx.Clamp(X, 20f, Math.Max(24f, playfieldWidth - 20f));
        }

        if (CurrentAction is CatAction.SitIdle or CatAction.Hungry)
        {
            if (_isBlinking)
            {
                _isBlinking = false;
                _blinkCountdown = SharedRng.Next(14, 30);
            }
            else if (--_blinkCountdown <= 0)
            {
                _isBlinking = true;
            }
        }
        else
        {
            _isBlinking = false;
        }
    }

    public static string GetSpeciesName(PetSpecies s) => s switch
    {
        PetSpecies.Cat => L.T("貓咪", "Cat"),
        PetSpecies.Dog => L.T("柴犬", "Dog"),
        PetSpecies.Fish => L.T("金魚", "Fish"),
        PetSpecies.Bird => L.T("文鳥", "Bird"),
        PetSpecies.Turtle => L.T("烏龜", "Turtle"),
        PetSpecies.Frog => L.T("青蛙", "Frog"),
        PetSpecies.Pig => L.T("小豬", "Pig"),
        PetSpecies.Duck => L.T("小鴨", "Duck"),
        PetSpecies.Plant => L.T("小盆栽", "Plant"),
        _ => L.T("寵物", "Pet")
    };

    public static string GetSpeciesEmoji(PetSpecies s) => s switch
    {
        PetSpecies.Cat => "🐱",
        PetSpecies.Dog => "🐶",
        PetSpecies.Fish => "🐟",
        PetSpecies.Bird => "🐦",
        PetSpecies.Turtle => "🐢",
        PetSpecies.Frog => "🐸",
        PetSpecies.Pig => "🐷",
        PetSpecies.Duck => "🦆",
        PetSpecies.Plant => "🪴",
        _ => "🐾"
    };

    public (string feed1, string feed2, string play1, string play2, string extra) GetActionLabels() => L.Zh
        ? Species switch
        {
            PetSpecies.Dog => ("🦴 餵骨頭 (+38%)", "🥩 餵肉乾 (+70%)", "🎾 丟網球", "🐾 玩拉扯", "💛 翻肚肚撒嬌"),
            PetSpecies.Fish => ("🫧 灑魚飼料 (+38%)", "🦐 餵豐年蝦 (+70%)", "🫧 吐泡泡玩", "✨ 輕敲逗魚", "💛 開心轉圈"),
            PetSpecies.Bird => ("🌾 餵小米 (+38%)", "🍎 餵水果丁 (+70%)", "🎵 聽牠唱歌", "🪶 拍拍翅膀", "💛 蓬毛撒嬌"),
            PetSpecies.Turtle => ("🥬 餵青菜葉 (+38%)", "🍓 餵草莓 (+70%)", "☀️ 曬太陽", "🐢 探頭玩", "🛡️ 縮殼躲起來"),
            PetSpecies.Frog => ("🦟 餵小飛蟲 (+38%)", "🫐 餵藍莓 (+70%)", "🐸 跳來跳去", "💬 呱呱叫", "💛 開心打滾"),
            PetSpecies.Pig => ("🍎 餵蘋果 (+38%)", "🥕 餵紅蘿蔔 (+70%)", "🌀 快樂跑跑", "🐽 揉揉豬鼻", "💛 翻肚打滾"),
            PetSpecies.Duck => ("🍞 餵麵包屑 (+38%)", "🌽 餵玉米粒 (+70%)", "💦 拍翅玩水", "🎵 呱呱叫", "💛 搖屁股撒嬌"),
            PetSpecies.Plant => ("💧 澆水 (+38%)", "🧪 施肥開花 (+70%)", "☀️ 曬太陽", "✨ 擦亮葉子", "🌸 搖擺開花"),
            _ => ("🐟 餵小魚乾 (+38%)", "🥫 餵高級罐頭 (+70%)", "🧶 丟毛線球", "🪶 玩逗貓棒", "🐾 翻肚肚撒嬌")
        }
        : Species switch
        {
            PetSpecies.Dog => ("🦴 Give a bone (+38%)", "🥩 Give jerky (+70%)", "🎾 Throw the ball", "🐾 Tug of war", "💛 Belly rub"),
            PetSpecies.Fish => ("🫧 Sprinkle flakes (+38%)", "🦐 Feed brine shrimp (+70%)", "🫧 Blow bubbles", "✨ Tap the glass", "💛 Happy spin"),
            PetSpecies.Bird => ("🌾 Feed millet (+38%)", "🍎 Feed fruit (+70%)", "🎵 Listen to it sing", "🪶 Flap wings", "💛 Fluff up"),
            PetSpecies.Turtle => ("🥬 Feed greens (+38%)", "🍓 Feed a strawberry (+70%)", "☀️ Sunbathe", "🐢 Peek out", "🛡️ Hide in shell"),
            PetSpecies.Frog => ("🦟 Feed a fly (+38%)", "🫐 Feed a blueberry (+70%)", "🐸 Hop around", "💬 Croak", "💛 Happy roll"),
            PetSpecies.Pig => ("🍎 Feed an apple (+38%)", "🥕 Feed a carrot (+70%)", "🌀 Run around", "🐽 Rub the snout", "💛 Belly roll"),
            PetSpecies.Duck => ("🍞 Feed crumbs (+38%)", "🌽 Feed corn (+70%)", "💦 Splash", "🎵 Quack", "💛 Waggle"),
            PetSpecies.Plant => ("💧 Water (+38%)", "🧪 Fertilize (+70%)", "☀️ Sunbathe", "✨ Polish leaves", "🌸 Sway and bloom"),
            _ => ("🐟 Feed dried fish (+38%)", "🥫 Feed premium can (+70%)", "🧶 Throw yarn", "🪶 Feather wand", "🐾 Belly rub")
        };

    public static string[] GetVariants(PetSpecies s) => L.Zh
        ? s switch
        {
            PetSpecies.Cat => new[] { "橘貓", "白貓", "黑貓", "三花貓", "波斯貓（白毛藍眼）" },
            PetSpecies.Dog => new[] { "赤柴", "柯基", "黃金獵犬", "哈士奇" },
            PetSpecies.Fish => new[] { "橘金魚", "小丑魚", "藍倒吊", "紅白錦鯉" },
            PetSpecies.Bird => new[] { "玄鳳鸚鵡", "白文鳥", "藍虎皮", "小企鵝" },
            PetSpecies.Turtle => new[] { "翠綠龜", "紅耳龜", "黃金陸龜", "櫻花龜" },
            PetSpecies.Frog => new[] { "綠樹蛙", "藍箭毒蛙", "奶油角蛙", "櫻花蛙" },
            PetSpecies.Pig => new[] { "粉紅豬", "黑毛豬", "黑白花豬", "招財金豬" },
            PetSpecies.Duck => new[] { "黃色小鴨", "白柯爾鴨", "綠頭鴨", "粉紅鴨" },
            PetSpecies.Plant => new[] { "粉紅花盆栽", "向日葵", "開花仙人掌", "圓多肉" },
            _ => new[] { "預設" }
        }
        : s switch
        {
            PetSpecies.Cat => new[] { "Orange cat", "White cat", "Black cat", "Calico", "Persian (white, blue eyes)" },
            PetSpecies.Dog => new[] { "Red Shiba", "Corgi", "Golden retriever", "Husky" },
            PetSpecies.Fish => new[] { "Orange goldfish", "Clownfish", "Blue tang", "Koi" },
            PetSpecies.Bird => new[] { "Cockatiel", "White Java sparrow", "Blue budgie", "Little penguin" },
            PetSpecies.Turtle => new[] { "Green turtle", "Red-eared slider", "Golden tortoise", "Pink turtle" },
            PetSpecies.Frog => new[] { "Green tree frog", "Blue poison dart frog", "Cream horned frog", "Pink frog" },
            PetSpecies.Pig => new[] { "Pink pig", "Black pig", "Spotted pig", "Lucky gold pig" },
            PetSpecies.Duck => new[] { "Yellow duckling", "White call duck", "Mallard", "Pink duck" },
            PetSpecies.Plant => new[] { "Pink flower pot", "Sunflower", "Flowering cactus", "Round succulent" },
            _ => new[] { "Default" }
        };

    public string GetCompactHeader()
    {
        var variants = GetVariants(Species);
        string name = (Variant >= 0 && Variant < variants.Length) ? variants[Variant] : GetSpeciesName(Species);
        string stat1 = Species == PetSpecies.Plant ? L.T("水分", "Water") : L.T("飽食", "Fed");
        string stat2 = Species == PetSpecies.Plant ? L.T("活力", "Vigor") : L.T("心情", "Mood");
        var sep = L.T("｜", " | ");
        return $"{GetSpeciesEmoji(Species)} {name}{sep}{stat1} {Math.Round(Hunger):0}%{sep}{stat2} {Math.Round(Mood):0}%";
    }

    public void Draw(Graphics g, int height, bool isLightTaskbar)
    {
        if (Species != PetSpecies.Cat)
        {
            OtherPetsRenderer.Draw(g, Species, Variant, CurrentAction, _tick, 0, X, WalkDir, height, _gazeX, _gazeY, isLightTaskbar, Hunger);
            return;
        }

        var pal = GetPalette(isLightTaskbar);
        float cx = X;
        float baseY = height - 3.5f;

        Clay3D.DrawGroundShadow(g, cx, baseY + 0.5f, 24f, 5.5f);

        switch (CurrentAction)
        {
            case CatAction.Walking:
                DrawWalkingCat(g, cx, baseY, WalkDir, pal);
                break;
            case CatAction.Stretching:
                DrawStretchingCat(g, cx, baseY, pal);
                break;
            case CatAction.BellyRoll:
                DrawBellyRollCat(g, cx, baseY, pal);
                break;
            case CatAction.Sleeping:
                DrawSleepingBallCat(g, cx, baseY, pal, isLightTaskbar);
                break;
            case CatAction.Startled:
                DrawStartledCat(g, cx, baseY, pal);
                break;
            case CatAction.PlayingYarn:
                DrawPlayingYarnCat(g, cx, baseY, pal);
                break;
            case CatAction.PlayingFeather:
                DrawPlayingFeatherCat(g, cx, baseY, pal);
                break;
            case CatAction.Grooming:
                DrawSittingCat(g, cx, baseY, pal, isLightTaskbar, grooming: true);
                break;
            default:
                DrawSittingCat(g, cx, baseY, pal, isLightTaskbar, grooming: false);
                break;
        }
    }

    // --- Cat Drawings (preserved full fidelity) ---
    private void DrawSittingCat(Graphics g, float cx, float baseY, CatPalette pal, bool isLight, bool grooming)
    {
        bool eating = CurrentAction is CatAction.EatingFish or CatAction.EatingCan;
        float bounceY = CurrentAction switch
        {
            CatAction.HappyPet => (_tick % 2 == 0) ? -1.5f : 0f,
            CatAction.EatingFish or CatAction.EatingCan => (_tick % 2 == 0) ? 1.8f : 0.6f,
            _ => (_tick % 8 < 4) ? 0f : 0.35f
        };

        float tailWag = (float)Math.Sin(_tick * 0.65) * (CurrentAction == CatAction.HappyPet ? 3.8f : 2.2f);
        DrawTail(g, cx + 9f, baseY - 4.5f, cx + 16f, baseY - 7f + tailWag * 0.4f, cx + 17f + tailWag * 0.4f, baseY - 14f, cx + 13.5f + tailWag, baseY - 18f, pal);

        var bodyRect = new RectangleF(cx - 10.5f, baseY - 13.5f + bounceY * 0.4f, 21f, 13.5f);
        DrawBodyOval(g, bodyRect, pal);

        using var pawBrush = new SolidBrush(Coat == CatCoat.Black ? Color.FromArgb(72, 76, 86) : pal.Belly);
        using var outlinePen = new Pen(pal.Outline, 1.0f);
        if (!grooming)
        {
            g.FillEllipse(pawBrush, cx - 7.5f, baseY - 4.0f, 5.0f, 3.6f);
            g.DrawEllipse(outlinePen, cx - 7.5f, baseY - 4.0f, 5.0f, 3.6f);
        }
        g.FillEllipse(pawBrush, cx + 2.5f, baseY - 4.0f, 5.0f, 3.6f);
        g.DrawEllipse(outlinePen, cx + 2.5f, baseY - 4.0f, 5.0f, 3.6f);

        float headTop = eating ? baseY - 23.0f + bounceY : baseY - 26.5f + bounceY;
        DrawRoundHead(g, cx, headTop, pal, tiltDeg: grooming ? (_tick % 2 == 0 ? -6f : 0f) : 0f,
            eyeMode: CurrentAction == CatAction.HappyPet ? EyeMode.Happy
                   : grooming ? EyeMode.Wink
                   : _isBlinking ? EyeMode.Closed
                   : EyeMode.Open,
            mouthOpen: CurrentAction == CatAction.Hungry || (eating && _tick % 2 == 0));

        if (grooming)
        {
            float wipeY = (_tick % 2 == 0) ? headTop + 11.5f : headTop + 14.5f;
            float wipeX = cx - 8.5f;
            g.FillEllipse(pawBrush, wipeX - 2.6f, wipeY - 2.2f, 5.2f, 4.4f);
            g.DrawEllipse(outlinePen, wipeX - 2.6f, wipeY - 2.2f, 5.2f, 4.4f);
            using var padBrush = new SolidBrush(Color.FromArgb(255, 165, 185));
            g.FillEllipse(padBrush, wipeX - 1.0f, wipeY - 0.8f, 2.0f, 1.8f);
        }

        float floatOff = (_tick % 4) * 1.1f;
        if (CurrentAction == CatAction.HappyPet)
        {
            DrawHeart(g, cx + 13f, headTop - 1f - floatOff, 4.2f, Color.FromArgb(255, 105, 145));
            DrawHeart(g, cx - 13f, headTop + 1.5f - floatOff * 0.6f, 3.0f, Color.FromArgb(255, 145, 175));
        }
        else if (CurrentAction == CatAction.EatingFish)
        {
            DrawFish(g, cx - 13f, baseY - 4.5f, Color.FromArgb(95, 185, 255));
            DrawHeart(g, cx + 13f, headTop - 1f - floatOff, 3.4f, Color.FromArgb(255, 120, 155));
        }
        else if (CurrentAction == CatAction.EatingCan)
        {
            DrawFoodCan(g, cx - 13.5f, baseY - 6.0f);
            DrawHeart(g, cx + 13f, headTop - 1.5f - floatOff, 4.2f, Color.FromArgb(255, 105, 145));
        }
        else if (CurrentAction == CatAction.Hungry && _tick % 4 != 3)
        {
            DrawFish(g, cx + 14.5f, headTop - 0.5f - floatOff * 0.4f, Color.FromArgb(255, 195, 95), scale: 0.78f);
        }
    }

    private void DrawWalkingCat(Graphics g, float cx, float baseY, int dir, CatPalette pal)
    {
        var state = g.Save();
        g.TranslateTransform(cx, baseY);
        if (dir < 0) g.ScaleTransform(-1f, 1f);

        float step = (_tick % 4) switch { 0 => -2.2f, 1 => 0f, 2 => 2.2f, _ => 0f };
        float bob = (_tick % 2 == 0) ? -0.8f : 0f;

        float wag = (float)Math.Sin(_tick * 0.9) * 2.0f;
        DrawTail(g, -10f, -8f + bob, -15f, -12f + bob, -16f + wag, -20f, -12f + wag, -24f, pal);

        using (var legBrush = new SolidBrush(pal.Body))
        using (var pen = new Pen(pal.Outline, 1.1f))
        {
            DrawLeg(g, -7.5f + step, -5f, legBrush, pen);
            DrawLeg(g, -3.5f - step, -5f, legBrush, pen);
            DrawLeg(g, 3.5f - step, -5f, legBrush, pen);
            DrawLeg(g, 7.5f + step, -5f, legBrush, pen);
        }

        var bodyRect = new RectangleF(-11f, -14.5f + bob, 21f, 10.5f);
        DrawBodyOval(g, bodyRect, pal);
        DrawRoundHead(g, 8.5f, -26.5f + bob, pal, tiltDeg: 0f, eyeMode: EyeMode.Open, mouthOpen: false, headScale: 0.86f);
        g.Restore(state);
    }

    private static void DrawLeg(Graphics g, float x, float y, Brush fill, Pen outline)
    {
        g.FillEllipse(fill, x - 2.0f, y, 4.0f, 5.5f);
        g.DrawEllipse(outline, x - 2.0f, y, 4.0f, 5.5f);
    }

    private void DrawStretchingCat(Graphics g, float cx, float baseY, CatPalette pal)
    {
        float stretch = (_tick % 6 < 3) ? 1.0f : 0.4f;
        DrawTail(g, cx + 10f, baseY - 12f, cx + 14f, baseY - 17f, cx + 15f, baseY - 24f, cx + 12f, baseY - 28f, pal);

        using (var bodyBrush = new SolidBrush(pal.Body))
        using (var pen = new Pen(pal.Outline, 1.25f))
        {
            g.FillEllipse(bodyBrush, cx + 6.5f, baseY - 11f, 4.5f, 11f);
            g.DrawEllipse(pen, cx + 6.5f, baseY - 11f, 4.5f, 11f);
            var pts = new[]
            {
                new PointF(cx - 8f - stretch, baseY - 4f),
                new PointF(cx - 2f, baseY - 11f),
                new PointF(cx + 11f, baseY - 17f),
                new PointF(cx + 13f, baseY - 9f),
                new PointF(cx + 2f, baseY - 4f)
            };
            g.FillClosedCurve(bodyBrush, pts, FillMode.Alternate, 0.5f);
            g.DrawClosedCurve(pen, pts, 0.5f, FillMode.Alternate);
            g.FillEllipse(bodyBrush, cx - 18f - stretch * 1.5f, baseY - 4.2f, 11f, 4.0f);
            g.DrawEllipse(pen, cx - 18f - stretch * 1.5f, baseY - 4.2f, 11f, 4.0f);
        }

        DrawRoundHead(g, cx - 8.5f, baseY - 19.5f, pal, tiltDeg: -10f, eyeMode: EyeMode.Happy, mouthOpen: false, headScale: 0.84f);
    }

    private void DrawBellyRollCat(Graphics g, float cx, float baseY, CatPalette pal)
    {
        float wiggle = (_tick % 2 == 0) ? -4f : 4f;
        var state = g.Save();
        g.TranslateTransform(cx, baseY - 11f);
        g.RotateTransform(wiggle);

        using (var bodyBrush = new SolidBrush(pal.Body))
        using (var bellyBrush = new SolidBrush(pal.Belly))
        using (var pen = new Pen(pal.Outline, 1.25f))
        {
            var body = new RectangleF(-13f, -4f, 24f, 13.5f);
            g.FillEllipse(bodyBrush, body);
            g.FillEllipse(bellyBrush, -8.5f, -3.2f, 15f, 9.5f);
            g.DrawEllipse(pen, body);

            float pWave = (_tick % 2 == 0) ? -1.4f : 1.0f;
            using var pawBrush = new SolidBrush(Coat == CatCoat.Black ? Color.FromArgb(72, 76, 86) : pal.Belly);
            g.FillEllipse(pawBrush, -8f, -8.5f + pWave, 4.4f, 5.2f);
            g.DrawEllipse(pen, -8f, -8.5f + pWave, 4.4f, 5.2f);
            g.FillEllipse(pawBrush, -1.5f, -9.0f - pWave, 4.4f, 5.2f);
            g.DrawEllipse(pen, -1.5f, -9.0f - pWave, 4.4f, 5.2f);
            g.FillEllipse(pawBrush, 5.0f, -8.2f + pWave, 4.4f, 5.2f);
            g.DrawEllipse(pen, 5.0f, -8.2f + pWave, 4.4f, 5.2f);
        }

        DrawRoundHead(g, -11.5f, -10.5f, pal, tiltDeg: -16f, eyeMode: EyeMode.Happy, mouthOpen: false, headScale: 0.80f);
        g.Restore(state);

        float floatOff = (_tick % 4) * 1.1f;
        DrawHeart(g, cx + 14f, baseY - 26f - floatOff, 4.2f, Color.FromArgb(255, 105, 145));
        DrawHeart(g, cx - 2f, baseY - 28f - floatOff * 0.7f, 3.2f, Color.FromArgb(255, 145, 180));
    }

    private void DrawSleepingBallCat(Graphics g, float cx, float baseY, CatPalette pal, bool isLight)
    {
        float breath = (_tick / 3) % 2 == 0 ? 0f : 0.6f;
        var ballRect = new RectangleF(cx - 14f, baseY - 15.5f + breath, 28f, 15.5f - breath * 0.5f);
        DrawBodyOval(g, ballRect, pal);
        DrawTail(g, cx + 11f, baseY - 5f, cx + 14f, baseY - 1f, cx + 4f, baseY + 0.5f, cx - 5f, baseY - 1.5f, pal);
        DrawRoundHead(g, cx - 4.5f, baseY - 20.5f + breath, pal, tiltDeg: -8f, eyeMode: EyeMode.Closed, mouthOpen: false, headScale: 0.84f);

        using var zFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        var zColor = isLight ? Color.FromArgb(200, 90, 110, 165) : Color.FromArgb(215, 165, 205, 255);
        using var zBrush = new SolidBrush(zColor);
        float zOff = ((_tick / 3) % 4) * 1.4f;
        g.DrawString((_tick / 3) % 2 == 0 ? "z" : "Z", zFont, zBrush, cx + 10f, baseY - 25f - zOff);
    }

    private void DrawStartledCat(Graphics g, float cx, float baseY, CatPalette pal)
    {
        float jumpY = (_tick % 2 == 0) ? -5.5f : -3.0f;
        DrawTail(g, cx + 9f, baseY - 7f + jumpY, cx + 15f, baseY - 14f + jumpY, cx + 16f, baseY - 22f + jumpY, cx + 14f, baseY - 26f + jumpY, pal);
        DrawBodyOval(g, new RectangleF(cx - 10f, baseY - 14f + jumpY, 20f, 13f), pal);
        DrawRoundHead(g, cx, baseY - 26f + jumpY, pal, tiltDeg: 0f, eyeMode: EyeMode.Shocked, mouthOpen: true);

        using var exFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        using var exBrush = new SolidBrush(Color.FromArgb(255, 215, 75));
        g.DrawString("!", exFont, exBrush, cx + 12f, baseY - 33f);
    }

    private void DrawPlayingYarnCat(Graphics g, float cx, float baseY, CatPalette pal)
    {
        float pounce = (_tick % 2 == 0) ? -2.2f : 0.8f;
        float ballBounce = (_tick % 3) switch { 0 => 0f, 1 => -5.5f, _ => -2.2f };
        float ballX = cx - 17f + (_tick % 2 == 0 ? -1.5f : 1.5f);
        float ballY = baseY - 5f + ballBounce;

        using (var yarnBrush = new SolidBrush(Color.FromArgb(245, 115, 155)))
        using (var yarnLine = new Pen(Color.FromArgb(190, 65, 105), 1.0f))
        {
            g.FillEllipse(yarnBrush, ballX - 4.5f, ballY - 4.5f, 9f, 9f);
            g.DrawArc(yarnLine, ballX - 4f, ballY - 3f, 8f, 6f, 10, 160);
            g.DrawArc(yarnLine, ballX - 3f, ballY - 4f, 6f, 8f, 200, 150);
            g.DrawEllipse(yarnLine, ballX - 4.5f, ballY - 4.5f, 9f, 9f);
        }

        DrawTail(g, cx + 11f, baseY - 8f, cx + 18f, baseY - 14f, cx + 20f, baseY - 21f, cx + 15f, baseY - 25f, pal);
        DrawBodyOval(g, new RectangleF(cx - 8f + pounce, baseY - 12.5f, 20f, 12f), pal);

        using (var pawBrush = new SolidBrush(Coat == CatCoat.Black ? Color.FromArgb(72, 76, 86) : pal.Belly))
        using (var pen = new Pen(pal.Outline, 1.0f))
        {
            g.FillEllipse(pawBrush, cx - 13f + pounce, baseY - 7.5f, 6.0f, 3.8f);
            g.DrawEllipse(pen, cx - 13f + pounce, baseY - 7.5f, 6.0f, 3.8f);
        }

        DrawRoundHead(g, cx - 2f + pounce, baseY - 24f, pal, tiltDeg: -10f, eyeMode: EyeMode.Open, mouthOpen: false, headScale: 0.9f);
    }

    private void DrawPlayingFeatherCat(Graphics g, float cx, float baseY, CatPalette pal)
    {
        float sway = (float)Math.Sin(_tick * 1.1) * 7f;
        float jumpY = (_tick % 2 == 0) ? -3.2f : 0f;

        using (var stickPen = new Pen(Color.FromArgb(200, 175, 140), 1.2f))
        using (var featherBrush = new SolidBrush(Color.FromArgb(110, 215, 255)))
        {
            g.DrawLine(stickPen, cx + 20f, 0f, cx + sway, 8.5f);
            g.FillEllipse(featherBrush, cx + sway - 4.5f, 6.5f, 9f, 4.2f);
        }

        DrawTail(g, cx + 9f, baseY - 5f + jumpY, cx + 15f, baseY - 9f + jumpY, cx + 16f, baseY - 15f, cx + 13f, baseY - 19f, pal);
        DrawBodyOval(g, new RectangleF(cx - 9.5f, baseY - 14f + jumpY, 19f, 13.5f), pal);

        using (var pawBrush = new SolidBrush(Coat == CatCoat.Black ? Color.FromArgb(72, 76, 86) : pal.Belly))
        using (var pen = new Pen(pal.Outline, 1.0f))
        {
            g.FillEllipse(pawBrush, cx - 11f, baseY - 18f + jumpY, 4.5f, 6.0f);
            g.DrawEllipse(pen, cx - 11f, baseY - 18f + jumpY, 4.5f, 6.0f);
            g.FillEllipse(pawBrush, cx + 6.5f, baseY - 18f + jumpY, 4.5f, 6.0f);
            g.DrawEllipse(pen, cx + 6.5f, baseY - 18f + jumpY, 4.5f, 6.0f);
        }

        DrawRoundHead(g, cx, baseY - 26f + jumpY, pal, tiltDeg: sway * 0.8f, eyeMode: EyeMode.Open, mouthOpen: _tick % 2 == 0, headScale: 0.9f);
    }

    private enum EyeMode { Open, Closed, Happy, Wink, Shocked }

    private void DrawTail(Graphics g, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, CatPalette pal)
    {
        float extra = Coat == CatCoat.Persian ? 2.2f : 0f;
        using var outPen = new Pen(pal.Outline, 4.8f + extra) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var inPen = new Pen(pal.Body, 3.2f + extra) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(outPen, x0, y0, x1, y1, x2, y2, x3, y3);
        g.DrawBezier(inPen, x0, y0, x1, y1, x2, y2, x3, y3);
    }

    private void DrawBodyOval(Graphics g, RectangleF rect, CatPalette pal)
    {
        using var pen = new Pen(Color.FromArgb(155, pal.Outline), 1.0f);
        Clay3D.FillSphere(g, rect, pal.Body, gloss: false);
        if (Coat == CatCoat.Persian)
        {
            Clay3D.FillSphere(g, new RectangleF(rect.Left + rect.Width * 0.12f, rect.Top - 1.5f, rect.Width * 0.76f, rect.Height * 0.65f), Color.White, gloss: true);
        }
        else if (Coat != CatCoat.Black)
        {
            using var bellyBrush = new SolidBrush(pal.Belly);
            g.FillEllipse(bellyBrush, rect.Left + rect.Width * 0.22f, rect.Top + rect.Height * 0.28f, rect.Width * 0.56f, rect.Height * 0.64f);
        }
        if (Coat == CatCoat.Calico)
        {
            using var patch = new SolidBrush(Color.FromArgb(238, 152, 72));
            g.FillEllipse(patch, rect.Left + 2f, rect.Top + 1.5f, rect.Width * 0.36f, rect.Height * 0.52f);
        }
        g.DrawEllipse(pen, rect);
    }

    private void DrawRoundHead(Graphics g, float cx, float headTop, CatPalette pal, float tiltDeg, EyeMode eyeMode, bool mouthOpen, float headScale = 1.0f)
    {
        var state = g.Save();
        float headW = 22.5f * headScale;
        float headH = 18.0f * headScale;
        float midY = headTop + headH / 2f;

        if (MathEx.Abs(tiltDeg) > 0.1f)
        {
            g.TranslateTransform(cx, midY);
            g.RotateTransform(tiltDeg);
            g.TranslateTransform(-cx, -midY);
        }

        DrawEar(g, cx - 8.2f * headScale, headTop + 4.2f * headScale, cx - 9.8f * headScale, headTop - 4.8f * headScale, cx - 2.0f * headScale, headTop + 1.4f * headScale,
            Coat == CatCoat.Calico ? Color.FromArgb(238, 152, 72) : pal.Body, pal.EarInner, pal.Outline);
        DrawEar(g, cx + 8.2f * headScale, headTop + 4.2f * headScale, cx + 9.8f * headScale, headTop - 4.8f * headScale, cx + 2.0f * headScale, headTop + 1.4f * headScale,
            Coat == CatCoat.Calico ? Color.FromArgb(92, 68, 56) : pal.Body, pal.EarInner, pal.Outline);

        var headRect = new RectangleF(cx - headW / 2f, headTop, headW, headH);
        using (var pen = new Pen(Color.FromArgb(155, pal.Outline), 1.0f))
        {
            Clay3D.FillSphere(g, headRect, pal.Body, gloss: true);
            if (Coat == CatCoat.Orange)
            {
                using var stripePen = new Pen(pal.Stripe, 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(stripePen, cx, headTop + 1.5f * headScale, cx, headTop + 4.4f * headScale);
                g.DrawLine(stripePen, cx - 3.0f * headScale, headTop + 2.0f * headScale, cx - 2.2f * headScale, headTop + 4.4f * headScale);
                g.DrawLine(stripePen, cx + 3.0f * headScale, headTop + 2.0f * headScale, cx + 2.2f * headScale, headTop + 4.4f * headScale);
            }
            else if (Coat == CatCoat.Calico)
            {
                using var orangePatch = new SolidBrush(Color.FromArgb(238, 152, 72));
                using var brownPatch = new SolidBrush(Color.FromArgb(92, 68, 56));
                g.FillPie(orangePatch, headRect.X, headRect.Y, headRect.Width, headRect.Height, 195, 55);
                g.FillPie(brownPatch, headRect.X, headRect.Y, headRect.Width, headRect.Height, 290, 52);
            }
            g.DrawEllipse(pen, headRect);
        }

        float eyeY = headTop + 8.8f * headScale;
        float gx = eyeMode == EyeMode.Open ? _gazeX * 1.1f * headScale : 0f;
        float gy = eyeMode == EyeMode.Open ? _gazeY * 0.8f * headScale : 0f;

        if (eyeMode == EyeMode.Happy)
        {
            using var pen = new Pen(pal.Eye, 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, cx - 7.0f * headScale, eyeY - 1.6f * headScale, 4.2f * headScale, 3.5f * headScale, 195, 150);
            g.DrawArc(pen, cx + 2.8f * headScale, eyeY - 1.6f * headScale, 4.2f * headScale, 3.5f * headScale, 195, 150);
        }
        else if (eyeMode == EyeMode.Closed)
        {
            using var pen = new Pen(pal.Eye, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, cx - 6.8f * headScale, eyeY - 1.0f * headScale, 4.0f * headScale, 2.8f * headScale, 15, 150);
            g.DrawArc(pen, cx + 2.8f * headScale, eyeY - 1.0f * headScale, 4.0f * headScale, 2.8f * headScale, 15, 150);
        }
        else if (eyeMode == EyeMode.Wink)
        {
            using var pen = new Pen(pal.Eye, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var eyeBrush = new SolidBrush(pal.Eye);
            using var shine = new SolidBrush(Color.White);
            g.DrawArc(pen, cx - 6.8f * headScale, eyeY - 1.2f * headScale, 4.0f * headScale, 3.0f * headScale, 195, 150);
            g.FillEllipse(eyeBrush, cx + 2.8f * headScale, eyeY - 2.0f * headScale, 3.5f * headScale, 3.9f * headScale);
            g.FillEllipse(shine, cx + 3.6f * headScale, eyeY - 1.4f * headScale, 1.3f * headScale, 1.3f * headScale);
        }
        else if (eyeMode == EyeMode.Shocked)
        {
            using var white = new SolidBrush(Color.White);
            using var pupil = new SolidBrush(pal.Eye);
            using var pen = new Pen(pal.Outline, 0.9f);
            g.FillEllipse(white, cx - 7.0f * headScale, eyeY - 2.6f * headScale, 4.8f * headScale, 4.8f * headScale);
            g.DrawEllipse(pen, cx - 7.0f * headScale, eyeY - 2.6f * headScale, 4.8f * headScale, 4.8f * headScale);
            g.FillEllipse(white, cx + 2.2f * headScale, eyeY - 2.6f * headScale, 4.8f * headScale, 4.8f * headScale);
            g.DrawEllipse(pen, cx + 2.2f * headScale, eyeY - 2.6f * headScale, 4.8f * headScale, 4.8f * headScale);
            g.FillEllipse(pupil, cx - 5.4f * headScale, eyeY - 1.0f * headScale, 1.8f * headScale, 1.8f * headScale);
            g.FillEllipse(pupil, cx + 3.8f * headScale, eyeY - 1.0f * headScale, 1.8f * headScale, 1.8f * headScale);
        }
        else
        {
            Clay3D.DrawGlossyEye(g, cx - 6.4f * headScale + gx, eyeY - 2.0f * headScale + gy, 3.8f * headScale, 4.2f * headScale, pal.Eye);
            Clay3D.DrawGlossyEye(g, cx + 2.8f * headScale + gx, eyeY - 2.0f * headScale + gy, 3.8f * headScale, 4.2f * headScale, pal.Eye);
        }

        int blushAlpha = eyeMode == EyeMode.Happy ? 175 : 105;
        using (var blush = new SolidBrush(Color.FromArgb(blushAlpha, 255, 130, 155)))
        {
            g.FillEllipse(blush, cx - 8.4f * headScale, eyeY + 1.8f * headScale, 4.0f * headScale, 2.3f * headScale);
            g.FillEllipse(blush, cx + 4.4f * headScale, eyeY + 1.8f * headScale, 4.0f * headScale, 2.3f * headScale);
        }

        float mouthY = eyeY + 2.5f * headScale;
        using (var nose = new SolidBrush(Color.FromArgb(255, 145, 165)))
        {
            g.FillPolygon(nose, new[]
            {
                new PointF(cx - 1.3f * headScale, mouthY - 0.7f * headScale),
                new PointF(cx + 1.3f * headScale, mouthY - 0.7f * headScale),
                new PointF(cx, mouthY + 0.8f * headScale)
            });
        }

        using (var mouthPen = new Pen(pal.Outline, 0.95f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (mouthOpen)
            {
                using var openBrush = new SolidBrush(Color.FromArgb(230, 115, 130));
                g.FillEllipse(openBrush, cx - 1.8f * headScale, mouthY + 0.5f * headScale, 3.6f * headScale, 2.8f * headScale);
                g.DrawEllipse(mouthPen, cx - 1.8f * headScale, mouthY + 0.5f * headScale, 3.6f * headScale, 2.8f * headScale);
            }
            else
            {
                g.DrawArc(mouthPen, cx - 3.0f * headScale, mouthY - 0.3f * headScale, 3.0f * headScale, 2.6f * headScale, 10, 160);
                g.DrawArc(mouthPen, cx, mouthY - 0.3f * headScale, 3.0f * headScale, 2.6f * headScale, 10, 160);
            }
        }

        using (var wPen = new Pen(Color.FromArgb(140, pal.Outline), 0.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(wPen, cx - 9.0f * headScale, mouthY - 0.4f * headScale, cx - 12.6f * headScale, mouthY - 1.2f * headScale);
            g.DrawLine(wPen, cx - 9.0f * headScale, mouthY + 1.1f * headScale, cx - 12.4f * headScale, mouthY + 1.6f * headScale);
            g.DrawLine(wPen, cx + 9.0f * headScale, mouthY - 0.4f * headScale, cx + 12.6f * headScale, mouthY - 1.2f * headScale);
            g.DrawLine(wPen, cx + 9.0f * headScale, mouthY + 1.1f * headScale, cx + 12.4f * headScale, mouthY + 1.6f * headScale);
        }

        g.Restore(state);
    }

    private static void DrawEar(Graphics g, float x1, float y1, float tipX, float tipY, float x2, float y2, Color outerColor, Color innerColor, Color outlineColor)
    {
        var outer = new[] { new PointF(x1, y1), new PointF(tipX, tipY), new PointF(x2, y2) };
        using (var b = new SolidBrush(outerColor))
        using (var p = new Pen(outlineColor, 1.15f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(b, outer);
            g.DrawPolygon(p, outer);
        }

        float midX = (x1 + x2 + tipX) / 3f;
        float midY = (y1 + y2 + tipY) / 3f;
        var inner = new[]
        {
            new PointF((x1 + midX) / 2f, (y1 + midY) / 2f),
            new PointF((tipX + midX) / 2f, (tipY + midY) / 2f),
            new PointF((x2 + midX) / 2f, (y2 + midY) / 2f)
        };
        using var ib = new SolidBrush(innerColor);
        g.FillPolygon(ib, inner);
    }

    private static void DrawFish(Graphics g, float fx, float fy, Color color, float scale = 1.0f)
    {
        using var b = new SolidBrush(color);
        using var pen = new Pen(Color.FromArgb(50, 95, 145), 0.85f);
        g.FillEllipse(b, fx - 4f * scale, fy - 2.3f * scale, 7.5f * scale, 4.6f * scale);
        g.DrawEllipse(pen, fx - 4f * scale, fy - 2.3f * scale, 7.5f * scale, 4.6f * scale);
        var tail = new[]
        {
            new PointF(fx - 3.8f * scale, fy),
            new PointF(fx - 7f * scale, fy - 2.4f * scale),
            new PointF(fx - 7f * scale, fy + 2.4f * scale)
        };
        g.FillPolygon(b, tail);
    }

    private static void DrawFoodCan(Graphics g, float fx, float fy)
    {
        using var canBrush = new SolidBrush(Color.FromArgb(250, 196, 75));
        using var topBrush = new SolidBrush(Color.FromArgb(235, 130, 110));
        using var pen = new Pen(Color.FromArgb(145, 95, 30), 0.9f);
        g.FillRectangle(canBrush, fx - 4f, fy, 8f, 5.5f);
        g.DrawRectangle(pen, fx - 4f, fy, 8f, 5.5f);
        g.FillEllipse(topBrush, fx - 4f, fy - 1.6f, 8f, 3.2f);
    }

    private static void DrawHeart(Graphics g, float cx, float cy, float size, Color color)
    {
        using var b = new SolidBrush(color);
        float r = size * 0.55f;
        g.FillEllipse(b, cx - size * 0.55f, cy - r * 0.7f, r * 1.1f, r * 1.1f);
        g.FillEllipse(b, cx, cy - r * 0.7f, r * 1.1f, r * 1.1f);
        var pts = new[]
        {
            new PointF(cx - size * 0.52f, cy + r * 0.05f),
            new PointF(cx + size * 0.58f, cy + r * 0.05f),
            new PointF(cx + 0.03f, cy + size * 0.85f)
        };
        g.FillPolygon(b, pts);
    }

    private readonly record struct CatPalette(Color Body, Color EarInner, Color Outline, Color Belly, Color Stripe, Color Eye);

    private CatPalette GetPalette(bool isLight)
    {
        return Coat switch
        {
            CatCoat.White => new(Color.FromArgb(248, 248, 250), Color.FromArgb(255, 175, 195), isLight ? Color.FromArgb(120, 120, 130) : Color.FromArgb(170, 175, 185), Color.FromArgb(255, 255, 255), Color.FromArgb(215, 215, 220), Color.FromArgb(45, 48, 58)),
            CatCoat.Persian => new(Color.FromArgb(254, 254, 255), Color.FromArgb(255, 182, 205), isLight ? Color.FromArgb(135, 145, 165) : Color.FromArgb(185, 198, 220), Color.FromArgb(255, 255, 255), Color.FromArgb(235, 240, 250), Color.FromArgb(48, 155, 255)),
            CatCoat.Black => new(Color.FromArgb(52, 56, 66), Color.FromArgb(135, 110, 125), isLight ? Color.FromArgb(25, 28, 34) : Color.FromArgb(120, 128, 145), Color.FromArgb(68, 72, 84), Color.FromArgb(40, 44, 52), Color.FromArgb(255, 215, 95)),
            CatCoat.Calico => new(Color.FromArgb(250, 246, 238), Color.FromArgb(255, 170, 188), Color.FromArgb(95, 75, 62), Color.FromArgb(255, 253, 248), Color.FromArgb(225, 135, 55), Color.FromArgb(48, 42, 38)),
            _ => new(Color.FromArgb(246, 172, 88), Color.FromArgb(255, 178, 192), Color.FromArgb(138, 82, 36), Color.FromArgb(255, 240, 218), Color.FromArgb(205, 118, 42), Color.FromArgb(48, 36, 28))
        };
    }
}
