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
        public Collider BallHitbox;
        public Vector3 Takeoff;
        public Vector3 Landing;
        public int OffspringCount;
        public Vector3 Position;
        public Vector3 PushOffset;
        public Rabbit NextInCell;
        public Vector3Int LandingSlot;
        public float HopElapsed;
        public float HopDuration;
        public Transform Visual;
        public Quaternion VisualRotation;
    }

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly Vector3[] SideDirections =
        { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
    private readonly List<Rabbit> rabbits = new();
    private readonly List<(Rabbit Parent, double DueAt)> delayedBirths = new();
    private readonly Dictionary<Collider, Rabbit> targets = new();
    private readonly Dictionary<Collider, Rabbit> ballTargets = new();
    private readonly HashSet<Vector3Int> landingSlots = new();
    private readonly Dictionary<Vector3Int, Rabbit> occupiedCells = new();
    private Vector3 center;
    private Transform field;
    private Mesh cageGrilleMesh;
    private bool firstRabbitRevealed;
    private double startedAt;
    private double endedAt;

    public bool HasStarted { get; private set; }
    public int RabbitCount => rabbits.Count;
    private int LandingEdge => Mathf.Max(0,
        Mathf.FloorToInt((settings.ArenaHalfSize - settings.RabbitSize * 0.5f) / settings.RabbitSize));
    private int LandingLayers => Mathf.FloorToInt(settings.CageHeight / settings.RabbitSize);
    public double SurvivalTime => HasStarted
        ? (IsGameOver ? endedAt : Time.timeAsDouble) - startedAt
        : 0.0;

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
        if (HasStarted)
            return;

        RevealFirstRabbit();
        startedAt = Time.timeAsDouble;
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

        int existingCount = rabbits.Count;
        for (int i = 0; i < existingCount; i++)
        {
            Rabbit rabbit = rabbits[i];
            rabbit.HopElapsed += Time.deltaTime;
            while (rabbit.HopElapsed >= rabbit.HopDuration)
            {
                rabbit.HopElapsed -= rabbit.HopDuration;
                CompleteLanding(rabbit, rabbit.Landing, rabbit.LandingSlot.y > 0);
            }

            if (rabbit.HopElapsed >= rabbit.HopDuration * 0.5f && TryLandOnRabbit(rabbit, out Vector3 landing))
            {
                rabbit.HopElapsed = 0f;
                rabbit.PushOffset = Vector3.zero;
                CompleteLanding(rabbit, landing, true);
            }
        }

        ProcessDelayedBirths();
        float size = settings.RabbitSize;
        occupiedCells.Clear();
        foreach (Rabbit rabbit in rabbits)
        {
            rabbit.PushOffset = Vector3.MoveTowards(rabbit.PushOffset, Vector3.zero, 0.6f * Time.deltaTime);
            Vector3 intended = ClampRabbitToCage(HopPosition(rabbit) + rabbit.PushOffset, size);
            if (TryResolveRabbitContact(intended, rabbit.Position, size, out Vector3 resolved))
            {
                PlaceRabbit(rabbit, resolved, size);
                continue;
            }

            if (FindOverlappingRabbit(rabbit.Landing, size) == null)
            {
                PlaceRabbit(rabbit, rabbit.Landing, size);
                continue;
            }

            // In a fully crowded frame, the reserved spots provide a non-overlapping layout.
            occupiedCells.Clear();
            foreach (Rabbit placed in rabbits)
                PlaceRabbit(placed, placed.Landing, size);
            break;
        }
    }

    private void CompleteLanding(Rabbit rabbit, Vector3 landing, bool onStack)
    {
        landingSlots.Remove(rabbit.LandingSlot);
        BeginHop(rabbit, landing);
        if (onStack)
        {
            double dueAt = Time.timeAsDouble + Mathf.Max(0.1f, settings.StackedBirthDelay);
            delayedBirths.Add((rabbit, dueAt));
            return;
        }

        SpawnOffspring(rabbit, landing);
    }

    private void ProcessDelayedBirths()
    {
        double now = Time.timeAsDouble;
        for (int i = delayedBirths.Count - 1; i >= 0; i--)
        {
            var (parent, dueAt) = delayedBirths[i];
            if (parent.Collider == null || !targets.ContainsKey(parent.Collider))
            {
                delayedBirths.RemoveAt(i);
                continue;
            }

            if (now < dueAt)
                continue;

            delayedBirths.RemoveAt(i);
            SpawnOffspring(parent, parent.Position);
        }
    }

    private void SpawnOffspring(Rabbit rabbit, Vector3 position)
    {
        for (int child = 0; child < rabbit.OffspringCount; child++)
            SpawnRabbit(position);
    }

    private bool TryLandOnRabbit(Rabbit rabbit, out Vector3 landing)
    {
        float size = settings.RabbitSize;
        landing = ClampRabbitToCage(HopPosition(rabbit) + rabbit.PushOffset, size);
        if (landing.y >= rabbit.Position.y)
            return false;

        Vector3Int lowestCell = CellAt(landing - Vector3.up * size, size);
        int highestCell = CellAt(rabbit.Position - Vector3.up * size, size).y;
        float landingHeight = float.NegativeInfinity;
        // Use the previous physics pose for every rabbit so landing does not depend on update order.
        for (int x = -1; x <= 1; x++)
        for (int z = -1; z <= 1; z++)
        for (int y = lowestCell.y; y <= highestCell; y++)
        {
            var cell = new Vector3Int(lowestCell.x + x, y, lowestCell.z + z);
            occupiedCells.TryGetValue(cell, out Rabbit support);
            for (; support != null; support = support.NextInCell)
            {
                if (support == rabbit || support.Collider == null || !targets.ContainsKey(support.Collider))
                    continue;

                float top = support.Position.y + size;
                if (top >= landing.y && top <= rabbit.Position.y &&
                    Mathf.Abs(support.Position.x - landing.x) < size &&
                    Mathf.Abs(support.Position.z - landing.z) < size)
                {
                    landingHeight = Mathf.Max(landingHeight, top);
                }
            }
        }

        if (float.IsNegativeInfinity(landingHeight))
            return false;

        landing.y = landingHeight;
        return true;
    }

    private void PlaceRabbit(Rabbit rabbit, Vector3 position, float size)
    {
        rabbit.Position = position;
        rabbit.Collider.transform.position = position;
        Vector3Int cell = CellAt(position, size);
        occupiedCells.TryGetValue(cell, out rabbit.NextInCell);
        occupiedCells[cell] = rabbit;
    }

    private Vector3 HopPosition(Rabbit rabbit)
    {
        float phase = rabbit.HopElapsed / rabbit.HopDuration;
        float height = settings.RabbitJumpHeight * 4f * phase * (1f - phase);
        return Vector3.Lerp(rabbit.Takeoff, rabbit.Landing, phase) + Vector3.up * height;
    }

    private Vector3 ClampRabbitToCage(Vector3 position, float size)
    {
        float limit = Mathf.Max(0f, settings.ArenaHalfSize - size * 0.5f);
        position.x = Mathf.Clamp(position.x, center.x - limit, center.x + limit);
        position.y = Mathf.Clamp(position.y, center.y + size * 0.5f, center.y + settings.CageHeight - size * 0.5f);
        position.z = Mathf.Clamp(position.z, center.z - limit, center.z + limit);
        return position;
    }

    public bool CanPushRabbit(Collider target, Vector3 displacement)
    {
        if (!targets.TryGetValue(target, out Rabbit rabbit))
            return false;

        float size = settings.RabbitSize;
        int steps = Mathf.Max(1, Mathf.CeilToInt(displacement.magnitude / (size * 0.5f)));
        for (int i = 1; i <= steps; i++)
        {
            Vector3 position = rabbit.Position + displacement * ((float)i / steps);
            if (position != ClampRabbitToCage(position, size) || FindOverlappingRabbit(position, size, rabbit) != null)
                return false;
        }

        return true;
    }

    public void PushRabbit(Collider target, Vector3 displacement)
    {
        Rabbit rabbit = targets[target];
        rabbit.Position += displacement;
        rabbit.PushOffset = rabbit.Position - HopPosition(rabbit);
        rabbit.Collider.transform.position = rabbit.Position;
    }

    private bool TryResolveRabbitContact(Vector3 intended, Vector3 previous, float size, out Vector3 resolved)
    {
        resolved = intended;
        Rabbit blocker = FindOverlappingRabbit(intended, size);
        if (blocker == null)
            return true;

        float limit = Mathf.Max(0f, settings.ArenaHalfSize - size * 0.5f);
        float nearestDistanceSquared = float.PositiveInfinity;
        Vector3 nearest = intended;
        foreach (Vector3 side in SideDirections)
        {
            float distance = size + Vector3.Dot(blocker.Position - intended, side);
            Vector3 candidate = intended + side * distance;
            float distanceSquared = (candidate - previous).sqrMagnitude;
            if (distanceSquared >= nearestDistanceSquared ||
                Mathf.Abs(candidate.x - center.x) > limit || Mathf.Abs(candidate.z - center.z) > limit ||
                FindOverlappingRabbit(candidate, size) != null)
                continue;

            nearest = candidate;
            nearestDistanceSquared = distanceSquared;
        }

        if (!float.IsPositiveInfinity(nearestDistanceSquared))
        {
            resolved = nearest;
            return true;
        }

        do
        {
            intended.y = blocker.Position.y + size;
            if (intended.y > center.y + settings.CageHeight - size * 0.5f)
                return false;

            blocker = FindOverlappingRabbit(intended, size);
        }
        while (blocker != null);

        resolved = intended;
        return true;
    }

    private Rabbit FindOverlappingRabbit(Vector3 position, float size, Rabbit ignored = null)
    {
        Vector3Int cell = CellAt(position, size);
        const float contactTolerance = 0.0001f;
        float overlapLimit = size - contactTolerance;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        {
            occupiedCells.TryGetValue(cell + new Vector3Int(x, y, z), out Rabbit rabbit);
            for (; rabbit != null; rabbit = rabbit.NextInCell)
            {
                if (rabbit == ignored)
                    continue;

                Vector3 difference = position - rabbit.Position;
                if (Mathf.Abs(difference.x) < overlapLimit &&
                    Mathf.Abs(difference.y) < overlapLimit &&
                    Mathf.Abs(difference.z) < overlapLimit)
                    return rabbit;
            }
        }

        return null;
    }

    private Vector3Int CellAt(Vector3 position, float size) =>
        Vector3Int.FloorToInt((position - center) / size);

    public enum EndReason
    {
        None,
        Crushed,
        NoRabbits
    }

    public EndReason GameOverReason { get; private set; }
    public bool IsGameOver => GameOverReason != EndReason.None;

    public void EndGameByCrushing() => EndGame(EndReason.Crushed);

    private void EndGame(EndReason reason)
    {
        if (IsGameOver)
            return;

        endedAt = Time.timeAsDouble;
        GameOverReason = reason;
    }

    private void CreateCage()
    {
        float wallHeight = settings.CageHeight;
        const float wallThickness = 0.16f;
        float width = settings.ArenaHalfSize * 2f;
        float wallOffset = (width + wallThickness) * 0.5f;
        Vector3 wallCenter = Vector3.up * (wallHeight * 0.5f);
        var cage = new GameObject("Cage");
        cage.transform.SetParent(field, false);
        cage.transform.position = center;

        AddCageCollider(cage, Vector3.down * 0.05f, new Vector3(width, 0.1f, width));
        AddCageCollider(cage, Vector3.up * (wallHeight + 0.05f), new Vector3(width, 0.1f, width));
        for (int side = -1; side <= 1; side += 2)
        {
            AddCageCollider(cage, wallCenter + Vector3.right * (side * wallOffset),
                new Vector3(wallThickness, wallHeight, width + 2f * wallThickness));
            AddCageCollider(cage, wallCenter + Vector3.forward * (side * wallOffset),
                new Vector3(width, wallHeight, wallThickness));
        }

        if (settings.CageVisualPrefab != null)
        {
            GameObject model = Instantiate(settings.CageVisualPrefab, cage.transform, false);
            PrimitiveVisual.RemoveColliders(model);
            ApplyCageMaterialFallback(model);
            return;
        }

        CreateDefaultCage(cage.transform, width, wallHeight, wallOffset);
    }

    private static void AddCageCollider(GameObject cage, Vector3 position, Vector3 size)
    {
        BoxCollider box = cage.AddComponent<BoxCollider>();
        box.center = position;
        box.size = size;
    }

    private void CreateDefaultCage(Transform parent, float width, float height, float wallOffset)
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Cage Floor";
        floor.transform.SetParent(parent, false);
        floor.transform.localPosition = Vector3.down * 0.05f;
        floor.transform.localScale = new Vector3(width, 0.1f, width);
        PrimitiveVisual.RemoveColliders(floor);
        Mesh cube = floor.GetComponent<MeshFilter>().sharedMesh;
        MeshRenderer floorRenderer = floor.GetComponent<MeshRenderer>();
        if (settings.CageMaterial != null)
            floorRenderer.sharedMaterial = settings.CageMaterial;

        Tint(floorRenderer, new Color(0.37f, 0.58f, 0.42f));

        int segments = Mathf.CeilToInt(width / 0.4f);
        var pieces = new List<CombineInstance>();
        void AddPiece(Vector3 position, Vector3 scale)
        {
            pieces.Add(new CombineInstance
            {
                mesh = cube,
                transform = Matrix4x4.TRS(position, Quaternion.identity, scale)
            });
        }

        for (int side = -1; side <= 1; side += 2)
        {
            float edge = side * wallOffset;
            for (int i = 0; i <= segments; i++)
            {
                float along = Mathf.Lerp(-wallOffset, wallOffset, (float)i / segments);
                var bar = new Vector3(0.065f, height, 0.065f);
                AddPiece(new Vector3(edge, height * 0.5f, along), bar);
                if (i > 0 && i < segments)
                    AddPiece(new Vector3(along, height * 0.5f, edge), bar);
            }

            for (int rail = 0; rail < 2; rail++)
            {
                float y = rail == 0 ? 0.06f : height - 0.06f;
                float span = wallOffset * 2f;
                AddPiece(new Vector3(edge, y, 0f), new Vector3(0.12f, 0.12f, span));
                AddPiece(new Vector3(0f, y, edge), new Vector3(span, 0.12f, 0.12f));
            }
        }

        for (int i = 0; i <= segments; i++)
        {
            float along = Mathf.Lerp(-wallOffset, wallOffset, (float)i / segments);
            float span = wallOffset * 2f;
            AddPiece(new Vector3(along, height + 0.0325f, 0f), new Vector3(0.065f, 0.065f, span));
            AddPiece(new Vector3(0f, height + 0.0325f, along), new Vector3(span, 0.065f, 0.065f));
        }

        var grille = new GameObject("Cage Grille", typeof(MeshFilter), typeof(MeshRenderer));
        grille.transform.SetParent(parent, false);
        cageGrilleMesh = new Mesh
        {
            name = "Cage Grille",
            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
        };
        cageGrilleMesh.CombineMeshes(pieces.ToArray());
        grille.GetComponent<MeshFilter>().sharedMesh = cageGrilleMesh;
        MeshRenderer renderer = grille.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = floorRenderer.sharedMaterial;
        Tint(renderer, new Color(0.27f, 0.31f, 0.36f));
    }

    private void ApplyCageMaterialFallback(GameObject model)
    {
        Material fallback = settings.CageMaterial;
        if (fallback == null)
            return;

        var properties = new MaterialPropertyBlock();
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool replaced = false;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                Material original = materials[slot];
                Shader shader = original != null ? original.shader : null;
                if (shader != null && shader.isSupported && shader.name != "Hidden/InternalErrorShader" &&
                    shader.name != "Standard" && shader.name != "Standard (Specular setup)" &&
                    !shader.name.StartsWith("Legacy Shaders/", System.StringComparison.Ordinal))
                    continue;

                materials[slot] = fallback;
                replaced = true;
                if (original == null)
                    continue;

                renderer.GetPropertyBlock(properties, slot);
                if (original.HasProperty("_BaseColor"))
                    properties.SetColor(BaseColor, original.GetColor("_BaseColor"));
                else if (original.HasProperty("_Color"))
                    properties.SetColor(BaseColor, original.GetColor("_Color"));

                string map = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (original.HasProperty(map) && original.GetTexture(map) is Texture texture)
                    properties.SetTexture("_BaseMap", texture);
                renderer.SetPropertyBlock(properties, slot);
            }

            if (replaced)
                renderer.sharedMaterials = materials;
        }
    }

    public bool IsTarget(Collider target) => targets.ContainsKey(target);
    public bool IsBallTarget(Collider target) => ballTargets.ContainsKey(target);

    public bool IsPartOfStack(Collider target)
    {
        if (!targets.TryGetValue(target, out Rabbit rabbit))
            return false;

        float size = settings.RabbitSize;
        if (rabbit.Takeoff.y > center.y + size)
            return true;

        const float contactProbe = 0.005f;
        if (rabbit.Position.y < center.y + 1.5f * size - contactProbe)
            return false;

        Rabbit support = FindOverlappingRabbit(rabbit.Position - Vector3.up * contactProbe, size, rabbit);
        return support != null && support.Position.y < rabbit.Position.y;
    }

    public void RemoveRabbit(Collider target)
    {
        if (!ballTargets.TryGetValue(target, out Rabbit rabbit))
            return;

        ballTargets.Remove(target);
        targets.Remove(rabbit.Collider);
        rabbits.Remove(rabbit);
        landingSlots.Remove(rabbit.LandingSlot);
        rabbit.BallHitbox.enabled = false;
        rabbit.Collider.enabled = false;
        Destroy(rabbit.Collider.gameObject);
        if (rabbits.Count == 0)
            EndGame(EndReason.NoRabbits);
    }

    private void SpawnRabbit(Vector3 position)
    {
        long columnsPerSide = 2L * LandingEdge + 1;
        if (landingSlots.Count >= columnsPerSide * columnsPerSide * LandingLayers)
            return;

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
        Transform visual = model.transform.Find("Visual");
        if (prefab == null)
        {
            Color color = isRare ? new Color(1f, 0.76f, 0.16f) : new Color(1f, 0.66f, 0.78f);
            Tint(visual.GetComponent<MeshRenderer>(), color);
        }

        var rabbit = new Rabbit
        {
            Collider = collider,
            BallHitbox = prefab == null ? collider : CreateBallHitbox(visual, collider),
            Position = position,
            OffspringCount = isRare ? 3 : 1,
            Visual = visual,
            VisualRotation = visual.localRotation
        };
        model.transform.position = position;
        BeginHop(rabbit, position);
        rabbits.Add(rabbit);
        targets.Add(collider, rabbit);
        ballTargets.Add(rabbit.BallHitbox, rabbit);
    }

    private static Collider CreateBallHitbox(Transform visual, Collider fallback)
    {
        Bounds bounds = default;
        bool hasBounds = false;
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                continue;

            Bounds local = renderer.localBounds;
            Matrix4x4 toVisual = visual.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3(x, y, z));
                Vector3 point = toVisual.MultiplyPoint3x4(corner);
                if (hasBounds)
                    bounds.Encapsulate(point);
                else
                    bounds = new Bounds(point, Vector3.zero);
                hasBounds = true;
            }
        }

        if (!hasBounds)
            return fallback;

        var hitbox = new GameObject("Ball Hitbox");
        hitbox.layer = fallback.gameObject.layer;
        hitbox.transform.SetParent(visual, false);
        BoxCollider box = hitbox.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = Vector3.Max(bounds.size, Vector3.one * 0.01f);
        box.isTrigger = true;
        return box;
    }

    private void BeginHop(Rabbit rabbit, Vector3 takeoff)
    {
        Vector3 towardPlayer = Vector3.ProjectOnPlane(transform.position - takeoff, Vector3.up);
        Vector2 chase = new Vector2(towardPlayer.x, towardPlayer.z).normalized;
        float size = settings.RabbitSize;
        int edge = LandingEdge;
        int startX = Mathf.RoundToInt((takeoff.x - center.x) / size);
        int startZ = Mathf.RoundToInt((takeoff.z - center.z) / size);
        Vector3Int slot = default;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Vector2 offset = (Random.insideUnitCircle.normalized + 0.35f * chase).normalized *
                (settings.RabbitHopDistance * Random.Range(0.75f, 1.25f));
            slot.x = Mathf.Clamp(Mathf.RoundToInt((takeoff.x + offset.x - center.x) / size), -edge, edge);
            slot.z = Mathf.Clamp(Mathf.RoundToInt((takeoff.z + offset.y - center.z) / size), -edge, edge);
            if (slot.x != startX || slot.z != startZ)
                break;
        }

        slot = ReserveLandingSlot(slot, edge);
        rabbit.LandingSlot = slot;
        rabbit.HopDuration = Mathf.Max(0.1f, settings.RabbitHopInterval * Random.Range(0.8f, 1.2f));
        rabbit.Takeoff = takeoff;
        rabbit.Landing = center + new Vector3(slot.x * size, (slot.y + 0.5f) * size, slot.z * size);
        Vector3 heading = Vector3.ProjectOnPlane(rabbit.Landing - takeoff, Vector3.up);
        if (heading.sqrMagnitude > 0.0001f)
            rabbit.Visual.localRotation = Quaternion.LookRotation(heading) * rabbit.VisualRotation;
    }

    private Vector3Int ReserveLandingSlot(Vector3Int preferred, int edge)
    {
        int layers = LandingLayers;
        for (int y = 0; y < layers; y++)
        {
            var slot = new Vector3Int(preferred.x, y, preferred.z);
            if (landingSlots.Add(slot))
                return slot;
        }

        for (int y = 0; y < layers; y++)
        for (int x = -edge; x <= edge; x++)
        for (int z = -edge; z <= edge; z++)
        {
            var slot = new Vector3Int(x, y, z);
            if (landingSlots.Add(slot))
                return slot;
        }

        throw new System.InvalidOperationException("No cage landing slot was available.");
    }

    private static void Tint(MeshRenderer renderer, Color color)
    {
        var properties = new MaterialPropertyBlock();
        properties.SetColor(BaseColor, color);
        renderer.SetPropertyBlock(properties);
    }

    private void OnDestroy()
    {
        if (cageGrilleMesh != null)
            Destroy(cageGrilleMesh);
        if (field != null)
            Destroy(field.gameObject);
    }
}
