using CoreUtils;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    Button deckButton,bridgeRunButton;
    VisualElement deckPad;
    Vector2 deckTouchInput;

    string DeckActionLabel(bool mainBridge) =>
        U(World.OnDeck && World.OnMainBridge==mainBridge ? "Ui.Deck.Return" :
            mainBridge ? "Ui.Deck.MainBridge" : "Ui.Deck.Walk");

    void LocalizeDeckActions()
    {
        deckButton.text=DeckActionLabel(false);
        bridgeRunButton.text=DeckActionLabel(true);
    }

    void OpenDeckWalk(bool mainBridge)
    {
        var ship=EntityManager.Instance.Get<ShipLog>(World.BridgeObserverId);
        if (World.OnDeck)
        {
            if (World.OnMainBridge==mainBridge) World.EndDeckWalk();
            else
            {
                World.SwitchWalkDeck(ship,mainBridge);
                LocalizeDeckActions();
            }
            return;
        }
        var body=new VisualElement();
        PushDialog(DeckActionLabel(mainBridge),body);
        if (!World.CanWalkDeck(ship)) { body.Add(Text(U("Ui.Deck.Unavailable"))); return; }
        var people=LeadersAboard(ship).Where(p=>!string.IsNullOrWhiteSpace(p.umaAppearance))
            .OrderByDescending(p=>p.objectId==previewLeaderId).ToList();
        if (people.Count==0) { body.Add(Text(U("Ui.Deck.NoOfficer"))); return; }
        foreach (var person in people)
            ActionButton(body,person.name.GetMergedName(),()=>
            {
                CloseDialog();
                var party=people.OrderByDescending(p=>p.objectId==person.objectId).ToList();
                World.BeginDeckWalk(ship,party,mainBridge);
                World.DeckWalkEnded+=DeckWalkClosed;
                LocalizeDeckActions();
                AddDeckPad();
            });
    }

    void DeckWalkClosed(bool failed)
    {
        World.DeckWalkEnded-=DeckWalkClosed;
        deckPad?.RemoveFromHierarchy();
        deckPad=null;
        deckTouchInput=Vector2.zero;
        LocalizeDeckActions();
        if (failed) OpenCommandError(U("Ui.Deck.AppearanceError"));
    }

    void AddDeckPad()
    {
        deckPad=new VisualElement {name="deckPad"};
        deckPad.AddToClassList("hud-overlay");
        Q<VisualElement>("viewport").Add(deckPad);
        foreach (var (label,direction) in new[]{("◀",Vector2.left),("▲",Vector2.up),("▼",Vector2.down),("▶",Vector2.right)})
        {
            var key=new Button{text=label};
            deckPad.Add(key);
            key.RegisterCallback<PointerDownEvent>(e=>
            {
                deckTouchInput=direction;
                key.CapturePointer(e.pointerId);
                e.StopPropagation();
            },TrickleDown.TrickleDown);
            key.RegisterCallback<PointerUpEvent>(e=>{deckTouchInput=Vector2.zero;key.ReleasePointer(e.pointerId);});
            key.RegisterCallback<PointerCaptureOutEvent>(_=>{if(deckTouchInput==direction)deckTouchInput=Vector2.zero;});
        }
    }

    void ReadDeckInput(bool enabled, Keyboard keys)
    {
        var move=deckTouchInput;
        if (keys!=null)
        {
            if(keys.wKey.isPressed) move.y++;
            if(keys.sKey.isPressed) move.y--;
            if(keys.aKey.isPressed) move.x--;
            if(keys.dKey.isPressed) move.x++;
        }
        World.DeckInput=enabled && UnityEngine.Application.isFocused ? Vector2.ClampMagnitude(move,1) : Vector2.zero;
    }
}
