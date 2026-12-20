using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
    public sealed class SceneLoadingView : VisualElement
    {
        readonly Label heading=new();
        public ProgressBar Progress {get;}=new();
        public Button Return {get;}=new();
        public SceneLoadingView()
        {
            name="scene-loading";focusable=true;
            RegisterCallback<NavigationMoveEvent>(evt=>{if(Return.style.display.value==DisplayStyle.None)evt.StopPropagation();});
            style.position=Position.Absolute;style.left=style.right=style.top=style.bottom=0;
            style.alignItems=Align.Center;style.justifyContent=Justify.Center;
            style.backgroundColor=new Color(.10f,.18f,.20f);style.color=Color.white;
            heading.style.fontSize=24;heading.style.marginBottom=12;Add(heading);
            Progress.style.width=340;Progress.style.maxWidth=Length.Percent(85);Add(Progress);
            Return.style.display=DisplayStyle.None;Add(Return);style.display=DisplayStyle.None;
        }
        public void Open(string title,string phase)
        {
            heading.text=title;Progress.highValue=1;Progress.value=0;Progress.title=phase;
            Return.style.display=DisplayStyle.None;style.display=DisplayStyle.Flex;BringToFront();Focus();
        }
        public void Fail(string reason,string back)
        {
            Progress.title=reason;Return.text=back;Return.style.display=DisplayStyle.Flex;Return.Focus();
        }
        public void Close()=>style.display=DisplayStyle.None;
    }
}
