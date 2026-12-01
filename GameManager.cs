using Godot;
using System;
using LittleGluttonAnt;
using LittleGluttonAnt.Map;

public partial class GameManager : Node3D
{
    private World world;
    private Ant ant;
    private MultiMeshInstance3D terrainMultiMesh;
    private MeshInstance3D antVisual;

    // 游戏循环计时器
    private double tickTimer = 0;
    private const double TICK_RATE = 0.25; // 250ms 跑一次蚂蚁逻辑
    private Vector3 antTargetPos;

    public override void _Ready()
    {
        GD.Print("====== 游戏开始 ======");

        // 1. 生成世界数据
        world = new World(12345);
        ant = new Ant(world);

        // 2. 获取节点
        terrainMultiMesh = GetNode<MultiMeshInstance3D>("TerrainMultiMesh");

        // 3. 生成3D地形
        InitTerrainRender();

        // 4. 生成蚂蚁的视觉模型
        InitAntVisual();

        GD.Print("====== 初始化完毕 ======");
    }

    private void InitTerrainRender()
    {
        var multiMesh = new MultiMesh();
        // 【修复！必须给 MultiMesh 指定形状，这里用 1x1x1 的方块】
        multiMesh.Mesh = new BoxMesh();
        multiMesh.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
        multiMesh.UseColors = true;
        multiMesh.InstanceCount = 128 * 128;
        terrainMultiMesh.Multimesh = multiMesh;

        var mat = new StandardMaterial3D();
        mat.VertexColorUseAsAlbedo = true; // 启用顶点颜色
        mat.Roughness = 0.8f;
        terrainMultiMesh.MaterialOverride = mat;

        int index = 0;
        float offset = 128 / 2f;

        for (int x = 0; x < 128; x++)
        {
            for (int y = 0; y < 128; y++)
            {
                WorldNode node = world.getWorldNode(x, y);

                // 保证最矮的方块也能看见
                float height = Mathf.Max(node.hight, 0.5f);

                // 把方块中心居中到 (0,0,0)
                Vector3 pos = new Vector3(x - offset, height / 2f, y - offset);
                Vector3 scale = new Vector3(0.95f, height, 0.95f);

                Transform3D t = new Transform3D(Basis.Identity.Scaled(scale), pos);
                multiMesh.SetInstanceTransform(index, t);

                Color color = GetColorByType(node.type);
                multiMesh.SetInstanceColor(index, color);

                index++;
            }
        }
    }

    private void InitAntVisual()
    {
        // 创建一个圆柱体作为蚂蚁
        antVisual = new MeshInstance3D();
        antVisual.Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1.5f };

        var mat = new StandardMaterial3D { AlbedoColor = Colors.Red }; // 红色
        antVisual.MaterialOverride = mat;

        // 挂载到 Entities 节点下
        GetNode<Node3D>("Entities").AddChild(antVisual);

        // 初始化蚂蚁位置
        float offset = 128 / 2f;
        Vector3 spawnVisualPos = new Vector3(ant.pos.X - offset, ant.getCurrentNode().hight + 1f, ant.pos.Y - offset);
        antVisual.Position = spawnVisualPos;
        antTargetPos = spawnVisualPos;
    }

    public override void _Process(double delta)
    {
        if (ant.state == Ant.AntState.Dead || ant.state == Ant.AntState.Full) return;

        // 1. 每 250ms 执行一次蚂蚁的数据计算
        tickTimer += delta;
        if (tickTimer >= TICK_RATE)
        {
            tickTimer -= TICK_RATE;

            var oldPos = ant.pos;
            ant.runTick();

            // 如果蚂蚁坐标变了，更新视觉目标点
            if (ant.pos != oldPos)
            {
                float offset = 128 / 2f;
                antTargetPos = new Vector3(ant.pos.X - offset, ant.getCurrentNode().hight + 1f, ant.pos.Y - offset);
                GD.Print($"蚂蚁移动到了: {ant.pos.X}, {ant.pos.Y}");
            }
        }

        // 2. 每帧让视觉模型平滑滑向目标点 (Lerp)
        antVisual.Position = antVisual.Position.Lerp(antTargetPos, (float)(delta * 10.0));
    }

    private Color GetColorByType(NodeType type)
    {
        return type switch
        {
            NodeType.GROUND => new Color(0.6f, 0.4f, 0.2f),
            NodeType.GRASS => new Color(0.4f, 0.8f, 0.4f),
            NodeType.WATER => new Color(0.2f, 0.6f, 1.0f),
            NodeType.LILYPAD => new Color(0.2f, 0.8f, 0.6f),
            NodeType.TRAP => new Color(0.5f, 0.5f, 0.5f),
            _ => Colors.White
        };
    }
}