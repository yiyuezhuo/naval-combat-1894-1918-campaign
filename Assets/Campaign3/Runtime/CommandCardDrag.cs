using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        List<int> deckOrder;
        Button draggedCard;
        VisualElement cardSlot;
        int cardPointer = -1, cardStart;
        Vector2 cardPress, cardPointerPosition;
        float cardGrabX, cardStep;

        // A button captures the initial press. The strip takes over only during a drag.
        void EnableCardDrag(VisualElement receiver)
        {
            if (receiver is Button button)
                button.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (cardPointer >= 0 || e.button != 0 || Blocked || modal != null) return;
                    draggedCard = button;
                    cardPointer = e.pointerId;
                    cardPress = e.position;
                    cardGrabX = cardPress.x - button.worldBound.xMin;
                }, TrickleDown.TrickleDown);

            receiver.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (cardPointer != e.pointerId) return;
                if ((e.pressedButtons & 1) == 0)
                {
                    EndCardDrag(false);
                    return;
                }
                cardPointerPosition = e.position;
                if (cardSlot == null)
                {
                    // Keep the button's normal click handling until a deliberate horizontal drag.
                    if (Mathf.Abs(cardPointerPosition.x - cardPress.x) < 6) return;
                    cardStart = deck.contentContainer.IndexOf(draggedCard);
                    if (cardStart < 0) { EndCardDrag(false); return; }
                    var style = draggedCard.resolvedStyle;
                    cardStep = style.width + style.marginLeft + style.marginRight;
                    strip.CapturePointer(cardPointer);
                    cardSlot = new VisualElement { pickingMode = PickingMode.Ignore };
                    cardSlot.AddToClassList("fleet-card");
                    cardSlot.AddToClassList("card-slot");
                    deck.Insert(cardStart, cardSlot);
                    strip.Add(draggedCard);
                    draggedCard.AddToClassList("card-drag");
                }
                PreviewCardDrop();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            receiver.RegisterCallback<PointerUpEvent>(e =>
            {
                if (cardPointer != e.pointerId || e.button != 0) return;
                if (cardSlot != null)
                {
                    cardPointerPosition = e.position;
                    PreviewCardDrop();
                    e.StopPropagation();
                }
                EndCardDrag(true);
            }, TrickleDown.TrickleDown);
            receiver.RegisterCallback<PointerCancelEvent>(e =>
            {
                if (cardPointer == e.pointerId) EndCardDrag(false);
            }, TrickleDown.TrickleDown);
            receiver.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (cardPointer == e.pointerId && e.target == (cardSlot == null ? draggedCard : strip))
                    EndCardDrag(false);
            });
        }

        void PreviewCardDrop()
        {
            var viewport = deck.contentViewport.worldBound;
            float x = Mathf.Clamp(cardPointerPosition.x - cardGrabX, viewport.xMin, viewport.xMax - draggedCard.layout.width);
            var local = strip.WorldToLocal(new Vector2(x, viewport.yMin));
            draggedCard.style.left = local.x;
            draggedCard.style.top = local.y - 5;
            var row = deck.contentContainer;
            int index = Mathf.Clamp(Mathf.RoundToInt((x - row.worldBound.xMin) / cardStep), 0, row.childCount - 1);
            int previous = row.IndexOf(cardSlot);
            if (index < previous) cardSlot.PlaceBehind(row[index]);
            else if (index > previous) cardSlot.PlaceInFront(row[index]);
        }

        void ScrollCardDrag()
        {
            var viewport = deck.contentViewport.worldBound;
            float x = cardPointerPosition.x;
            float direction = Mathf.Clamp01((x - viewport.xMax + 30) / 30) - Mathf.Clamp01((viewport.xMin + 30 - x) / 30);
            if (direction == 0 || deck.horizontalScroller.highValue <= 0) return;
            deck.horizontalScroller.value += direction * 480 * Time.unscaledDeltaTime;
            PreviewCardDrop();
        }

        void EndCardDrag(bool drop)
        {
            if (cardPointer < 0) return;
            int pointer = cardPointer;
            cardPointer = -1;
            if (strip.HasPointerCapture(pointer)) strip.ReleasePointer(pointer);
            if (cardSlot != null)
            {
                int index = drop ? deck.contentContainer.IndexOf(cardSlot) : cardStart;
                cardSlot.RemoveFromHierarchy();
                cardSlot = null;
                draggedCard.RemoveFromClassList("card-drag");
                draggedCard.style.left = draggedCard.style.top = StyleKeyword.Null;
                deck.Insert(index, draggedCard);
                if (index != cardStart)
                {
                    int id = deckOrder[cardStart];
                    deckOrder.RemoveAt(cardStart);
                    deckOrder.Insert(index, id);
                    world.CommandCardOrder = deckOrder;
                }
            }
            draggedCard = null;
        }
    }
}
