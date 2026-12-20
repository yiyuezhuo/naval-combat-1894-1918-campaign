using System;
using System.Linq;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        Action cancelConfirmation;

        VisualElement OpenDialog(string id, string caption)
        {
            editorDialog = new VisualElement { name = id };
            editorDialog.AddToClassList("appearance-shade");
            root.Add(editorDialog);
            root.Q("editor").SetEnabled(false);
            var box = new VisualElement();
            box.AddToClassList("appearance-dialog");
            editorDialog.Add(box);
            var title = new Label(caption);
            title.AddToClassList("dialog-title");
            box.Add(title);
            return box;
        }

        void OpenAppearanceList(bool saving)
        {
            if (editorDialog != null) return;
            var catalog = library.Read();
            var entries = catalog.entries.OrderBy(e => e.name, StringComparer.OrdinalIgnoreCase).ToList();
            var box = OpenDialog("appearanceDialog", T(saving ? "SaveTitle" : "LoadTitle"));
            var list = new ScrollView { name = "savedAppearances" };
            box.Add(list);
            var error = new Label { name = "saveError" };
            var actions = new VisualElement();
            actions.AddToClassList("row");
            Button selectedRow = null;
            AppearanceLibrary.Entry selected = null;

            Button ActionButton(VisualElement parent, string text, Action action)
            {
                var button = new Button(() =>
                {
                    try { action(); }
                    catch (Exception ex) { error.text = ex.Message; }
                }) { text = text };
                parent.Add(button);
                return button;
            }
            TextField nameField = null;
            if (saving)
            {
                nameField = new TextField(T("Name")) { maxLength = 100, name = "appearanceName" };
                box.Add(nameField);
            }
            void Save(string name, bool overwrite)
            {
                library.Save(name, Export(), overwrite, request == null);
                CloseDialog();
                SetStatus("Saved", name);
            }
            void Confirm(string verb, string name, Action accept)
            {
                var confirm = new VisualElement { name = "appearanceConfirmation" };
                confirm.AddToClassList("appearance-dialog");
                confirm.Add(new Label(T("Confirm" + verb, name)));
                var buttons = new VisualElement();
                buttons.AddToClassList("row");
                confirm.Add(buttons);
                editorDialog.Add(confirm);
                box.style.display = DisplayStyle.None;
                void Back()
                {
                    confirm.RemoveFromHierarchy();
                    box.style.display = DisplayStyle.Flex;
                    cancelConfirmation = null;
                    if (saving) nameField.Focus();
                    else selectedRow?.Focus();
                }
                cancelConfirmation = Back;
                var cancel = ActionButton(buttons, T("Cancel"), Back);
                ActionButton(buttons, T(verb), () => { Back(); accept(); });
                cancel.Focus();
            }
            var use = ActionButton(actions, T(saving ? "Save" : "Load"), () =>
            {
                if (saving)
                {
                    string name = nameField.value.Trim();
                    var existing = library.Read().Find(name);
                    if (existing == null) Save(name, false);
                    else Confirm("Overwrite", existing.name, () => Save(existing.name, true));
                }
                else
                {
                    LoadDefinition(Parse(selected.appearance));
                    CloseDialog();
                }
            });
            var delete = ActionButton(actions, T("Delete"), () =>
            {
                var target = selected;
                Confirm("Delete", target.name, () =>
                {
                    library.Delete(target);
                    CloseDialog();
                    OpenAppearanceList(saving);
                    SetStatus("Deleted", target.name);
                });
            });
            void UpdateAction()
            {
                use.SetEnabled(saving ? !string.IsNullOrWhiteSpace(nameField.value) : selected != null);
                delete.style.display = selected == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (entries.Count == 0) list.Add(new Label(T("NoSaves")));
            foreach (var entry in entries)
            {
                var row = new Button { text = entry.name };
                row.AddToClassList("appearance-entry");
                void Select()
                {
                    selectedRow?.RemoveFromClassList("selected");
                    selected = entry;
                    selectedRow = row;
                    row.AddToClassList("selected");
                    if (saving) nameField.SetValueWithoutNotify(entry.name);
                    UpdateAction();
                    error.text = "";
                }
                row.clicked += Select;
                list.Add(row);
            }
            if (saving)
            {
                nameField.RegisterValueChangedCallback(_ =>
                {
                    selectedRow?.RemoveFromClassList("selected");
                    selectedRow = null;
                    selected = null;
                    error.text = "";
                    UpdateAction();
                });
            }
            UpdateAction();
            box.Add(actions);
            box.Add(error);
            var cancel = ActionButton(actions, T("Cancel"), CloseDialog);
            if (saving) nameField.Focus();
            else (list.Q<Button>() ?? cancel).Focus();
        }

        void CloseDialog()
        {
            editorDialog.RemoveFromHierarchy();
            editorDialog = null;
            root.Q("editor").SetEnabled(true);
        }
    }
}
