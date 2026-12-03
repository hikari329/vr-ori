using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class HoldFireButton : Button
{
    private int? heldPointer;

    public bool IsHeld => heldPointer.HasValue;
    public event Action Pressed;

    public override void OnPointerDown(PointerEventData eventData)
    {
        base.OnPointerDown(eventData);
        if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable() || IsHeld)
            return;

        heldPointer = eventData.pointerId;
        Pressed?.Invoke();
    }

    public override void OnPointerUp(PointerEventData eventData)
    {
        base.OnPointerUp(eventData);
        if (eventData.button == PointerEventData.InputButton.Left && heldPointer == eventData.pointerId)
            CancelHold();
    }

    // Pointer presses fire on touch-down. Button's submit path still supports keyboard navigation.
    public override void OnPointerClick(PointerEventData eventData) { }

    public void CancelHold() => heldPointer = null;

    protected override void OnDisable()
    {
        CancelHold();
        base.OnDisable();
    }
}
