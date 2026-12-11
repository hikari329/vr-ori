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
    private const int EscapeSearchRadius = 12;
    private const int EscapeSearchWidth = EscapeSearchRadius * 2 + 1;
    private const float OverheadPushSpeed = 4f;
    private const float CrushDelay = 0.4f;
    private const float PressureRecoveryDelay = 0.2f;

    private readonly RabbitField rabbitField;
    private readonly Vector3 cageCenter;
    private readonly float cageLimit;
    private readonly GameObject hitbox;
    private readonly BoxCollider body;
    private readonly List<(Collider Collider, Bounds Bounds, bool FromStack)> contacts = new();
    private readonly bool[,] escapeVisited = new bool[EscapeSearchWidth, EscapeSearchWidth];
    private readonly Queue<Vector2Int> escapeFrontier = new();
    private Collider[] nearby = new Collider[32];
    private float trappedTime;
    private float timeWithoutPressure;
    private bool pushGraceUsed;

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
            var pressure = MeasurePressure(position);
            if (pressure.Amount <= Clearance)
                break;

            if (pressure.OverheadContact)
            {
                position = SlideFromOverhead(position, pressure.Amount, pressure.Push.normalized, deltaTime);
                break;
            }

            Vector3 pushed = ClampToCage(position + Vector3.ClampMagnitude(pressure.Push, EscapeStep));
            if (MeasurePressure(pushed).Amount >= pressure.Amount - Clearance)
                break;

            position = pushed;
        }

        // Try the intended motion first, then slide along an axis if it is blocked.
        int steps = Mathf.Max(1, Mathf.CeilToInt(movement.magnitude / EscapeStep));
        Vector3 step = movement / steps;
        for (int i = 0; i < steps; i++)
        {
            Vector3 next = TryMove(position, step);
            if (next != position)
            {
                position = next;
                continue;
            }

            position = TryMove(position, new Vector3(step.x, 0f, 0f));
            position = TryMove(position, new Vector3(0f, 0f, step.z));
        }

        var remaining = MeasurePressure(position);
        if (remaining.Amount <= Clearance)
        {
            // A hopping rabbit can break contact for a single frame without opening space.
            timeWithoutPressure += deltaTime;
            if (timeWithoutPressure >= PressureRecoveryDelay)
            {
                trappedTime = 0f;
                pushGraceUsed = false;
            }
        }
        else
        {
            timeWithoutPressure = 0f;
            if (remaining.StackContact)
                trappedTime += deltaTime;

            if (remaining.StackContact && trappedTime >= CrushDelay)
            {
                if (HasEscapeRoute(position, remaining.Amount))
                {
                    trappedTime = 0f;
                    pushGraceUsed = false;
                }
                else if (!pushGraceUsed && TryPushForSpace(position, forward))
                {
                    pushGraceUsed = true;
                    trappedTime = 0f;
                }
                else
                {
                    rabbitField.EndGameByCrushing();
                }
            }
        }

        body.transform.position = position;
        return position;
    }

    private void CollectContacts(Vector3 position, float travel)
    {
        contacts.Clear();
        float reach = HalfWidth + travel + (EscapeSearchRadius + 4) * EscapeStep;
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
                contacts.Add((nearby[i], nearby[i].bounds, rabbitField.IsPartOfStack(nearby[i])));
            nearby[i] = null;
        }
    }

    private bool TryPushForSpace(Vector3 position, Vector3 forward)
    {
        Vector3 center = position + body.center;
        var reach = new Bounds(center, new Vector3(body.size.x + EscapeStep * 2f, body.size.y,
            body.size.z + EscapeStep * 2f));
        Collider bestRabbit = null;
        Vector3 bestDisplacement = Vector3.zero;
        float bestPressure = float.PositiveInfinity;
        for (int i = 0; i < contacts.Count; i++)
        {
            var contact = contacts[i];
            if (!reach.Intersects(contact.Bounds))
                continue;

            Vector3 direction = Vector3.ProjectOnPlane(contact.Bounds.center - center, Vector3.up);
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : forward;
            float width = contact.Bounds.size.x;
            for (int side = -2; side <= 4; side++)
            {
                Vector3 pushDirection = side switch
                {
                    3 => Vector3.up,
                    4 => Vector3.down,
                    _ => Quaternion.AngleAxis(45f * side, Vector3.up) * direction
                };
                if (side >= 3 && Vector3.Dot(contact.Bounds.center - center, pushDirection) < 0f)
                    continue;

                // A small gap still lets the rabbit give way, even if the player cannot fit through yet.
                for (int divisor = 1; divisor <= 64; divisor *= 2)
                {
                    Vector3 displacement = pushDirection * (width / divisor);
                    if (!rabbitField.CanPushRabbit(contact.Collider, displacement))
                        continue;

                    Bounds pushed = contact.Bounds;
                    pushed.center += displacement;
                    contacts[i] = (contact.Collider, pushed, contact.FromStack);
                    float pressure = MeasurePressure(position).Amount;
                    contacts[i] = contact;

                    if (pressure < bestPressure - Clearance ||
                        (Mathf.Abs(pressure - bestPressure) <= Clearance &&
                         displacement.sqrMagnitude > bestDisplacement.sqrMagnitude))
                    {
                        bestRabbit = contact.Collider;
                        bestDisplacement = displacement;
                        bestPressure = pressure;
                    }

                    break;
                }
            }
        }

        if (bestRabbit == null)
            return false;

        rabbitField.PushRabbit(bestRabbit, bestDisplacement);
        return true;
    }

    private Vector3 TryMove(Vector3 position, Vector3 step)
    {
        Vector3 next = ClampToCage(position + step);
        return CanTraverse(position, next, MeasurePressure(position).Amount + Clearance, out _)
            ? next
            : position;
    }

    private bool CanTraverse(Vector3 from, Vector3 to, float pressureLimit, out float destinationPressure)
    {
        destinationPressure = MeasurePressure(to).Amount;
        return destinationPressure <= pressureLimit &&
            MeasurePressure(Vector3.Lerp(from, to, 0.5f)).Amount <= pressureLimit;
    }

    private bool HasEscapeRoute(Vector3 origin, float startingPressure)
    {
        Array.Clear(escapeVisited, 0, escapeVisited.Length);
        escapeFrontier.Clear();
        var start = new Vector2Int(EscapeSearchRadius, EscapeSearchRadius);
        escapeVisited[start.x, start.y] = true;
        escapeFrontier.Enqueue(start);

        Vector3 PositionAt(Vector2Int index) =>
            origin + new Vector3(index.x - start.x, 0f, index.y - start.y) * EscapeStep;

        while (escapeFrontier.Count > 0)
        {
            Vector2Int current = escapeFrontier.Dequeue();
            Vector3 from = PositionAt(current);
            float pressureLimit = Mathf.Min(startingPressure, MeasurePressure(from).Amount) + Clearance;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                var next = new Vector2Int(current.x + x, current.y + z);
                if (next.x < 0 || next.x >= EscapeSearchWidth || next.y < 0 || next.y >= EscapeSearchWidth ||
                    escapeVisited[next.x, next.y])
                    continue;

                Vector3 to = PositionAt(next);
                if (to != ClampToCage(to) || !CanTraverse(from, to, pressureLimit, out float pressure))
                    continue;

                if (pressure <= Clearance)
                    return true;

                escapeVisited[next.x, next.y] = true;
                escapeFrontier.Enqueue(next);
            }
        }

        return false;
    }

    private Vector3 SlideFromOverhead(Vector3 position, float pressure, Vector3 preferred, float deltaTime)
    {
        float distance = Mathf.Min(EscapeStep, OverheadPushSpeed * deltaTime);
        for (int side = 0; side < 8; side++)
        {
            Vector3 direction = Quaternion.AngleAxis(45f * side, Vector3.up) * preferred;
            if (CanEscape(position, pressure, direction))
                return TryMove(position, direction * distance);
        }

        return position;
    }

    private bool CanEscape(Vector3 position, float pressure, Vector3 direction)
    {
        Vector3 step = direction * EscapeStep;
        // A level first step can still lead around the side of a rabbit.
        for (int i = 0; i < 4; i++)
        {
            position = ClampToCage(position + step);
            float nextPressure = MeasurePressure(position).Amount;
            if (nextPressure > pressure + Clearance)
                return false;
            if (nextPressure < pressure - Clearance)
                return true;
        }

        return false;
    }

    private (float Amount, Vector3 Push, bool StackContact, bool OverheadContact) MeasurePressure(Vector3 position)
    {
        float total = 0f;
        float strongest = 0f;
        Vector3 push = Vector3.zero;
        bool stackContact = false;
        bool overheadContact = false;
        Vector3 center = position + body.center;
        foreach (var (_, rabbit, fromStack) in contacts)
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
            overheadContact |= rabbit.min.y >= center.y;
            total += overlap * overlap;
            if (overlap > strongest)
            {
                strongest = overlap;
                push = overlapX < overlapZ
                    ? Vector3.right * (Mathf.Sign(difference.x) * (overlap + Clearance))
                    : Vector3.forward * (Mathf.Sign(difference.z) * (overlap + Clearance));
            }
        }

        return (total, push, stackContact, overheadContact);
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
