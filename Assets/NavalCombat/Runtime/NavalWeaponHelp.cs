using CoreUtils;
using NavalCombat.Avalonia.ViewModels;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

internal sealed partial record ShipClassHelp(string Title, VisualElement Body)
{
    static string L(string key, params object[] args) => NavalText.Instance.Text("Ui.Shell." + key, args);

    public static ShipClassHelp Weapon(DossierFactHelp fact)
    {
        string Help(string key, params object[] args) => L(fact.Topic + "Help." + key, args);
        var title = Help("Title");
        if (!string.IsNullOrEmpty(fact.ReferenceCode)) title += " · " + fact.ReferenceCode;

        // ShipClassEditor examples share pipe-delimited rows across locales. Only linked cells need Markdown.
        var fireControl = fact.Components != null;
        var data = fireControl ? Help("Rows") : Help("Rows",
            NavalText.Instance.GetEnum(Country.Japan), NavalText.Instance.GetEnum(Country.Germany),
            NavalText.Instance.GetEnum(Country.Italy), NavalText.Instance.GetEnum(Country.Britain),
            NavalText.Instance.GetEnum(Country.Chile));
        static string[] Cells(string line) => line.Split('|').Select(cell => cell.Trim()).ToArray();
        var rows = data.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Cells).ToList();
        var selected = rows.FindIndex(row => row[0] == fact.ReferenceCode);
        var titles = Cells(Help("Header"));
        if (!fireControl)
        {
            var table = ReferenceTable("torpedoReference", rows, titles, [14, 18, 28, 9, 17, 14], 56, selected, 1, 2);
            return new(title, table);
        }

        var tabs = new TabView();
        tabs.AddToClassList("ship-help-grow");
        var components = new Tab(Help("Components"));
        var page = new ScrollView(ScrollViewMode.Vertical);
        page.AddToClassList("ship-help-grow");
        page.AddToClassList("weapon-reference");
        page.Add(new MarkdownRenderer { selectable = true, value = Help("Introduction") + "\n\n" + Help("Examples", fact.Components) });
        components.Add(page);
        tabs.Add(components);
        var codes = new Tab(Help("Codes"));
        var legend = new Label(Help("Legend"));
        if (fact.ReferenceCode == "2R2") legend.text += "\n" + Help("Tegetthoff");
        legend.AddToClassList("ship-help-legend");
        codes.Add(legend);
        codes.Add(ReferenceTable("fireControlReference", rows, titles, [16, 33, 19, 32], 42, selected, 1));
        tabs.Add(codes);
        return new(title, tabs);
    }

    static MultiColumnListView ReferenceTable(string name, List<string[]> rows, string[] titles, float[] widths,
        int height, int selected, params int[] markdownColumns)
    {
        var table = new MultiColumnListView { name = name + "Table", fixedItemHeight = height };
        table.AddToClassList("ship-help-grow");
        table.AddToClassList("dossier-reference-table");
        for (int i = 0; i < titles.Length; i++)
        {
            int column = i;
            bool markdown = markdownColumns.Contains(column);
            table.columns.Add(new Column
            {
                name = name + i, title = titles[i],
                width = Length.Percent(widths[i]), minWidth = widths[i] * 10,
                makeCell = () => markdown ? new MarkdownRenderer { selectable = true } : new Label(),
                bindCell = (cell, index) =>
                {
                    var value = rows[index][column];
                    if (cell is MarkdownRenderer renderer) renderer.value = value;
                    else if (cell is Label label) label.text = label.tooltip = value;
                }
            });
        }
        table.itemsSource = rows;
        if (selected >= 0)
        {
            table.SetSelectionWithoutNotify(new[] { selected });
            // The code table starts on a hidden tab. Wait until it has a viewport before scrolling.
            var viewport = table.Q<ScrollView>().contentViewport;
            void Reveal(GeometryChangedEvent evt)
            {
                if (evt.newRect.height <= 0) return;
                viewport.UnregisterCallback<GeometryChangedEvent>(Reveal);
                table.schedule.Execute(() => table.ScrollToItem(selected));
            }
            viewport.RegisterCallback<GeometryChangedEvent>(Reveal);
        }
        return table;
    }
}
