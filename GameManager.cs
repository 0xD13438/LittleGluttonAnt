/// <summary>
/// 以下全部由AI生成，因为以下部分只涉及使用Godot进行渲染和UI制作，和数据结构课程内容完全没关系
/// 而且我对Godot非常不熟悉，工作量特别大
/// </summary>
using Godot;
using System;
using LittleGluttonAnt;
using LittleGluttonAnt.Map;

/// <summary>
/// Godot 侧的"壳"：只负责三件事
///   1. 把 World / Ant 的数据画成 3D 柱状图（地形 + 食物 + 蚂蚁）
///   2. 接收输入（相机、右键放食物、UI 按钮）并转发给数据层
///   3. 每 250ms 驱动一次 Ant.runTick()
///
/// 注意：这里不包含任何游戏规则。规则都在 Ant.cs / World.cs / PathFinder.cs 里，
/// 这个文件只做"读数据、画出来、收输入"。
/// </summary>
public partial class GameManager : Node3D
{
    // ---------------- 数据层 ----------------
    private World world;
    private Ant ant;
    private int currentSeed = 12345;

    // ---------------- 视觉 ----------------
    private MultiMeshInstance3D terrainMultiMesh;
    private MultiMeshInstance3D foodMultiMesh;
    private MeshInstance3D antVisual;
    private Vector3 antTargetPos;

    // ---------------- 游戏循环 ----------------
    private double tickTimer;
    private const double TICK_RATE = 0.25;                  // 每 250ms 一个 tick
    private const float HALF_WORLD = WorldGenerator.WORLD_SIZE / 2f;   // 64：格子坐标 -> 世界坐标的居中量

    // ---------------- 相机（轨道式） ----------------
    private Camera3D camera;
    private Vector3 camFocus = Vector3.Zero;   // 相机看向的点，WASD 移动的就是它
    private float camYaw = 0f;                 // 水平角（度）
    private float camPitch = -48f;             // 俯仰角（度，负数 = 从上往下看）
    private float camDistance = 180f;          // 缩放距离
    private const float MIN_DISTANCE = 15f;
    private const float MAX_DISTANCE = 420f;
    private const float MIN_PITCH = -88f;
    private const float MAX_PITCH = -8f;
    private const float LOOK_SENSITIVITY = 0.22f;

    // ---------------- 鼠标 ----------------
    private bool rightDown;
    private bool middleDown;
    private float rightDragPixels;             // 右键按下后累计移动了多少像素
    private const float CLICK_DRAG_THRESHOLD = 6f;   // 小于这个距离就算"单击"而不是"拖动"

    // ---------------- UI ----------------
    private CanvasLayer uiLayer;
    private Label hpLabel;
    private Label foodLabel;
    private Label stateLabel;
    private Label hintLabel;
    private Label toastLabel;
    private double toastTimer;
    private ColorRect gameOverOverlay;
    private Label gameOverTitle;
    private Label gameOverDetail;
    private LineEdit seedInput;
    private bool gameOverShown;
    private bool hpWasLow;

    // =====================================================================
    //  生命周期
    // =====================================================================
    public override void _Ready()
    {
        terrainMultiMesh = GetNode<MultiMeshInstance3D>("TerrainMultiMesh");
        camera = GetNode<Camera3D>("Camera3D");

        CreateAntVisual();
        CreateFoodVisuals();
        CreateUI();
        SetupSun();

        StartGame(12345);

        GD.Print("====== 游戏开始 ======");
    }

    /// <summary>
    /// 开一局新游戏（同一个 seed 就是同一张地图）。
    /// "重新开始" 和 "新地图" 都走这里，区别只是 seed 不同。
    /// </summary>
    private void StartGame(int seed)
    {
        currentSeed = seed;

        world = new World(seed);
        ant = new Ant(world);

        tickTimer = 0;
        gameOverShown = false;
        gameOverOverlay.Visible = false;

        BuildTerrain();
        RefreshFoodVisuals();
        PrintTerrainStats();

        antTargetPos = CellToWorld(ant.pos);
        antVisual.Position = antTargetPos;

        UpdateHud();
        ShowToast($"新地图 seed = {seed}");

        GD.Print($"====== 新一局，seed = {seed} ======");
    }

    // =====================================================================
    //  每帧
    // =====================================================================
    public override void _Process(double delta)
    {
        UpdateCamera((float)delta);
        UpdateGameLoop(delta);
        UpdateAntVisual((float)delta);
        UpdateHud();
        UpdateToast((float)delta);
    }

    // ---------------------------------------------------------------------
    //  游戏循环：每 250ms 跑一次蚂蚁逻辑
    // ---------------------------------------------------------------------
    private void UpdateGameLoop(double delta)
    {
        if (ant.state == Ant.AntState.Dead || ant.state == Ant.AntState.Full)
        {
            if (!gameOverShown) ShowGameOver();
            return;
        }

        tickTimer += delta;

        // 用 while 而不是 if：万一某帧卡了，把欠下的 tick 补上，否则游戏会变慢
        int guard = 0;
        while (tickTimer >= TICK_RATE && guard++ < 8)
        {
            tickTimer -= TICK_RATE;

            var oldPos = ant.pos;
            ant.runTick();

            if (ant.pos != oldPos)
            {
                antTargetPos = CellToWorld(ant.pos);
                // 吃到食物会让 FoodCount 减少，这里顺手刷新一下黄点
                RefreshFoodVisuals();
            }
        }
    }

    private void UpdateAntVisual(float delta)
    {
        if (antVisual == null) return;
        // 1 - exp(-k*dt)：帧率无关的平滑，低帧率也不会冲过头
        float t = 1f - (float)Math.Exp(-12.0 * delta);
        antVisual.Position = antVisual.Position.Lerp(antTargetPos, t);
    }

    // =====================================================================
    //  相机
    // =====================================================================
    private void UpdateCamera(float delta)
    {
        float yawRad = Mathf.DegToRad(camYaw);
        float pitchRad = Mathf.DegToRad(camPitch);

        // --- WASD 在水平面上平移焦点 ---
        Vector3 forward = new Vector3(-Mathf.Sin(yawRad), 0f, -Mathf.Cos(yawRad));  // 相机朝向的水平分量
        Vector3 right = new Vector3(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));

        Vector3 move = Vector3.Zero;
        // 输入框获得焦点时不要响应 WASD，否则打字会顺带移动镜头
        if (GetViewport().GuiGetFocusOwner() == null)
        {
            if (Input.IsPhysicalKeyPressed(Key.W)) move += forward;
            if (Input.IsPhysicalKeyPressed(Key.S)) move -= forward;
            if (Input.IsPhysicalKeyPressed(Key.D)) move += right;
            if (Input.IsPhysicalKeyPressed(Key.A)) move -= right;
        }

        if (move != Vector3.Zero)
        {
            // 拉得越远移动越快，手感才一致
            float speed = camDistance * 0.85f;
            camFocus += move.Normalized() * speed * delta;
            camFocus.X = Mathf.Clamp(camFocus.X, -HALF_WORLD, HALF_WORLD);
            camFocus.Z = Mathf.Clamp(camFocus.Z, -HALF_WORLD, HALF_WORLD);
        }

        // --- 根据 yaw/pitch/distance 算出相机位置 ---
        // pitch = -48 时，-sin(pitch) > 0，相机在焦点上方
        Vector3 dir = new Vector3(
            Mathf.Cos(pitchRad) * Mathf.Sin(yawRad),
            -Mathf.Sin(pitchRad),
            Mathf.Cos(pitchRad) * Mathf.Cos(yawRad));

        camera.Position = camFocus + dir * camDistance;
        camera.LookAt(camFocus, Vector3.Up);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            HandleMouseButton(mb);
            return;
        }

        // 拖动鼠标旋转视角（右键或中键按住时）
        if (@event is InputEventMouseMotion mm && (rightDown || middleDown))
        {
            rightDragPixels += mm.Relative.Length();

            camYaw = Mathf.Wrap(camYaw - mm.Relative.X * LOOK_SENSITIVITY, -180f, 180f);
            camPitch = Mathf.Clamp(camPitch - mm.Relative.Y * LOOK_SENSITIVITY, MIN_PITCH, MAX_PITCH);
        }
    }

    private void HandleMouseButton(InputEventMouseButton mb)
    {
        switch (mb.ButtonIndex)
        {
            case MouseButton.WheelUp:
                if (mb.Pressed) camDistance = Mathf.Clamp(camDistance * 0.88f, MIN_DISTANCE, MAX_DISTANCE);
                break;

            case MouseButton.WheelDown:
                if (mb.Pressed) camDistance = Mathf.Clamp(camDistance / 0.88f, MIN_DISTANCE, MAX_DISTANCE);
                break;

            case MouseButton.Right:
                if (mb.Pressed)
                {
                    rightDown = true;
                    rightDragPixels = 0f;
                }
                else if (rightDown)
                {
                    rightDown = false;
                    // 没怎么动 → 当成单击放食物；动得多 → 刚才是在转视角
                    if (rightDragPixels < CLICK_DRAG_THRESHOLD) OnRightClick(mb.Position);
                }
                break;

            case MouseButton.Middle:
                middleDown = mb.Pressed;
                break;
        }
    }

    // =====================================================================
    //  右键：放食物 / 收走食物
    // =====================================================================
    private void OnRightClick(Vector2 screenPos)
    {
        if (gameOverShown) return;

        if (!TryPickCell(screenPos, out (int X, int Y) cell))
        {
            ShowToast("没点到地面");
            return;
        }

        // 已经放了的再点一次 = 撤销（防止手滑放到陷阱上直接葬送整局）
        if (world.HasFoodAt(cell))
        {
            world.TryRemoveFood(cell);
            RefreshFoodVisuals();
            ShowToast($"收回了 ({cell.X}, {cell.Y}) 的食物");
            return;
        }

        // "10 个食物"是【总共】10 个，不是同时 10 个
        int available = World.MAX_FOOD - ant.foodEaten - world.FoodCount;
        if (available <= 0)
        {
            ShowToast(ant.foodEaten >= World.MAX_FOOD ? "已经吃满 10 个了" : "10 个食物已经用完了");
            return;
        }

        FoodPlaceResult result = world.TryAddFood(cell);
        switch (result)
        {
            case FoodPlaceResult.Placed:
                RefreshFoodVisuals();
                ShowToast($"放在 ({cell.X}, {cell.Y})，还剩 {available - 1} 个");
                break;
            case FoodPlaceResult.AlreadyHasFood:
                ShowToast("这一格已经有食物了");
                break;
            case FoodPlaceResult.Full:
                ShowToast("食物放满了");
                break;
            default:
                ShowToast("这里不能放");
                break;
        }
    }

    /// <summary>
    /// 把屏幕坐标打到地形上，求出是哪个格子。
    ///
    /// 地形是一根根柱子（MultiMesh），没有碰撞体，所以不能直接用物理射线。
    /// 这里的做法是：沿相机射线一段一段往前March，走到某一格时如果射线高度
    /// 已经低于那根柱子的顶面，就判定命中了这一格。
    /// </summary>
    private bool TryPickCell(Vector2 screenPos, out (int X, int Y) cell)
    {
        cell = default;

        Vector3 from = camera.ProjectRayOrigin(screenPos);
        Vector3 dir = camera.ProjectRayNormal(screenPos);

        const float step = 0.25f;
        for (float t = 0f; t < 700f; t += step)
        {
            Vector3 p = from + dir * t;

            int gx = Mathf.RoundToInt(p.X + HALF_WORLD);
            int gy = Mathf.RoundToInt(p.Z + HALF_WORLD);

            bool inside = gx >= 0 && gx < WorldGenerator.WORLD_SIZE &&
                          gy >= 0 && gy < WorldGenerator.WORLD_SIZE;

            if (inside)
            {
                float top = RenderHeight(world.getWorldNode(gx, gy));
                if (p.Y <= top)
                {
                    cell = (gx, gy);
                    return true;
                }
            }
            else if (p.Y < -1f)
            {
                break;   // 已经飞出地图而且落到地面以下了，不可能再命中
            }
        }
        return false;
    }

    // =====================================================================
    //  地形 / 食物 / 蚂蚁 的渲染
    // =====================================================================
    /// <summary>
    /// 一格地形"画出来有多高"（逻辑高度和显示高度要分开看）：
    ///   水面逻辑高度是 0，直接画会是 0 高的盒子（看不见），所以给一层薄片；
    ///   荷叶比水面高一点点，能看出是浮在水面上。
    /// </summary>
    private static float RenderHeight(WorldNode node) => node.type switch
    {
        NodeType.WATER => 0.25f,
        NodeType.LILYPAD => 0.35f,
        _ => Mathf.Max(node.hight, 0.25f),
    };

    private Vector3 CellToWorld((int X, int Y) cell)
    {
        WorldNode node = world.getWorldNode(cell.X, cell.Y);
        return new Vector3(cell.X - HALF_WORLD, RenderHeight(node) + 0.8f, cell.Y - HALF_WORLD);
    }

    private void BuildTerrain()
    {
        var mm = new MultiMesh
        {
            Mesh = new BoxMesh(),                                    // 1x1x1 的方块，靠 Transform 拉成柱子
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,                                        // 每个实例一个颜色
            InstanceCount = WorldGenerator.WORLD_SIZE * WorldGenerator.WORLD_SIZE,
        };
        terrainMultiMesh.Multimesh = mm;

        if (terrainMultiMesh.MaterialOverride == null)
        {
            terrainMultiMesh.MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f,
            };
        }

        int index = 0;
        for (int x = 0; x < WorldGenerator.WORLD_SIZE; x++)
        {
            for (int y = 0; y < WorldGenerator.WORLD_SIZE; y++)
            {
                WorldNode node = world.getWorldNode(x, y);
                float h = RenderHeight(node);

                // 柱子中心抬到 h/2，让它从 y=0 长到 y=h
                Vector3 pos = new Vector3(x - HALF_WORLD, h * 0.5f, y - HALF_WORLD);
                Vector3 scale = new Vector3(0.95f, h, 0.95f);

                mm.SetInstanceTransform(index, new Transform3D(Basis.Identity.Scaled(scale), pos));
                mm.SetInstanceColor(index, GetColorByType(node.type));
                index++;
            }
        }
    }

    private void CreateAntVisual()
    {
        antVisual = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.45f, Height = 1.4f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.15f, 0.1f),
                EmissionEnabled = true,
                Emission = new Color(0.6f, 0.05f, 0f),
                EmissionEnergyMultiplier = 0.6f,
            },
        };
        GetNode<Node3D>("Entities").AddChild(antVisual);
    }

    private void CreateFoodVisuals()
    {
        foodMultiMesh = new MultiMeshInstance3D();

        var mm = new MultiMesh
        {
            Mesh = new SphereMesh { Radius = 0.38f, Height = 0.76f },
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = World.MAX_FOOD,
            VisibleInstanceCount = 0,
        };
        foodMultiMesh.Multimesh = mm;
        foodMultiMesh.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.85f, 0.1f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.75f, 0f),
            EmissionEnergyMultiplier = 0.9f,
        };

        GetNode<Node3D>("Entities").AddChild(foodMultiMesh);
    }

    private void RefreshFoodVisuals()
    {
        if (foodMultiMesh?.Multimesh == null) return;

        var mm = foodMultiMesh.Multimesh;
        int i = 0;
        foreach (var f in world.Foods)
        {
            WorldNode node = world.getWorldNode(f.X, f.Y);
            Vector3 p = new Vector3(f.X - HALF_WORLD, RenderHeight(node) + 0.55f, f.Y - HALF_WORLD);
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, p));
            i++;
        }
        mm.VisibleInstanceCount = i;
    }

    private static Color GetColorByType(NodeType type) => type switch
    {
        NodeType.GROUND => new Color(0.62f, 0.45f, 0.22f),   // 土黄
        NodeType.GRASS => new Color(0.29f, 0.51f, 0.02f),    // 浅绿
        NodeType.WATER => new Color(0.35f, 0.75f, 1.00f),    // 浅蓝（水面）
        NodeType.LILYPAD => new Color(0.45f, 0.78f, 0.35f),  // 青绿
        NodeType.TRAP => new Color(0.45f, 0.45f, 0.48f),     // 灰
        _ => Colors.Magenta,
    };

    /// <summary>
    /// 开局在控制台打印一次地形统计。
    /// 用来快速确认"这张图到底有没有水 / 草地 / 陷阱"——
    /// 如果水是 0，那画面上当然看不到蓝色，问题在生成参数而不是渲染。
    /// </summary>
    private void PrintTerrainStats()
    {
        int ground = 0, grass = 0, water = 0, lily = 0, trap = 0;

        for (int x = 0; x < WorldGenerator.WORLD_SIZE; x++)
        {
            for (int y = 0; y < WorldGenerator.WORLD_SIZE; y++)
            {
                switch (world.getWorldNode(x, y).type)
                {
                    case NodeType.WATER: water++; break;
                    case NodeType.GRASS: grass++; break;
                    case NodeType.LILYPAD: lily++; break;
                    case NodeType.TRAP: trap++; break;
                    default: ground++; break;
                }
            }
        }

        int total = WorldGenerator.WORLD_SIZE * WorldGenerator.WORLD_SIZE;
        GD.Print($"地图统计：地面 {ground}  草地 {grass}  水 {water}  荷叶 {lily}  陷阱 {trap}" +
                 $"    水占比 {water * 100.0 / total:0.0}%");
    }

    private void SetupSun()    {
        var sun = GetNode<DirectionalLight3D>("DirectionalLight3D");
        sun.LookAtFromPosition(new Vector3(60f, 120f, 40f), Vector3.Zero, Vector3.Up);
    }

    // =====================================================================
    //  HUD
    // =====================================================================
    private void UpdateHud()
    {
        if (hpLabel == null) return;

        hpLabel.Text = $"生命值 {ant.health:0.0} / {Ant.MAX_HEALTH:0.0}";

        // 体力低于 30% 变红（只在状态翻转时改主题，不要每帧都改）
        bool low = ant.health <= Ant.MAX_HEALTH * 0.3f;
        if (low != hpWasLow)
        {
            hpWasLow = low;
            hpLabel.AddThemeColorOverride("font_color", low ? new Color(1f, 0.4f, 0.35f) : Colors.White);
        }

        int available = World.MAX_FOOD - ant.foodEaten - world.FoodCount;
        foodLabel.Text = $"已吃 {ant.foodEaten} / {World.MAX_FOOD}    场上 {world.FoodCount}    还可放 {Mathf.Max(available, 0)}";

        stateLabel.Text = ant.state switch
        {
            Ant.AntState.Idle => "状态：待命（还没有食物）",
            Ant.AntState.Moving => "状态：赶路中",
            Ant.AntState.Dead => "状态：死亡",
            Ant.AntState.Full => "状态：吃饱了",
            _ => "",
        };
    }

    private void UpdateToast(float delta)
    {
        if (toastLabel == null || toastTimer <= 0) return;

        toastTimer -= delta;
        float a = Mathf.Clamp((float)toastTimer * 2f, 0f, 1f);   // 最后 0.5 秒淡出
        toastLabel.Modulate = new Color(1f, 1f, 1f, a);

        if (toastTimer <= 0) toastLabel.Text = "";
    }

    private void ShowToast(string msg)
    {
        if (toastLabel == null) return;
        toastLabel.Text = msg;
        toastLabel.Modulate = Colors.White;
        toastTimer = 2.2;
    }

    private void CreateUI()
    {
        uiLayer = GetNode<CanvasLayer>("UI");

        var root = new Control { Name = "Hud" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        uiLayer.AddChild(root);

        // ---- 左上角：体力 / 食物 / 状态 ----
        var info = new VBoxContainer { Position = new Vector2(18f, 14f) };
        info.AddThemeConstantOverride("separation", 2);
        info.MouseFilter = Control.MouseFilterEnum.Ignore;
        root.AddChild(info);

        hpLabel = MakeLabel("", 26);
        foodLabel = MakeLabel("", 18);
        stateLabel = MakeLabel("", 16);
        info.AddChild(hpLabel);
        info.AddChild(foodLabel);
        info.AddChild(stateLabel);

        // ---- 底部中间：操作提示 ----
        hintLabel = MakeLabel(
            "WASD 平移    滚轮 缩放    右键 / 中键 拖动转视角    右键单击 放食物（再点一次收回）", 16);
        hintLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        hintLabel.OffsetTop = -34f;
        hintLabel.OffsetBottom = -8f;
        hintLabel.OffsetLeft = 0f;
        hintLabel.OffsetRight = 0f;
        hintLabel.HorizontalAlignment = HorizontalAlignment.Center;
        hintLabel.Modulate = new Color(1f, 1f, 1f, 0.75f);
        root.AddChild(hintLabel);

        // ---- 底部中间偏上：浮动提示 ----
        toastLabel = MakeLabel("", 20);
        toastLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        toastLabel.OffsetTop = -74f;
        toastLabel.OffsetBottom = -44f;
        toastLabel.OffsetLeft = 0f;
        toastLabel.OffsetRight = 0f;
        toastLabel.HorizontalAlignment = HorizontalAlignment.Center;
        toastLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.4f));
        root.AddChild(toastLabel);

        // ---- 结束遮罩 ----
        CreateGameOverUI(root);
    }

    private void CreateGameOverUI(Control root)
    {
        gameOverOverlay = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.65f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        gameOverOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(gameOverOverlay);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        gameOverOverlay.AddChild(center);

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 30);
        margin.AddThemeConstantOverride("margin_right", 30);
        margin.AddThemeConstantOverride("margin_top", 24);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(margin);

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(440f, 0f) };
        box.AddThemeConstantOverride("separation", 14);
        margin.AddChild(box);

        gameOverTitle = MakeLabel("", 34);
        gameOverTitle.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(gameOverTitle);

        gameOverDetail = MakeLabel("", 18);
        gameOverDetail.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(gameOverDetail);

        box.AddChild(new HSeparator());

        var restartBtn = new Button { Text = "重新开始（同一张地图）" };
        restartBtn.Pressed += () => StartGame(currentSeed);
        box.AddChild(restartBtn);

        var randomBtn = new Button { Text = "新地图（随机种子）" };
        randomBtn.Pressed += () => StartGame(new Random().Next(1, 999999));
        box.AddChild(randomBtn);

        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(seedRow);

        seedInput = new LineEdit
        {
            PlaceholderText = "输入种子（整数）",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        seedRow.AddChild(seedInput);

        var seedBtn = new Button { Text = "用这个种子生成" };
        seedBtn.Pressed += OnSeedButtonPressed;
        seedRow.AddChild(seedBtn);
    }

    private void OnSeedButtonPressed()
    {
        string raw = (seedInput.Text ?? "").Trim();
        if (int.TryParse(raw, out int seed))
        {
            StartGame(seed);
        }
        else
        {
            ShowToast("种子必须是整数，比如 12345");
        }
    }

    private void ShowGameOver()
    {
        gameOverShown = true;

        bool win = ant.state == Ant.AntState.Full;
        gameOverTitle.Text = win ? "吃饱了！你赢了" : "死掉了……:(";
        gameOverTitle.AddThemeColorOverride("font_color", win ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.45f, 0.4f));

        string cause = ant.deathCause.HasValue ? DamageName(ant.deathCause.Value) : "发生了什么？";
        gameOverDetail.Text = win
            ? $"吃掉了 {ant.foodEaten} / {World.MAX_FOOD} 个食物\n剩余体力 {ant.health:0.0}"
            : $"死因：{cause}\n吃掉了 {ant.foodEaten} / {World.MAX_FOOD} 个食物";

        seedInput.Text = currentSeed.ToString();
        gameOverOverlay.Visible = true;
    }

    private static string DamageName(Ant.DamageType t) => t switch
    {
        Ant.DamageType.Fall => "摔死的",
        Ant.DamageType.Trap => "踩到了陷阱",
        Ant.DamageType.Drown => "淹死的",
        Ant.DamageType.OutOfWorld => "跑出了地图边界",
        _ => "不明原因",
    };

    private static Label MakeLabel(string text, int fontSize)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
        label.AddThemeConstantOverride("outline_size", 6);
        return label;
    }
}
