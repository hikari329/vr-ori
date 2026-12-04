using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class FlyingCylinder : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;
    private const float GoldenAngle = 137.50776f;

    private sealed class Flight
    {
        public GameObject Cylinder;
        public (int Shell, int Slot) Placement;
        public Vector3 ApproachDirection;
        public Vector3 OrbitAxis;
        public float OrbitRadius;
        public float StartDistance;
        public float ApproachDuration;
        public double LaunchTime;
        public bool IsOrbiting;
    }

    private readonly List<Flight> flights = new();
    private readonly SortedSet<(int Shell, int Slot)> vacantSlots = new();
    private Vector3 center;
    private Vector3 initialDirection;
    private double nextLaunchTime;
    private double firstLaunchTime;
    private int nextShell = 1;
    private int nextSlot;

    private double SpawnInterval => Mathf.Max(0.01f, settings.SpawnInterval);

    private Mesh standardCylinderMesh;

    public bool IsCylinder(Collider target)
    {
        if (standardCylinderMesh != null &&
            target.TryGetComponent(out MeshFilter meshFilter) &&
            meshFilter.sharedMesh == standardCylinderMesh)
            return true;

        foreach (Flight flight in flights)
        {
            if (flight.Cylinder == target.gameObject)
                return true;
        }

        return false;
    }

    public bool Protects(Collider target)
    {
        foreach (Flight flight in flights)
        {
            if (flight.Cylinder == target.gameObject)
                return flight.IsOrbiting;
        }

        return false;
    }

    private void Start()
    {
        center = transform.position;
        initialDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (initialDirection == Vector3.zero)
            initialDirection = Vector3.forward;

        firstLaunchTime = Time.timeAsDouble;
        LaunchCylinder(firstLaunchTime);
        nextLaunchTime = firstLaunchTime + SpawnInterval;
    }

    private void LaunchCylinder(double launchTime)
    {
        (int shell, int slot) = ReserveSlot();
        float azimuth = Mathf.Repeat((shell - 1) * GoldenAngle, 360f);
        Vector3 shellDirection = Quaternion.AngleAxis(azimuth, Vector3.up) * initialDirection;
        float inclination = shell == 1 ? 0f : settings.InclinedOrbitDegrees;
        Vector3 axis = Quaternion.AngleAxis(inclination, shellDirection) * Vector3.up;
        float slotAngle = slot * (360f / ShellCapacity(shell));
        // Account for the orbit advanced by earlier cylinders while this slot was empty.
        float launchPhase = (float)(((launchTime - firstLaunchTime) * settings.OrbitDegreesPerSecond) % 360.0);
        Vector3 direction = Quaternion.AngleAxis(slotAngle + launchPhase, axis) * shellDirection;
        float orbitRadius = shell * settings.ShellSpacing;
        float startDistance = settings.SpawnOnOrbit
            ? orbitRadius
            : Mathf.Max(settings.MinimumStartDistance, orbitRadius + settings.ShellSpacing);

        GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cylinder.name = "Flying Cylinder";
        cylinder.transform.localScale = Vector3.one * 0.5f;
        standardCylinderMesh = PrimitiveVisual.Attach(cylinder, settings.CylinderVisualPrefab);
        cylinder.GetComponent<CapsuleCollider>().isTrigger = true;
        cylinder.transform.position = center + direction * startDistance;
        flights.Add(new Flight
        {
            Cylinder = cylinder,
            Placement = (shell, slot),
            ApproachDirection = direction,
            OrbitAxis = axis,
            OrbitRadius = orbitRadius,
            StartDistance = startDistance,
            ApproachDuration = (startDistance - orbitRadius) / settings.ApproachSpeed,
            LaunchTime = launchTime,
            IsOrbiting = settings.SpawnOnOrbit
        });
    }

    private static int ShellCapacity(int shell) => 2 * shell * shell;

    private (int Shell, int Slot) ReserveSlot()
    {
        if (vacantSlots.Count > 0)
        {
            var vacant = vacantSlots.Min;
            vacantSlots.Remove(vacant);
            return vacant;
        }

        var placement = (nextShell, nextSlot);
        nextSlot++;
        if (nextSlot == ShellCapacity(nextShell))
        {
            nextShell++;
            nextSlot = 0;
        }

        return placement;
    }

    private void Update()
    {
        double now = Time.timeAsDouble;
        for (int i = flights.Count - 1; i >= 0; i--)
        {
            Flight flight = flights[i];
            if (flight.Cylinder == null)
            {
                vacantSlots.Add(flight.Placement);
                flights.RemoveAt(i);
                continue;
            }

            float elapsed = (float)(now - flight.LaunchTime);
            float approachDuration = flight.ApproachDuration;
            flight.IsOrbiting = elapsed >= approachDuration;
            Vector3 offset;
            if (flight.IsOrbiting)
            {
                float angle = Mathf.Repeat((elapsed - approachDuration) * settings.OrbitDegreesPerSecond, 360f);
                offset = Quaternion.AngleAxis(angle, flight.OrbitAxis) * flight.ApproachDirection * flight.OrbitRadius;
            }
            else
            {
                float distance = flight.StartDistance - settings.ApproachSpeed * elapsed;
                offset = flight.ApproachDirection * distance;
            }

            flight.Cylinder.transform.position = center + offset;
        }

        while (now >= nextLaunchTime)
        {
            LaunchCylinder(nextLaunchTime);
            nextLaunchTime += SpawnInterval;
        }
    }

    private void OnDestroy()
    {
        foreach (Flight flight in flights)
        {
            if (flight.Cylinder != null)
                Destroy(flight.Cylinder);
        }
    }
}
