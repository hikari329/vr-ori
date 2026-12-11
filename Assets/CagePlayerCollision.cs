using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

internal sealed class CagePlayerCollision
{
    private const float HalfWidth = 0.3f;
    private const float HalfHeight = 0.8f;
    private const float Clearance = 0.001f;
    private const float EscapeStep = 0.15f;
    private const float CrushDelay = 0.4f;

    private readonly RabbitField rabbitField;
    private readonly Vector3 cageCenter;
    private readonly float cageLimit;
    private readonly GameObject hitbox;
    private readonly BoxCollider body;
    private readonly List<(Bounds Bounds, bool FromStack)> contacts = new();
    private Collider[] nearby = new Collider[32];
    private float trappedTime;

    public CagePlayerCollision(RabbitField rabbitField, Vector3 eyePosition, float halfSize)
    {
        this.rabbitField = rabbitField;
        cageCenter = eyePosition;
        cageLimit = halfSize - HalfWidth;
        hitbox = new GameObject("Player Hitbox");
        body = hitbox.AddComponent<BoxCollider>();
        body.isTrigger = true;
        body.center = Vector3.down * 0.2f;
        body.size = new Vector3(HalfWidth * 2f, HalfHeight * 2f, HalfWidth * 2f);
        body.transform.position = eyePosition;
    }

    public Vector3 Move(Vector3 position, Vector3 movement, Vector3 forward, float deltaTime)
    {
        CollectContacts(position, movement.magnitude);
        for (int i = 0; i < 4; i++)
        {
            float pressure = MeasurePressure(position, out Vector3 push, out _);
            if (pressure <= Clearance)
                break;

            Vector3 pushed = ClampToCage(position + Vector3.ClampMagnitude(push, EscapeStep));
            if (MeasurePressure(pushed, out _, out _) >= pressure - Clearance)
                break;

            position = pushed;
        }

        // Short steps and separate axes keep movement from crossing rabbits or sticking to their sides.
        int steps = Mathf.Max(1, Mathf.CeilToInt(movement.magnitude / EscapeStep));
        Vector3 step = movement / steps;
        for (int i = 0; i < steps; i++)
        {
            position = TryMove(position, new Vector3(step.x, 0f, 0f));
            position = TryMove(position, new Vector3(0f, 0f, step.z));
        }

        float remainingPressure = MeasurePressure(position, out _, out bool stackContact);
        trappedTime = stackContact && remainingPressure > Clearance &&
            IsBlockedOnThreeSides(position, remainingPressure, forward)
            ? trappedTime + deltaTime
            : 0f;
        if (trappedTime >= CrushDelay)
            rabbitField.EndGameByCrushing();

        body.transform.position = position;
        return position;
    }

    private void CollectContacts(Vector3 position, float travel)
    {
        contacts.Clear();
        float reach = HalfWidth + travel + 8f * EscapeStep;
        Vector3 extents = new Vector3(reach, HalfHeight, reach);
        Physics.SyncTransforms();
        int count = Physics.OverlapBoxNonAlloc(position + body.center, extents, nearby,
            Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        while (count == nearby.Length)
        {
            Array.Resize(ref nearby, nearby.Length * 2);
            count = Physics.OverlapBoxNonAlloc(position + body.center, extents, nearby,
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        }

        for (int i = 0; i < count; i++)
        {
            if (rabbitField.IsTarget(nearby[i]))
                contacts.Add((nearby[i].bounds, rabbitField.TookOffFromStack(nearby[i])));
            nearby[i] = null;
        }
    }

    private Vector3 TryMove(Vector3 position, Vector3 step)
    {
        Vector3 next = ClampToCage(position + step);
        return MeasurePressure(next, out _, out _) <= MeasurePressure(position, out _, out _) + Clearance
            ? next
            : position;
    }

    private bool IsBlockedOnThreeSides(Vector3 position, float pressure, Vector3 forward)
    {
        int blocked = 0;
        Vector3 direction = forward;
        for (int side = 0; side < 4; side++)
        {
            if (!CanEscape(position, pressure, direction) && ++blocked == 3)
                return true;

            direction = Vector3.Cross(Vector3.up, direction);
        }

        return false;
    }

    private bool CanEscape(Vector3 position, float pressure, Vector3 direction)
    {
        Vector3 step = direction * EscapeStep;
        // A level first step can still lead around the side of a rabbit.
        for (int i = 0; i < 4; i++)
        {
            position = ClampToCage(position + step);
            float nextPressure = MeasurePressure(position, out _, out _);
            if (nextPressure > pressure + Clearance)
                return false;
            if (nextPressure < pressure - Clearance)
                return true;
        }

        return false;
    }

    private float MeasurePressure(Vector3 position, out Vector3 push, out bool stackContact)
    {
        float total = 0f;
        float strongest = 0f;
        push = Vector3.zero;
        stackContact = false;
        Vector3 center = position + body.center;
        foreach (var (rabbit, fromStack) in contacts)
        {
            Vector3 difference = center - rabbit.center;
            if (Mathf.Abs(difference.y) >= HalfHeight + rabbit.extents.y)
                continue;

            float overlapX = HalfWidth + rabbit.extents.x - Mathf.Abs(difference.x);
            float overlapZ = HalfWidth + rabbit.extents.z - Mathf.Abs(difference.z);
            float overlap = Mathf.Min(overlapX, overlapZ);
            if (overlap <= 0f)
                continue;

            stackContact |= fromStack;
            total += overlap * overlap;
            if (overlap > strongest)
            {
                strongest = overlap;
                push = overlapX < overlapZ
                    ? Vector3.right * (Mathf.Sign(difference.x) * (overlap + Clearance))
                    : Vector3.forward * (Mathf.Sign(difference.z) * (overlap + Clearance));
            }
        }

        return total;
    }

    private Vector3 ClampToCage(Vector3 position)
    {
        position.x = Mathf.Clamp(position.x, cageCenter.x - cageLimit, cageCenter.x + cageLimit);
        position.z = Mathf.Clamp(position.z, cageCenter.z - cageLimit, cageCenter.z + cageLimit);
        return position;
    }

    public void Destroy()
    {
        if (hitbox != null)
            Object.Destroy(hitbox);
    }
}
