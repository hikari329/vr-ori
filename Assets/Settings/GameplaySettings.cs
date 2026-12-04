using UnityEngine;

public sealed class GameplaySettings : ScriptableObject
{
    [Header("Cylinders")]
    [Tooltip("Optional appearance prefab. Its colliders are ignored.")]
    public GameObject CylinderVisualPrefab;
    [Tooltip("Spawn cylinders directly on their assigned orbit.")]
    public bool SpawnOnOrbit = true;
    [Min(100.01f), Tooltip("Minimum launch distance in metres when Spawn On Orbit is off.")]
    public float MinimumStartDistance = 105f;
    [Min(0.01f), Tooltip("Radius increase per shell in metres.")]
    public float ShellSpacing = 2f;
    [Min(0.01f), Tooltip("Approach speed in metres per second.")]
    public float ApproachSpeed = 25f;
    [Min(0f)] public float OrbitDegreesPerSecond = 90f;
    [Min(0.01f), Tooltip("Seconds between cylinder launches.")]
    public float SpawnInterval = 20f;
    [Range(0f, 90f)] public float InclinedOrbitDegrees = 45f;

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
