using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RabbitField : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;

    private sealed class Rabbit
    {
        public BoxCollider Collider;
        public Vector3 Takeoff;
        public Vector3 Landing;
    }

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private readonly List<Rabbit> rabbits = new();
    private readonly Dictionary<Collider, Rabbit> targets = new();
    private Vector3 center;
    private Transform field;
    private float hopElapsed;

    private void Start()
    {
        center = transform.position - Vector3.up;
        field = new GameObject("Rabbit Field").transform;
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        ground.transform.SetParent(field, false);
        ground.transform.position = center - Vector3.up * 0.05f;
        float width = 2f * settings.ArenaHalfSize;
        ground.transform.localScale = new Vector3(width, 0.1f, width);
        ground.GetComponent<BoxCollider>().enabled = false;
        Tint(ground.GetComponent<MeshRenderer>(), new Color(0.37f, 0.58f, 0.42f));

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        SpawnRabbit(center + forward * 3f);
    }

    private void Update()
    {
        float duration = Mathf.Max(0.1f, settings.RabbitHopInterval);
        hopElapsed += Time.deltaTime;
        while (hopElapsed >= duration)
        {
            hopElapsed -= duration;
            int landingCount = rabbits.Count;
            for (int i = 0; i < landingCount; i++)
            {
                Rabbit rabbit = rabbits[i];
                Vector3 landing = rabbit.Landing;
                BeginHop(rabbit, landing);
                if (rabbits.Count < settings.RabbitLimit)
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

    public bool IsTarget(Collider target) => targets.ContainsKey(target);

    public void RemoveRabbit(Collider target)
    {
        if (!targets.TryGetValue(target, out Rabbit rabbit))
            return;

        targets.Remove(target);
        rabbits.Remove(rabbit);
        target.enabled = false;
        Destroy(target.gameObject);
    }

    private void SpawnRabbit(Vector3 position)
    {
        GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cube);
        model.name = "Rabbit";
        model.transform.SetParent(field, false);
        model.transform.localScale = Vector3.one * settings.RabbitSize;
        BoxCollider collider = model.GetComponent<BoxCollider>();
        collider.isTrigger = true;
        PrimitiveVisual.Attach(model, settings.RabbitVisualPrefab);
        if (settings.RabbitVisualPrefab == null)
            Tint(model.transform.Find("Visual").GetComponent<MeshRenderer>(), new Color(1f, 0.66f, 0.78f));

        var rabbit = new Rabbit { Collider = collider };
        position.y = center.y + settings.RabbitSize * 0.5f;
        model.transform.position = position;
        BeginHop(rabbit, position);
        rabbits.Add(rabbit);
        targets.Add(collider, rabbit);
    }

    private void BeginHop(Rabbit rabbit, Vector3 takeoff)
    {
        Vector2 offset = Random.insideUnitCircle.normalized * settings.RabbitHopDistance;
        float limit = Mathf.Max(0f, settings.ArenaHalfSize - settings.RabbitSize * 0.5f);
        rabbit.Takeoff = takeoff;
        rabbit.Landing = new Vector3(
            Mathf.Clamp(takeoff.x + offset.x, center.x - limit, center.x + limit),
            takeoff.y,
            Mathf.Clamp(takeoff.z + offset.y, center.z - limit, center.z + limit));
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
