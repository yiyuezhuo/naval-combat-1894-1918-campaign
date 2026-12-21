using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
    public sealed class BattleToolbarIcons
    {
        readonly VisualElement root;
        readonly Label hint=new Label { pickingMode=PickingMode.Ignore };
        VisualElement current;

        public BattleToolbarIcons(VisualElement root)
        {
            this.root=root;
            hint.AddToClassList("battle-icon-tooltip");
            hint.style.display=DisplayStyle.None;
            root.Add(hint);
        }

        public Image Attach(Button button,string icon,bool tooltipAbove=false,bool alignRight=false)
        {
            button.text="";
            button.AddToClassList("battle-icon-button");
            var image=new Image {vectorImage=Resources.Load<VectorImage>("Naval/HudIcons/"+icon), pickingMode=PickingMode.Ignore};
            image.AddToClassList("battle-icon");
            button.Add(image);
            AttachTooltip(button,tooltipAbove,alignRight);
            button.clicked+=()=>Hide(button);
            return image;
        }

        public void AttachTooltip(VisualElement target,bool above=false,bool alignRight=false)
        {
            target.RegisterCallback<PointerEnterEvent>(_=>Show(target,above,alignRight));
            target.RegisterCallback<PointerLeaveEvent>(_=>Hide(target));
            target.RegisterCallback<FocusInEvent>(_=>Show(target,above,alignRight));
            target.RegisterCallback<FocusOutEvent>(_=>Hide(target));
            target.RegisterCallback<PointerDownEvent>(_=>Hide(target));
            target.RegisterCallback<DetachFromPanelEvent>(_=>Hide(target));
        }

        public void UpdateTooltip(VisualElement target,string text)
        {
            target.tooltip=text;
            if(current==target)hint.text=text;
        }

        void Show(VisualElement button,bool above,bool alignRight)
        {
            current=button;
            hint.text=button.tooltip;
            var pos=root.WorldToLocal(new Vector2(button.worldBound.xMin,button.worldBound.yMax));
            hint.style.left=alignRight?StyleKeyword.Auto:new StyleLength(pos.x);
            hint.style.right=alignRight?new StyleLength(root.layout.width-root.WorldToLocal(button.worldBound.max).x):StyleKeyword.Auto;
            hint.style.top=above?StyleKeyword.Auto:new StyleLength(pos.y+3);
            hint.style.bottom=above?new StyleLength(root.layout.height-root.WorldToLocal(button.worldBound.min).y+3):StyleKeyword.Auto;
            hint.style.display=DisplayStyle.Flex;hint.BringToFront();
        }

        void Hide(VisualElement button)
        {
            if(current!=button)return;
            current=null;hint.style.display=DisplayStyle.None;
        }
    }
}
