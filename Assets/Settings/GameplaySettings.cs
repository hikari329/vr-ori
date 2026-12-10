using UnityEngine;

public sealed class GameplaySettings : ScriptableObject
{
    [Header("Rabbits")]
    [Tooltip("Optional appearance prefab. Its colliders are ignored.")]
    public GameObject RabbitVisualPrefab;
    [Min(0.1f)] public float RabbitSize = 0.65f;
    [Min(0.1f), Tooltip("Seconds per jump. Each rabbit produces one offspring on landing.")]
    public float RabbitHopInterval = 2f;
    [Min(0f)] public float RabbitJumpHeight = 1.2f;
    [Min(0f)] public float RabbitHopDistance = 1.8f;
    [Min(1)] public int RabbitLimit = 128;

    [Header("Movement")]
    [Min(0.1f)] public float MoveSpeed = 4f;
    [Min(4f)] public float ArenaHalfSize = 12f;

    [Header("Balls")]
    [Tooltip("Optional appearance prefab. Its colliders are ignored.")]
    public GameObject BallVisualPrefab;
    [Min(0.001f)] public float BallRadius = 0.06f;
    [Min(0.01f), Tooltip("Ball speed in metres per second.")]
    public float BallSpeed = 35f;
    [Min(0.01f), Tooltip("Seconds before a ball expires.")]
    public float BallLifetime = 4f;
    [Min(0.01f), Tooltip("Seconds between shots while holding FIRE.")]
    public float FireInterval = 0.2f;

    [Header("View")]
    [Min(0f)] public float PointerSensitivity = 0.15f;
    [Min(0f)] public float StickDegreesPerSecond = 120f;
    [Range(0f, 89f)] public float PitchLimit = 89f;
}
