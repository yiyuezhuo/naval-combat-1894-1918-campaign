using static Campaign3.CampaignText;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        // Indexed in the same order as Officer.Levels and Officer.Experience (Skill).
        static readonly string[] SkillNames = {
            "Naval tactics", "Naval operations", "Naval strategy",
            "Land tactics", "Land operations", "Land strategy", "Political"
        };
        static readonly string[] SkillGlyphs = {
            "naval-tactics", "naval-operations", "naval-strategy",
            "land-tactics", "land-operations", "land-strategy", "government"
        };
        readonly Dictionary<string, VectorImage> officerGlyphs = new();

        static string AbilityHint(Officer officer, int skill)
        {
            int level = officer.Levels[skill];
            return F($"{L(SkillNames[skill])} · {RankName(level)} ({level + 1}/5)\nExperience: {officer.Experience[skill]:0.#} XP");
        }

        Image Glyph(VisualElement parent, string name)
        {
            if (!officerGlyphs.TryGetValue(name, out var vector))
                officerGlyphs[name] = vector = Resources.Load<VectorImage>(
                    name == "government" ? "Naval/HudIcons/government" : "Campaign3/OfficerIcons/" + name);
            var icon = new Image { vectorImage = vector, pickingMode = PickingMode.Ignore };
            icon.AddToClassList("officer-glyph");
            parent.Add(icon);
            return icon;
        }

        void AbilityColumn(VisualElement parent, string glyph, string hint)
        {
            var cell = new VisualElement { tooltip = hint };
            cell.AddToClassList("ability-column");
            parent.Add(cell);
            Glyph(cell, glyph);
            icons.AttachTooltip(cell);
        }

        VisualElement OfficerMetric(VisualElement parent, string glyph, string value, string hint)
        {
            var metric = Row(parent);
            metric.AddToClassList("officer-metric");
            metric.tooltip = hint;
            Glyph(metric, glyph);
            Text(metric, value, "metric-value").pickingMode = PickingMode.Ignore;
            icons.AttachTooltip(metric);
            return metric;
        }

        // Foreground grille shared by photos and models. Leave the face and orbit controls clear.
        static void AddPrisonBars(VisualElement image, bool fullBody)
        {
            image.AddToClassList("captive-portrait");
            var grille = new VisualElement { name = "prisonBars", pickingMode = PickingMode.Ignore };
            grille.style.position = Position.Absolute;
            grille.style.left = grille.style.right = grille.style.top = grille.style.bottom = 0;
            image.Add(grille);
            grille.generateVisualContent += context =>
            {
                float width = grille.contentRect.width, height = grille.contentRect.height;
                if (width <= 0 || height <= 0) return;
                var pen = context.painter2D;
                float thickness = Mathf.Max(1.5f, width * (fullBody ? .025f : .048f));
                float rail = height * (fullBody ? .66f : .81f);
                Color iron = new Color32(35, 39, 44, 255);
                Color sheen = new Color32(114, 121, 124, 255);

                void Stroke(Vector2 start, Vector2 end, float size, Color color)
                {
                    pen.lineWidth = size;
                    pen.strokeColor = color;
                    pen.BeginPath();
                    pen.MoveTo(start);
                    pen.LineTo(end);
                    pen.Stroke();
                }
                void Bar(Vector2 start, Vector2 end, Vector2 normal, float size)
                {
                    Stroke(start, end, size * 1.6f, new Color(0, 0, 0, .24f));
                    Stroke(start, end, size, iron);
                    var edge = normal * (size * .26f);
                    Stroke(start - edge, end - edge, size * .22f, sheen);
                }
                var positions = fullBody ? new[] { .08f, .31f, .69f, .92f } : new[] { .16f, .84f };
                foreach (float fraction in positions)
                {
                    float x = width * fraction;
                    Bar(new Vector2(x, 0), new Vector2(x, height), Vector2.right, thickness);
                }
                Bar(new Vector2(0, rail), new Vector2(width, rail), Vector2.up, thickness * 1.6f);
                if (thickness < 3) return;
                foreach (float fraction in positions)
                {
                    pen.fillColor = sheen;
                    pen.BeginPath();
                    pen.Arc(new Vector2(width * fraction, rail), thickness * .28f, 0, 360);
                    pen.Fill();
                }
            };
        }

        void OfficerDetail(Officer o)
        {
            var panel = OpenDialog(o.Name, nested: true);
            panel.AddToClassList("officer-dossier");
            var columns = Row(panel);
            columns.AddToClassList("dossier-columns");
            var stage = new VisualElement();
            stage.AddToClassList("dossier-stage");
            columns.Add(stage);
            bool captive = o.Captor >= 0;
            var portrait = new NavalLeaderPortraitView(this, PortraitPreferences, null, null, topAlignedPhotos: true, captive: captive);
            var view = portrait.Root;
            stage.Add(view);
            view.RegisterCallback<DetachFromPanelEvent>(_ => portrait.Dispose());
            float yaw = 0, zoom = 1;
            portrait.SetInspectionView(yaw, zoom);
            portrait.SetLeader(o.Export(), Posting(o), false);
            var image = view.Q<Image>(className: "leader-image");
            if (captive) AddPrisonBars(image, true);
            if (!string.IsNullOrWhiteSpace(o.Appearance))
            {
                var hint = Text(image, L("Drag to rotate · Scroll to zoom"), "dossier-orbit-hint");
                hint.pickingMode = PickingMode.Ignore;
                view.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 0 || !image.ClassListContains("leader-model")) return;
                    view.CapturePointer(e.pointerId);
                    e.StopPropagation();
                });
                view.RegisterCallback<PointerMoveEvent>(e =>
                {
                    if (!view.HasPointerCapture(e.pointerId)) return;
                    yaw += e.deltaPosition.x * .5f;
                    portrait.SetInspectionView(yaw, zoom);
                });
                view.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (view.HasPointerCapture(e.pointerId)) view.ReleasePointer(e.pointerId);
                });
                view.RegisterCallback<WheelEvent>(e =>
                {
                    if (!image.ClassListContains("leader-model")) return;
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(e.delta.y * .055f), .5f, 1.8f);
                    portrait.SetInspectionView(yaw, zoom);
                    e.StopPropagation();
                });
            }
            var scroll = new ScrollView { name = "officerDetail" };
            scroll.AddToClassList("option-list");
            columns.Add(scroll);
            var header = Row(scroll);
            var info = new VisualElement();
            info.AddToClassList("candidate-info");
            header.Add(info);
            Text(info, world.Nations[o.Country].DisplayName, "option-name");
            Text(info, o.Captor >= 0 ? L("Prisoner of ") + world.Nations[o.Captor].DisplayName : Posting(o), "muted");
            var edit = Button(info, L("Edit appearance"), () =>
            {
                if (PortraitPreferences.PrefersPhoto) ChooseOfficerPhoto(o, portrait);
                else EditOfficerAppearance(o);
            });
            edit.name = "editOfficerAppearance";
            OfficerMetric(info, "seniority", o.Seniority.ToString("N1"), L("Seniority"));
            Text(scroll, L("Abilities and experience"), "section-title");
            for (int i = 0; i < SkillNames.Length; i++)
            {
                var row = Row(scroll);
                Glyph(row, SkillGlyphs[i]);
                int level = o.Levels[i];
                string experience = level < 4 ? F($"{o.Experience[i]:0.#} / {100 << level} XP") : F($"{o.Experience[i]:0.#} XP");
                Text(row, $"{L(SkillNames[i])} · {RankName(level)} · {experience}");
            }
            Text(scroll, L("Combat history"), "section-title");
            if (o.History.Count == 0)
                Text(scroll, L("No recorded engagements."), "muted");
            for (int i = o.History.Count - 1; i >= 0; i--)
                Text(scroll, o.History[i], "officer-action");
        }

        void ChooseOfficerPhoto(Officer officer, NavalLeaderPortraitView portrait)
        {
            string path;
            try { path = OfficerPhotoPicker.Open(); }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Toast(L("Could not open the file picker.") + " " + ex.Message);
                return;
            }
            if (!string.IsNullOrEmpty(path))
                StartCoroutine(ApplyOfficerPhoto(officer, portrait, path));
        }

        IEnumerator ApplyOfficerPhoto(Officer officer, NavalLeaderPortraitView portrait, string path)
        {
            var edit = modal.Q<Button>("editOfficerAppearance");
            edit.SetEnabled(false);
            var photo = new PictureReference { path = path, isBuiltin = false };
            var entry = portraits.Get(photo, reload: true);
            while (!entry.Finished) yield return null;
            if (portrait.Root.panel == null) yield break;
            edit.SetEnabled(true);
            if (entry.Texture == null)
            {
                Toast(L("Could not read the portrait. Choose a PNG or JPEG image."));
                yield break;
            }

            var original = officer.Portrait;
            officer.Portrait = photo;
            try { world.Save(); }
            catch (Exception ex)
            {
                officer.Portrait = original;
                Debug.LogException(ex);
                Toast(L("Could not save campaign: ") + ex.Message);
                yield break;
            }
            portrait.SetLeader(officer.Export(), Posting(officer), false);
            RefreshPortraits();
        }

        static (NationalState state, int officer, int port, string tab) appearanceReturn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAppearanceReturn() => appearanceReturn = default;

        void EditOfficerAppearance(Officer officer)
        {
            var state = world;
            var location = selected.Id;
            string page = tab;
            var backgrounds = officer.Duty switch
            {
                Duty.Fleet or Duty.Division or Duty.Captain or Duty.Yard or Duty.Design => new[] { LeaderBackground.Navy },
                Duty.Army or Duty.Marines or Duty.Colonel => new[] { LeaderBackground.Army },
                Duty.Head => new[] { LeaderBackground.Politics },
                _ => null
            };
            var context = new IndexedCharacters.HistoricalAppearance.Context(state.Date.Year,
                HistoricalGeographyData.LibraryCountry(state.Nations[officer.Country].HistoricalKey), backgrounds);
            IndexedCharacters.IndexCharacterCreator.Open(officer.Name, officer.Appearance, edited =>
            {
                if (edited != null)
                {
                    string original = officer.Appearance;
                    officer.Appearance = edited;
                    try { state.Save(); }
                    catch { officer.Appearance = original; throw; }
                }
                appearanceReturn = (state, officer.Id, location, page);
                UnityEngine.SceneManagement.SceneManager.LoadScene("CampaignPrototype3");
            }, context: context);
        }

        void ShowOfficers(Officer initial = null, ChartNation country = null)
        {
            var nation = country ?? Nation;
            bool ownRoster = nation.Id == world.Player;
            var panel = OpenDialog(L("Officer roster · ") + nation.DisplayName);
            panel.AddToClassList("officer-directory");
            Button(panel, L("Change country"), () =>
            {
                var picker = OpenDialog(L("Select country"), nested: true);
                var choices = new ScrollView();
                choices.AddToClassList("option-list");
                picker.Add(choices);
                foreach (var n in world.Nations.OrderBy(n => n.DisplayName))
                    CountryButton(choices, n, selected => ShowOfficers(country: selected));
            }).name = "officerRosterCountry";
            var search = new TextField(L("Search officers")) { value = initial?.Name ?? "" };
            panel.Add(search);
            var list = new ScrollView { name = "directoryList" };
            Toggle prisonersOnly = null;
            if (ownRoster)
            {
                int held = world.People.Count(o => o.Captor == world.Player);
                prisonersOnly = new Toggle(F($"Prisoners held here ({held})")) { name = "heldPrisoners" };
                panel.Add(prisonersOnly);
                prisonersOnly.RegisterValueChangedCallback(_ => Fill());
                var recruit = Button(panel, L("Recruit new officer"), () =>
                {
                    var officer = world.RecruitVolunteer();
                    search.SetValueWithoutNotify("");
                    prisonersOnly.SetValueWithoutNotify(false);
                    Fill();
                    var entry = list.Q("officer-" + officer.Id);
                    entry.schedule.Execute(() => list.ScrollTo(entry));
                });
                recruit.name = "recruitOfficer";
                recruit.SetEnabled(!world.Ended);
            }
            list.AddToClassList("option-list");
            panel.Add(list);

            void Fill()
            {
                list.Clear();
                foreach (var o in world.People
                    .Where(o => prisonersOnly?.value == true ? o.Captor == world.Player
                        : o.Country == nation.Id || (ownRoster && o.Captor == world.Player))
                    .OrderByDescending(o => o.Seniority).ThenBy(o => o.Name))
                {
                    var post = o.Captor >= 0 ? L("Prisoner of ") + world.Nations[o.Captor].DisplayName : Posting(o);
                    if (ownRoster && o.Captor == world.Player) post = world.Nations[o.Country].DisplayName + " · " + post;
                    if ((o.Name + " " + post).IndexOf(search.value ?? "", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var entry = new VisualElement { name = "officer-" + o.Id };
                    entry.AddToClassList("officer-entry");
                    list.Add(entry);
                    Portrait(entry, o);
                    var details = new VisualElement();
                    details.AddToClassList("directory-details");
                    entry.Add(details);
                    Text(details, o.Name, "option-name");
                    Text(details, post, "muted");
                    var actions = new VisualElement();
                    entry.Add(actions);
                    actions.AddToClassList("directory-actions");
                    Button(actions, L("Detail"), () => OfficerDetail(o));
                    if (ownRoster && o.Captor < 0 && o.Duty != Duty.Reserve && o.Duty != Duty.Head)
                        Button(actions, L("Release to reserve"), () =>
                        {
                            if (world.Assign(o, Duty.Reserve, 0))
                            {
                                Refresh();
                                Fill();
                            }
                        });
                    void Ability(VisualElement row, Skill skill)
                    {
                        int i = (int)skill;
                        OfficerMetric(row, SkillGlyphs[i], (o.Levels[i] + 1).ToString(), AbilityHint(o, i))
                            .AddToClassList("directory-skill");
                    }
                    var naval = Row(details);
                    naval.AddToClassList("directory-skills");
                    Ability(naval, Skill.NavalTactical);
                    Ability(naval, Skill.NavalOperational);
                    Ability(naval, Skill.NavalStrategic);
                    OfficerMetric(naval, "seniority", o.Seniority.ToString("N1"), L("Seniority"))
                        .AddToClassList("directory-skill");
                    var land = Row(details);
                    Ability(land, Skill.LandTactical);
                    Ability(land, Skill.LandOperational);
                    Ability(land, Skill.LandStrategic);
                    Ability(land, Skill.Political);
                }
                if (list.childCount == 0)
                    Text(list, L("No officers match."), "muted");
            }
            search.RegisterValueChangedCallback(_ => Fill());
            Fill();
            search.Focus();
        }
    }
}
