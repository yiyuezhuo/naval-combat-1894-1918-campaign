using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
    public static class GameUiTheme
    {
        // Unity mounts open dropdowns outside the document, so style them and their
        // scrollbars on the panel. Older scenes reuse the same PanelSettings.
        public static void AttachDropdowns(VisualElement root)
        {
            var sheet = Resources.Load<StyleSheet>("SharedUI/Dropdown");
            if (root.panel != null)
                root.panel.visualTree.styleSheets.Add(sheet);
            root.RegisterCallback<AttachToPanelEvent>(e => e.destinationPanel.visualTree.styleSheets.Add(sheet));
            root.RegisterCallback<DetachFromPanelEvent>(e => e.originPanel.visualTree.styleSheets.Remove(sheet));
        }
    }
}
