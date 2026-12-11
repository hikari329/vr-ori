using UnityEngine;

public sealed class GameplaySettings : ScriptableObject
{
    [Header("Rabbits")]
    [Tooltip("Optional appearance prefab. Its colliders are ignored.")]
    public GameObject RabbitVisualPrefab;
    [Tooltip("Optional appearance prefab for rare rabbits. Its colliders are ignored.")]
    public GameObject RareRabbitVisualPrefab;
    [Range(0f, 1f), Tooltip("Chance for a new rabbit to be rare and produce three offspring per landing.")]
    public float RareRabbitChance = 0.02f;
    [Min(0.1f)] public float RabbitSize = 0.65f;
    [Min(0.1f), Tooltip("Average seconds per jump.")]
    public float RabbitHopInterval = 2f;
    [Min(0.1f), Tooltip("Seconds to wait before reproducing after landing on another rabbit.")]
    public float StackedBirthDelay = 2f;
    [Min(0f)] public float RabbitJumpHeight = 1.2f;
    [Min(0f)] public float RabbitHopDistance = 2.6f;

    [Header("Movement")]
    [Min(0.1f)] public float MoveSpeed = 4f;

    [Header("Cage")]
    [Min(4f)] public float ArenaHalfSize = 6f;
    [Min(1f)] public float CageHeight = 10f;
    [Tooltip("Optional cage model. Use the floor centre as the origin and match Arena Half Size and Cage Height. Its colliders are ignored.")]
    public GameObject CageVisualPrefab;
    [Tooltip("Build-included material for the default cage and unsupported cage prefab materials.")]
    public Material CageMaterial;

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

    [Header("Firepower Scaling")]
    [Min(1), Tooltip("One firepower tier per this many live rabbits.")]
    public int RabbitsPerFirepowerTier = 16;
    [Min(0)] public int MaxFirepowerTier = 4;
    [Min(0f), Tooltip("Fraction of base ball speed added per tier.")]
    public float BallSpeedBonusPerTier = 0.25f;
    [Min(0f), Tooltip("Fraction of base shots per second added per tier.")]
    public float FireRateBonusPerTier = 0.25f;
    [Min(0)] public int ExtraBallsPerTier = 2;
    [Min(0f), Tooltip("Degrees added to the spread cone half-angle per tier.")]
    public float SpreadAnglePerTier = 3f;

    [Header("View")]
    [Min(0f)] public float PointerSensitivity = 0.15f;
    [Min(0f)] public float StickDegreesPerSecond = 120f;
    [Range(0f, 89f)] public float PitchLimit = 89f;
}
