using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class RabbitField : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;

    private sealed class Rabbit
    {
        public BoxCollider Collider;
        public Vector3 Takeoff;
        public Vector3 Landing;
        public int OffspringCount;
    }

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private readonly List<Rabbit> rabbits = new();
    private readonly Dictionary<Collider, Rabbit> targets = new();
    private readonly Dictionary<Vector2Int, int> landingColumns = new();
    private Vector3 center;
    private Transform field;
    private float hopElapsed;
    private bool firstRabbitRevealed;

    public bool HasStarted { get; private set; }

    private void Start()
    {
        center = transform.position - Vector3.up;
        field = new GameObject("Rabbit Field").transform;
        CreateCage();
        if (!TryGetComponent(out OpeningStory opening) || !opening.isActiveAndEnabled)
            StartGame();
    }

    public void StartGame()
    {
        RevealFirstRabbit();
        HasStarted = true;
    }

    public void RevealFirstRabbit()
    {
        if (firstRabbitRevealed)
            return;

        firstRabbitRevealed = true;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        SpawnRabbit(center + forward * 3f + Vector3.up * (settings.RabbitSize * 0.5f));
    }

    private void Update()
    {
        if (!HasStarted || IsGameOver)
            return;

        float duration = Mathf.Max(0.1f, settings.RabbitHopInterval);
        hopElapsed += Time.deltaTime;
        while (hopElapsed >= duration)
        {
            hopElapsed -= duration;
            landingColumns.Clear();
            int landingCount = rabbits.Count;
            for (int i = 0; i < landingCount; i++)
            {
                Rabbit rabbit = rabbits[i];
                Vector3 landing = rabbit.Landing;
                BeginHop(rabbit, landing);
                for (int child = 0; child < rabbit.OffspringCount; child++)
                    SpawnRabbit(landing);
            }
        }

        float phase = hopElapsed / duration;
        float height = settings.RabbitJumpHeight * 4f * phase * (1f - phase);
        foreach (Rabbit rabbit in rabbits)
        {
            rabbit.Collider.transform.position =
                Vector3.Lerp(rabbit.Takeoff, rabbit.Landing, phase) + Vector3.up * height;
        }
    }

    public enum EndReason
    {
        None,
        Crushed,
        NoRabbits
    }

    public EndReason GameOverReason { get; private set; }
    public bool IsGameOver => GameOverReason != EndReason.None;

    public void EndGameByCrushing() => GameOverReason = EndReason.Crushed;

    private void CreateCage()
    {
        float halfSize = settings.ArenaHalfSize;
        const float wallHeight = 2f;
        const float wallThickness = 0.16f;
        float width = halfSize * 2f;
        float wallOffset = halfSize + wallThickness * 0.5f;
        Vector3 wallCenter = center + Vector3.up * (wallHeight * 0.5f);
        Color wallColor = new Color(0.43f, 0.46f, 0.51f);
        CreateBlock("Floor", center - Vector3.up * 0.05f,
            new Vector3(width, 0.1f, width), new Color(0.37f, 0.58f, 0.42f));
        for (int side = -1; side <= 1; side += 2)
        {
            CreateBlock("Cage Wall", wallCenter + Vector3.right * (side * wallOffset),
                new Vector3(wallThickness, wallHeight, width + 2f * wallThickness), wallColor);
            CreateBlock("Cage Wall", wallCenter + Vector3.forward * (side * wallOffset),
                new Vector3(width, wallHeight, wallThickness), wallColor);
        }
    }

    private void CreateBlock(string blockName, Vector3 position, Vector3 scale, Color color)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = blockName;
        block.transform.SetParent(field, false);
        block.transform.position = position;
        block.transform.localScale = scale;
        Tint(block.GetComponent<MeshRenderer>(), color);
    }

    public bool IsTarget(Collider target) => targets.ContainsKey(target);

    public bool TookOffFromStack(Collider target) =>
        targets.TryGetValue(target, out Rabbit rabbit) &&
        rabbit.Takeoff.y > center.y + settings.RabbitSize;

    public void RemoveRabbit(Collider target)
    {
        if (!targets.TryGetValue(target, out Rabbit rabbit))
            return;

        targets.Remove(target);
        rabbits.Remove(rabbit);
        target.enabled = false;
        Destroy(target.gameObject);
        if (rabbits.Count == 0)
            GameOverReason = EndReason.NoRabbits;
    }

    private void SpawnRabbit(Vector3 position)
    {
        float rareChance = settings.RareRabbitChance;
        bool isRare = rareChance >= 1f || Random.value < rareChance;
        GameObject prefab = isRare ? settings.RareRabbitVisualPrefab : settings.RabbitVisualPrefab;
        GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
        model.name = isRare ? "Rare Rabbit" : "Rabbit";
        model.transform.SetParent(field, false);
        model.transform.localScale = Vector3.one * settings.RabbitSize;
        BoxCollider collider = model.GetComponent<BoxCollider>();
        collider.isTrigger = true;
        PrimitiveVisual.Attach(model, prefab);
        if (prefab == null)
        {
            Color color = isRare ? new Color(1f, 0.76f, 0.16f) : new Color(1f, 0.66f, 0.78f);
            Tint(model.transform.Find("Visual").GetComponent<MeshRenderer>(), color);
        }

        var rabbit = new Rabbit { Collider = collider, OffspringCount = isRare ? 3 : 1 };
        model.transform.position = position;
        BeginHop(rabbit, position);
        rabbits.Add(rabbit);
        targets.Add(collider, rabbit);
    }

    private void BeginHop(Rabbit rabbit, Vector3 takeoff)
    {
        Vector3 towardPlayer = Vector3.ProjectOnPlane(transform.position - takeoff, Vector3.up);
        Vector2 chase = new Vector2(towardPlayer.x, towardPlayer.z).normalized;
        Vector2 offset = (Random.insideUnitCircle.normalized + 0.5f * chase).normalized *
            settings.RabbitHopDistance;
        float size = settings.RabbitSize;
        int edge = Mathf.Max(0, Mathf.FloorToInt((settings.ArenaHalfSize - size * 0.5f) / size));
        var column = new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt((takeoff.x + offset.x - center.x) / size), -edge, edge),
            Mathf.Clamp(Mathf.RoundToInt((takeoff.z + offset.y - center.z) / size), -edge, edge));
        landingColumns.TryGetValue(column, out int layer);
        landingColumns[column] = layer + 1;
        rabbit.Takeoff = takeoff;
        rabbit.Landing = center + new Vector3(column.x * size, (layer + 0.5f) * size, column.y * size);
    }

    private static void Tint(MeshRenderer renderer, Color color)
    {
        var properties = new MaterialPropertyBlock();
        properties.SetColor(BaseColor, color);
        renderer.SetPropertyBlock(properties);
    }

    private void OnDestroy()
    {
        if (field != null)
            Destroy(field.gameObject);
    }
}
