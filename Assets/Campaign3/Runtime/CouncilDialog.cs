using static Campaign3.CampaignText;
using System.Collections.Generic;
using System.Linq;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        void CouncilDialog()
        {
            var council = world.Council;
            var panel = OpenDialog(F($"War council · {council.Year}"), dismissible: false);
            modal.userData = council;
            if (council.Phase == CouncilPhase.Invitation)
            {
                panel.AddToClassList("event-dialog");
                Text(panel, L("Convene the annual war council for 5 prestige? The head of state will hear proposals from up to five officers."));
                Text(panel, F($"Current prestige · {Nation.Prestige:N0}"), "muted");
                if (!world.CanConvene)
                    Text(panel, L("The council needs a head of state, an available delegate and 5 prestige."), "notice");
                var answers = Row(panel);
                Button(answers, L("Convene · −5 prestige"), () =>
                {
                    world.AnswerInvitation(true);
                    CloseDialog();
                    Refresh();
                }).SetEnabled(world.CanConvene);
                Act(answers, L("Decline"), () => world.AnswerInvitation(false));
                return;
            }

            panel.AddToClassList("council-dialog");
            var scroll = new ScrollView(); scroll.AddToClassList("option-list"); panel.Add(scroll);
            var head = world.People.First(o => o.Id == council.Head);
            var delegates = council.Delegates.Select(id => world.People.First(o => o.Id == id)).ToList();
            var seats = new List<VisualElement>();
            CouncilChamber chamber = null;
            var seating = new VisualElement();
            scroll.Add(seating);
            if (PortraitPreferences.PrefersPhoto) ShowPortraits();
            else ShowChamber();

            async void ShowChamber()
            {
                chamber = new GameObject("War council chamber").AddComponent<CouncilChamber>();
                chamber.transform.SetParent(transform, false);
                var stage = new Image { name = "councilChamber", scaleMode = ScaleMode.ScaleToFit };
                stage.AddToClassList("council-chamber"); seating.Add(stage);
                stage.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    if (chamber != null) { chamber.gameObject.SetActive(false); Destroy(chamber.gameObject); }
                    chamber = null;
                });
                bool ready = await chamber.ArrangeAsync(head, delegates);
                // The council may have adjourned or moved on while glTFast loaded.
                if (chamber == null) return;
                if (!ready)
                {
                    stage.RemoveFromHierarchy();
                    ShowPortraits();
                    return;
                }
                stage.image = chamber.Picture;
                chamber.Highlight(council.Turn, council.Phase == CouncilPhase.Speaking);
                Text(seating, F($"Presiding · {head.Name}"), "muted");
            }

            void ShowPortraits()
            {
                VisualElement Seat(VisualElement parent, Officer officer)
                {
                    var seat = new VisualElement { tooltip = officer.Name + " · " + Posting(officer) };
                    seat.AddToClassList("council-seat"); parent.Add(seat);
                    Portrait(seat, officer);
                    icons.AttachTooltip(seat);
                    return seat;
                }
                var chair = Row(seating); chair.AddToClassList("council-bench");
                Seat(chair, head);
                var bench = Row(seating); bench.AddToClassList("council-bench");
                foreach (var o in delegates) seats.Add(Seat(bench, o));
                seats[council.Turn].AddToClassList("council-speaker");
            }
            var statement = Row(scroll);
            statement.AddToClassList("council-statement");
            var portrait = new VisualElement();
            statement.Add(portrait);
            var copy = new VisualElement();
            copy.AddToClassList("candidate-info");
            statement.Add(copy);
            var speaker = Text(copy, "", "section-title");
            var speech = Text(copy, "");
            var terms = Text(copy, "", "muted");
            var resolution = Text(copy, "", "notice");
            var actions = Row(panel);
            void Redraw()
            {
                int i = council.Turn;
                var officer = delegates[i];
                if (portrait.userData != officer)
                {
                    portrait.Clear();
                    Portrait(portrait, officer);
                    portrait.userData = officer;
                }
                chamber?.Highlight(i, council.Phase == CouncilPhase.Speaking);
                for (int index = 0; index < seats.Count; index++)
                    seats[index].EnableInClassList("council-speaker", index == i);
                speaker.text = $"{i + 1}/{delegates.Count} · {officer.Name} · {Posting(officer)}";
                speech.text = L(council.Proposal.Speech);
                int prestige = council.Proposal.Prestige;
                terms.text = prestige == 0 ? "" : F($"Prestige {prestige:+0;-0}");
                resolution.text = L(council.Result);
                actions.Clear();
                if (council.Phase == CouncilPhase.Speaking)
                {
                    void Decide(bool accept) { world.DecideCouncil(accept); Redraw(); Refresh(); }
                    Button(actions, L("Accept"), () => Decide(true));
                    Button(actions, L("Reject"), () => Decide(false));
                }
                else
                    Button(actions, i + 1 == delegates.Count ? L("Adjourn") : L("Next speaker"), () =>
                    {
                        world.ContinueCouncil();
                        if (world.CouncilPending) Redraw();
                        Refresh();
                    });
            }
            Redraw();
        }
    }
}
