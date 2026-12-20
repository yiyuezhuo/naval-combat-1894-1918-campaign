using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using IndexedCharacters;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Campaign3
{
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class NationalCampaign : MonoBehaviour
    {
        [SerializeField]
        UMA.UMARandomizer[] appearanceProfiles;
        [SerializeField, HideInInspector] string[] nonHistoricalRecipes = Array.Empty<string>();
#if UNITY_EDITOR
        internal void BakeAppearanceTags() => nonHistoricalRecipes = CorrectedAppearance.NonHistoricalRecipeNames();
#endif
        readonly CancellationTokenSource lifetime = new();
        NationalState world;
        CampaignAudio sound;
        Catalog catalog;
        WorldSeaChart chart;
        CampaignAtlas atlas;
        Func<int, string> appearance;
        VisualElement root,
            setup,
            clock,
            details,
            strip,
            tools;
        ScrollView body;
        Label date,
            status;
        Button pause, supplyWarning;
        readonly List<(int rate, Button button)> rateButtons = new();
        Landing warnedLanding;
        ChartPort selected;
        int rival;
        string tab = "Location";
        bool running;
        bool campaignResultShown;
        double remainder;
        NavalLeaderPortraitCache portraits;
        static NavalPortraitPreferences PortraitPreferences => NavalPortraitPreferences.Campaign;
        BattleToolbarIcons icons;
        readonly List<(VisualElement image, Officer officer)> photos = new();
        readonly Dictionary<(Officer officer, bool captive), StyleBackground> loadedPortraits = new();

        static string Data(string name) => ContentFiles.Current.Text("Geography/" + name + ".csv");

        byte[] Owners() => ContentFiles.Current.Bytes("Geography/PortRegionOwners.bytes");

        bool Blocked =>
            world.Ended
            || world.CouncilPending
            || world.Requests.Count > 0
            || world.PeaceOffers.Count > 0
            || world.Battles.Count > 0
            || world.Notices.Count > 0
            || world.PendingEvents.Count > 0;
        ChartNation Nation => world.Nations[world.Player];
        public static bool HasSave => File.Exists(NationalState.SavePath);
        static bool FromMainMenu => MenuNavigation.Entry == MenuNavigation.Campaign;

        async void Start()
        {
            NavalHostServices.InitializeLanguage();
            sound = gameObject.AddComponent<CampaignAudio>();
            PortraitPreferences.Changed += RefreshPortraits;
            root = GetComponent<UIDocument>().rootVisualElement;
            GameUiTheme.AttachDropdowns(root);
            root.styleSheets.Add(Resources.Load<StyleSheet>("Campaign3/Atlas"));
            root.AddToClassList("world-campaign");
            ApplyLanguageFont();
            atlas = new CampaignAtlas(ContentFiles.Current.Chart);
            root.Add(atlas);
            atlas.PortOrdered += OrderPort;
            atlas.PortActivityPicked += ShowPortActivity;
            atlas.ProgressPicked += ShowBattleForecast;
            icons = new BattleToolbarIcons(root);
            locationForces = new VisualElement();
            icons.AttachTooltip(locationForces);
            atlas.TooltipCreated += item => icons.AttachTooltip(item);
            atlas.TransitPicked += trip => SelectTransit(trip);
            atlas.PortPicked += p =>
            {
                if (world?.Player >= 0 && p != null)
                {
                    SelectPort(p, false);
                }
            };
            portraits = gameObject.AddComponent<NavalLeaderPortraitCache>();
            setup = Panel("start-panel");
            if (!FromMainMenu) Text(setup, L("Campaign Prototype 3"), "heading");
            status = Text(setup, L("Loading the admiralty chart…"), "notice");
            try
            {
                await Awaitable.NextFrameAsync(lifetime.Token);
                NavalHostServices.Configure();
                var source = new UnityScenarioSource(
                    Path.Combine(Application.streamingAssetsPath, "NavalCombat")
                );
                catalog = new Catalog(
                    await source.ReadLibrary("ShipClasses.xml", lifetime.Token),
                    await source.ReadLibrary("Leaders.xml", lifetime.Token)
                );
                chart = new WorldSeaChart(ContentFiles.Current.Bytes("Geography/SeaLanes.bytes"));
#if UNITY_EDITOR
                BakeAppearanceTags();
#endif
                appearance = CampaignAppearanceSettings.CreateGenerator(appearanceProfiles, nonHistoricalRecipes);
                if (appearanceReturn.state != null)
                {
                    var back = appearanceReturn;
                    appearanceReturn = default;
                    world = back.state;
                    world.Bind(catalog, chart, Data("PortNeighbors"), Owners(), appearance);
                    Begin();
                    SelectPort(world.Ports[back.port], true, back.tab);
                    OfficerDetail(world.People.Find(o => o.Id == back.officer));
                }
                else if (MenuNavigation.TakeContinueRequest() || NationalBattle.Returning)
                {
                    NationalBattle.Returning = false;
                    Load();
                }
                else
                    Setup();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                status.text = ex.Message;
                if (FromMainMenu) Button(setup, MenuNavigation.ReturnLabel, MenuNavigation.Return);
                Debug.LogException(ex);
            }
        }

        void Setup()
        {
            setup.Clear();
            var actions = new VisualElement();
            actions.style.flexShrink = 0;
            setup.Add(actions);
            if (!FromMainMenu) Text(actions, L("National campaign"), "heading");
            var form = new ScrollView();
            setup.Add(form);
            DateTime start = new(1894, 1, 1);
            Text(form, L("Starting date"), "section-title");
            var bar = Row(form);
            var previousYear = Button(bar, "«", null);
            previousYear.tooltip = L("Previous year");
            var previousMonth = Button(bar, "‹", null);
            previousMonth.tooltip = L("Previous month");
            var title = Text(bar, "", "calendar-title");
            var nextMonth = Button(bar, "›", null);
            nextMonth.tooltip = L("Next month");
            var nextYear = Button(bar, "»", null);
            nextYear.tooltip = L("Next year");
            var calendar = new VisualElement();
            form.Add(calendar);
            previousYear.clicked+=()=>SetDate(start.AddYears(-1));
            previousMonth.clicked+=()=>SetDate(start.AddMonths(-1));
            nextYear.clicked+=()=>SetDate(start.AddYears(1));
            nextMonth.clicked+=()=>SetDate(start.AddMonths(1));
            void SetDate(DateTime value)
            {
                start =
                    value.Year < 1894 ? new DateTime(1894, 1, 1)
                    : value.Year > 1918 ? new DateTime(1918, 12, 31)
                    : value;
                title.text = start.ToString(
                    L("MMM yyyy"),
                    CampaignText.Culture
                );
                calendar.Clear();
                previousYear.SetEnabled(start.Year>1894);
                previousMonth.SetEnabled(start.Year>1894||start.Month>1);
                nextMonth.SetEnabled(start.Year<1918||start.Month<12);
                nextYear.SetEnabled(start.Year<1918);
                var headings = Row(calendar);
                foreach (var label in L("MTWTFSS"))
                    Text(headings, label.ToString(), "cal-cell");
                var first = new DateTime(start.Year, start.Month, 1);
                int skip = ((int)first.DayOfWeek + 6) % 7;
                var days = DateTime.DaysInMonth(start.Year, start.Month);
                for (int idx = 0; idx < skip + days; )
                {
                    var week = Row(calendar);
                    for (int col = 0; col < 7; col++, idx++)
                    {
                        int day = idx - skip + 1;
                        if (day < 1 || day > days)
                        {
                            var spacer = new VisualElement();
                            spacer.AddToClassList("cal-cell");
                            week.Add(spacer);
                            continue;
                        }
                        var b = Button(week, day.ToString(), () =>
                            SetDate(new DateTime(start.Year, start.Month, day))
                        );
                        b.AddToClassList("cal-cell");
                        b.name = "day-" + day;
                        b.EnableInClassList("command-selected", day == start.Day);
                    }
                }
            }
            SetDate(start);
            var geography = new RadioButtonGroup(L("Starting map"), new() { L("Historical"), L("Random") })
            {
                name = "startingMap",
                value = 0,
                tooltip = L("Historical uses the port controllers on the selected date.")
            };
            form.Add(geography);
            var historicalOptions = new VisualElement();
            form.Add(historicalOptions);
            var officers = new RadioButtonGroup(L("Initial officers"), new() { L("Prefer historical"), L("Random") })
            {
                name = "initialOfficers", value = 0,
                tooltip = L("Draw officers from their historical country first, then fill vacancies from the remaining officer pool.")
            };
            var shipClasses = new RadioButtonGroup(L("Initial ship classes"), new() { L("Prefer historical"), L("Full Historical"), L("Random") })
            {
                name = "initialShipClasses", value = (int)StartingShipClasses.PreferHistorical,
                tooltip = L("All modes use configurations from the starting year and the preceding 10 years, including foreign classes.\n")
                    + string.Format(L("Prefer historical and Random unlock 1 BB, 1 CA, 2 CL and 1 DD when available. The 2 TB quota applies through {0} only.\n"), NationalState.LastTorpedoBoatQuotaYear)
                    + L("Variants of the same class share one draw weight.\n")
                    + L("Prefer historical draws domestic classes first and fills any shortfall from the global pool.\n")
                    + L("Full Historical unlocks all eligible domestic classes and adds one class per missing type listed above.\n")
                    + L("Starting ships draw from unlocked classes with weights of 20% BB/BC, 60% CA/CL/PG and 20% TB/DD.")
            };
            historicalOptions.Add(officers);
            historicalOptions.Add(shipClasses);
            var randomOptions = new VisualElement();
            form.Add(randomOptions);
            var nations = new SliderInt(
                L("Countries"),
                NationalState.MinNationCount,
                NationalState.MaxNationCount
            )
            {
                name = "countryCount",
                value = 14,
                showInputField = true,
            };
            randomOptions.Add(nations);
            var overseas = new SliderInt(L("Overseas ports"), 0, 20)
            {
                name = "overseasShare",
                value = 0,
            };
            randomOptions.Add(overseas);
            overseas.label = L("Overseas ports · 0%");
            overseas.RegisterValueChangedCallback(e =>
                overseas.label = F($"Overseas ports · {e.newValue * 5}%")
            );
            var aggression = AggressionControl(form,NationalState.DefaultAggression);
            var seed = new IntegerField(L("World seed"))
            {
                name = "worldSeed",
                value = Environment.TickCount,
            };
            form.Add(seed);
            var prefer = new Toggle(L("Prefer predefined officer appearances")) { value = true };
            form.Add(prefer);
            var portraitChoice = PortraitOptions(form);
            var filter = OfficerPoolFilter.All(catalog.People);
            filter.RequirePhoto = PortraitPreferences.PrefersPhoto;
            var poolOptions = new Foldout { name = "officerPool", value = false };
            form.Add(poolOptions);
            var generate = Button(actions, L("Generate countries"), () =>
            {
                world = NationalState.Create(
                    start,
                    seed.value,
                    nations.value,
                    overseas.value * 5,
                    prefer.value,
                    catalog,
                    chart,
                    Data("Ports"),
                    Data("PortNeighbors"),
                    Owners(),
                    appearance,
                    filter,
                    historicalGeography: geography.value == 0,
                    preferHistoricalOfficers: officers.value == 0,
                    shipClasses: (StartingShipClasses)shipClasses.value
                );
                world.Aggression = aggression.value;
                ChooseCountry(actions, form);
            });
            generate.name = "generateWorld";
            generate.AddToClassList("primary");
            void UpdateMapOptions()
            {
                bool historical = geography.value == 0;
                historicalOptions.style.display = historical ? DisplayStyle.Flex : DisplayStyle.None;
                randomOptions.style.display = historical ? DisplayStyle.None : DisplayStyle.Flex;
                generate.text = historical ? L("Choose country") : L("Generate countries");
            }
            geography.RegisterValueChangedCallback(_ => UpdateMapOptions());
            UpdateMapOptions();
            var requirePhoto = OfficerPoolOptions(poolOptions, filter, generate);
            portraitChoice.RegisterValueChangedCallback(_ => requirePhoto.value = PortraitPreferences.PrefersPhoto);
            if (FromMainMenu)
                Button(actions, MenuNavigation.ReturnLabel, MenuNavigation.Return).name = "campaignMainMenu";
            else if (HasSave)
                Button(actions, L("Load campaign"), Load);
            status = Text(form, "", "notice");
        }

        void ChooseCountry(VisualElement settingsActions, ScrollView settingsForm)
        {
            setup.Clear();
            Text(setup, L("Choose your country"), "heading");
            if (world.HistoricalGeography)
                Text(setup, F($"{world.Date:yyyy-MM-dd} · {world.Nations.Count} playable countries"), "muted");
            world.Player = -1;
            atlas.Bind(world);
            var countries = world.Nations;
            if (world.HistoricalGeography)
            {
                // Keep world.Nations indexed by ID and preserve the order of unlisted countries.
                string[] priority = { "JP", "CN", "US", "ES", "RU", "GB", "DE", "FR", "IT", "AH", "AR", "CL" };
                countries = countries.OrderBy(n =>
                {
                    int rank = Array.IndexOf(priority, n.HistoricalKey);
                    return rank < 0 ? priority.Length : rank;
                }).ToList();
            }
            var selectedNation = countries[0];
            var roster = new ScrollView();
            roster.AddToClassList("country-list");
            setup.Add(roster);
            Button previous = null;
            var countryCards = new Dictionary<int, Button>();
            void Preview(ChartNation nation)
            {
                previous?.RemoveFromClassList("command-selected");
                selectedNation = nation;
                previous = countryCards[nation.Id];
                previous.AddToClassList("command-selected");
            }
            void PreviewPort(ChartPort port)
            {
                Preview(port.Nation);
                atlas.Select(port);
                roster.ScrollTo(previous);
            }
            foreach (var n in countries)
            {
                var card = Button(roster, "", () =>
                {
                    Preview(n);
                    atlas.Focus(n.CapitalPort);
                });
                countryCards.Add(n.Id, card);
                card.AddToClassList("option-row");
                var line = Row(card);
                line.Add(Flag(n));
                Text(line, n.DisplayName, "option-name");
                Text(
                    card,
                    F($"{n.CapitalPort.DisplayName} · {world.Ports.Count(p => p.Owner == n.Id)} ports · {world.Hulls.Count(h => h.Country == n.Id)} ships"),
                    "muted"
                );
            }
            Preview(selectedNation);
            atlas.Focus(selectedNation.CapitalPort);
            atlas.PortPicked += PreviewPort;
            var begin = Button(setup, L("Take command"), () =>
            {
                atlas.PortPicked -= PreviewPort;
                world.Player = selectedNation.Id;
                Begin();
            });
            begin.name = "beginCampaign";
            begin.AddToClassList("primary");
            Button(setup, L("Back"), () =>
            {
                atlas.PortPicked -= PreviewPort;
                world = null;
                atlas.Bind(null);
                setup.Clear();
                setup.Add(settingsActions);
                setup.Add(settingsForm);
            });
        }

        void Load()
        {
            NationalState saved;
            try
            {
                saved = NationalState.Read();
                saved.Bind(catalog, chart, Data("PortNeighbors"), Owners(), appearance);
            }
            catch (Exception ex)
            {
                if (clock == null && setup.Q<Button>("generateWorld") == null) Setup();
                Toast(L("Could not load campaign: ") + ex.Message);
                return;
            }
            if (clock != null)
            {
                resumeAfterMenu = false;
                while (modal != null) CloseDialog();
                expanded.Clear();
                ClearUnitSelection();
                collapsedForces.Clear();
                treePort = unitId = -1;
                viewedNation = null;
                tab = "Location";
                body.scrollOffset = Vector2.zero;
                ResetPortraitBindings();
                portraits.ClearCardModels();
            }
            world = saved;
            Begin();
        }

        void ApplyLanguageFont()
        {
            var font = Resources.Load<Font>(FontPath);
            if (font != null)
                root.style.unityFontDefinition = FontDefinition.FromFont(font);
        }

        void Begin()
        {
            sound.Bind(world);
            CloseForecast();
            campaignResultShown = false;
            world.InviteCouncilToday();
            setup?.RemoveFromHierarchy();
            setup = null;
            selected = world.HistoricalGeography && Nation.CapitalPort.Owner == world.Player
                ? Nation.CapitalPort : world.Ports.FirstOrDefault(p => p.Owner == world.Player) ?? world.Ports[0];
            rival = world.Nations.First(n => n.Id != world.Player).Id;
            atlas.Bind(world);
            if (world.HistoricalGeography) atlas.Focus(selected);
            if (clock != null)
            {
                tools.Q("national-standard").RemoveFromHierarchy();
                InteractiveFlag(tools, Nation, "national-standard");
                tools.Q("national-standard").SendToBack();
                Refresh();
                Toast(L("Campaign loaded."));
                return;
            }
            BuildCampaignControls();
            details = Panel("national-detail");
            strip = Panel("national-fleets");
            Refresh();
        }

        void BuildCampaignControls()
        {
            clock = Panel("clock-panel");
            var sidebar = new VisualElement { pickingMode = PickingMode.Ignore };
            sidebar.AddToClassList("campaign-sidebar");
            root.Add(sidebar);
            ScrollView Queue(string css, string name)
            {
                var panel = new VisualElement();
                panel.AddToClassList("sidebar-panel");
                panel.AddToClassList(css);
                sidebar.Add(panel);
                var list = new ScrollView { name = name, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                panel.Add(list);
                return list;
            }
            warQueue = Queue("war-queue","warQueue");
            landBattleQueue = Queue("land-battle-queue","landBattleQueue");
            navalBattleQueue = Queue("naval-battle-queue","navalBattleQueue");
            shipyardQueue = Queue("shipyard-queue","shipyardQueue");
            clock.RegisterCallback<GeometryChangedEvent>(e => sidebar.style.top = e.newRect.yMax + 6);
            date = Text(clock, "", "clock-date");
            var rates = Row(clock);
            pause = Button(rates, L("Resume"), Toggle);
            pause.tooltip = L("Pause or resume (Space)");
            Button(rates, L("+1 day"), () =>
            {
                running = false;
                Step();
            });
            rateButtons.Clear();
            foreach (int speed in NationalState.ClockRates)
            {
                var button = Button(rates, speed + "×", () =>
                {
                    world.ClockRate = speed;
                    running = !Blocked;
                    UpdateClock();
                });
                rateButtons.Add((speed, button));
            }
            tools = Panel("national-tools");
            InteractiveFlag(tools, Nation, "national-standard");
            var toolbar = new VisualElement();
            toolbar.AddToClassList("national-toolbar-rows");
            tools.Add(toolbar);
            var resources = Row(toolbar);
            resources.AddToClassList("national-resources");
            supplyWarning = Button(resources, "!", () =>
            {
                if (warnedLanding != null) ShowBattleForecast(world.Ports[warnedLanding.Port], warnedLanding);
            });
            supplyWarning.AddToClassList("supply-warning");
            icons.AttachTooltip(supplyWarning);
            cashValue = ResourceValue(resources, L("Treasury"), "Naval/HudIcons/national-coins");
            manpowerValue = ResourceValue(resources, L("Reserve manpower"), "Campaign3/Manpower");
            prestigeValue = ResourceValue(resources, L("Prestige"), "Campaign3/OfficerIcons/seniority");
            fleetStrength = ResourceValue(resources, L("In service (including ships under repair)"), "Naval/HudIcons/national-fleet");
            constructionStrength = ResourceValue(resources, L("Under construction"), "Campaign3/Shipbuilding");
            var bar = Row(toolbar);
            foreach (
                var (name, glyph) in new[]
                {
                    ("Fleet", "national-fleet"),
                    ("Army", "national-rifle"),
                    ("Treasury", "national-coins"),
                    ("Naval design", "national-design"),
                    ("Government", "government"),
                    ("Diplomacy", "national-handshake"),
                    ("Journal", "national-journal"),
                }
            )
            {
                var button = Button(bar, "", () =>
                {
                    OpenPanel(name);
                });
                button.name = "nav-" + name;
                button.tooltip = L(name);
                icons.Attach(button, glyph);
            }
            var people = Button(bar, "", () => ShowOfficers());
            people.name = "officerDirectory";
            people.tooltip = L("Officer roster");
            people.AddToClassList("battle-icon-button");
            Glyph(people, "personnel").AddToClassList("battle-icon");
            icons.AttachTooltip(people);
            var ships = Button(bar, "", () => ShowShipRegister(Nation));
            ships.name = "shipDirectory";
            ships.tooltip = L("Ship register");
            icons.Attach(ships, "ship-profile");
            void AddLayer(string icon, string label, Action toggle, Func<bool> visible)
            {
                var button = Button(bar, "", null);
                button.tooltip = (visible() ? L("Hide ") : L("Show ")) + label;
                button.EnableInClassList("command-selected", visible());
                button.clicked += () =>
                {
                    toggle();
                    button.EnableInClassList("command-selected", visible());
                    button.tooltip = (visible() ? L("Hide ") : L("Show ")) + label;
                };
                icons.Attach(button, icon);
            }
            AddLayer("port-regions", L("sea regions by sailing time"), atlas.ToggleRegions, () =>
                atlas.RegionsVisible
            );
            AddLayer("port-neighbors", L("neighboring port links"), atlas.ToggleNeighbors, () =>
                atlas.NeighborsVisible
            );
        }

        void Toggle()
        {
            running = !Blocked && !running;
            remainder = 0;
            UpdateClock();
        }

        void Update()
        {
            for (int i = photos.Count - 1; i >= 0; i--)
            {
                var (image, o) = photos[i];
                if (image.panel == null)
                {
                    photos.RemoveAt(i);
                    continue;
                }
                var view = image.GetFirstAncestorOfType<ScrollView>();
                if (view != null && !view.contentViewport.worldBound.Overlaps(image.worldBound))
                    continue;
                var texture = portraits.CardImage(
                    catalog.Export(o),
                    PortraitPreferences.Mode,
                    out bool loading,
                    captive: o.Captor >= 0
                );
                if (loading) continue;
                StyleBackground background = texture switch
                {
                    Texture2D photo => new StyleBackground(photo),
                    RenderTexture frame => new StyleBackground(Background.FromRenderTexture(frame)),
                    _ => StyleKeyword.None
                };
                loadedPortraits[(o, o.Captor >= 0)] = background;
                image.style.backgroundImage = background;
                photos.RemoveAt(i);
            }
            if (clock == null)
            {
                if (FromMainMenu && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                {
                    MenuNavigation.Return();
                    return;
                }
                if (world?.Player == -1)
                    atlas.PanCamera(Time.unscaledDeltaTime);
                return;
            }
            if (modal != null)
            {
                if (Keyboard.current?.escapeKey.wasPressedThisFrame == true
                    && modal.userData is not (Encounter or NationalEvent or CampaignNotice or WarCouncil or DiplomaticRequest)
                    && !(modal.userData is PeaceTerms offer && world.PeaceOffers.Contains(offer)))
                    CloseDialog();
                return;
            }
            atlas.PanCamera(Time.unscaledDeltaTime);
            if (forecastRefreshDeferred) RefreshForecast();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (forecastPanel != null) CloseForecast();
                else OpenCampaignMenu();
                return;
            }
            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true)
                Toggle();
            if (!running)
                return;
            remainder += Time.unscaledDeltaTime * world.ClockRate;
            int days = Math.Min(24, (int)remainder);
            if (days <= 0)
                return;
            remainder -= days;
            for (int i = 0; i < days && !Blocked; i++)
                world.AdvanceDay();
            if (Blocked)
            {
                running = false;
                remainder = 0;
            }
            Refresh();
        }

        void Step()
        {
            if (!Blocked)
                world.AdvanceDay();
            Refresh();
        }

        void UpdateClock()
        {
            date.text = world.Date.ToString(
                L("dd MMM yyyy"),
                CampaignText.Culture
            );
            pause.text = running ? L("Pause") : L("Resume");
            pause.SetEnabled(!Blocked);
            foreach (var (rate, button) in rateButtons)
                button.EnableInClassList("command-selected", rate == world.ClockRate);
        }

        void Refresh()
        {
            if (clock == null)
                return;
            world.DiscardObsoleteOffers();
            UpdateClock();
            bool ended = world.Ended;
            var forecast = world.Forecast(Nation);
            cashValue.text = ended ? $"{Nation.Cash:N0}" : $"{Nation.Cash:N0} ({forecast.Net:+#,0;−#,0;0})";
            cashValue.parent.tooltip = ended ? L("Treasury")
                : F($"Treasury · projected change on {forecast.Settlement:yyyy-MM-dd}");
            var supplyAlerts = new List<string>();
            warnedLanding = null;
            foreach (var landing in world.Landings.Where(l => l.Attacker == world.Player))
            {
                var battle = world.AssessLanding(landing);
                if (battle == null || battle.Supplied) continue;
                warnedLanding ??= landing;
                var port = world.Ports[landing.Port];
                if (battle.DepartureControl < .75)
                    supplyAlerts.Add(F($"{port.DisplayName} · Departure: {string.Join(", ", battle.Invasion.Select(c => world.Ports[c.Origin].DisplayName).Distinct())} ({battle.DepartureControl:P1})"));
                if (battle.TargetControl < .75) supplyAlerts.Add(F($"{port.DisplayName} · Target ({battle.TargetControl:P1})"));
            }
            supplyWarning.style.display = warnedLanding == null ? DisplayStyle.None : DisplayStyle.Flex;
            supplyWarning.tooltip = string.Join("\n", supplyAlerts) + "\n" + L("Restore sea control to 75% or withdraw the marines. Attacker firepower −90%.");
            prestigeValue.text = Nation.Prestige.ToString("N0");
            double manpowerGain = NationalState.MonthlyManpowerGain(Nation.Manpower, world.ManpowerIncome(Nation.Id));
            manpowerValue.text = ended ? Nation.Manpower.ToString("N0", Culture)
                : F($"{Nation.Manpower:N0} ({manpowerGain:+#,0;−#,0;0})");
            var hulls = world.Hulls.Where(h => h.Country == Nation.Id).ToLookup(h => h.BuildDaysLeft > 0);
            string Strength(IEnumerable<Hull> group) => F($"{group.Count():N0} ships · {group.Sum(world.Tons):N0} t");
            fleetStrength.text = Strength(hulls[false]);
            constructionStrength.text = Strength(hulls[true]);
            RefreshShipyardQueue();
            RefreshLandBattleQueue();
            RefreshWarQueue();
            foreach (
                var name in new[]
                {
                    "Fleet",
                    "Army",
                    "Treasury",
                    "Naval design",
                    "Government",
                    "Diplomacy",
                    "Journal",
                }
            )
            {
                var button = tools.Q<Button>("nav-" + name);
                button.EnableInClassList("command-selected", !ended && tab == name);
                button.SetEnabled(!ended || name == "Journal");
            }
            world.RefreshPortForces();
            world.RefreshContributions();
            var previews = world.Ports.Where(p => p.PlayerEncounterPossible).Select(world.PreviewEncounter).ToList();
            atlas.RefreshEncounters(previews, landStrength);
            RefreshNavalBattleQueue(previews);
            RefreshForecast();
            RefreshCommandDeck();
            float scroll = body?.scrollOffset.y ?? 0;
            var encounter = world.Battles.FirstOrDefault();
            var incident = ended ? null : world.PendingEvents.FirstOrDefault();
            unitHeader?.RemoveFromHierarchy();
            unitHint?.RemoveFromHierarchy();
            unitHeader = unitHint = null;
            details.style.display = ended ? DisplayStyle.None : DisplayStyle.Flex;
            bool showLocation = tab == "Location" && !ended;
            if (!showLocation || locationCommands == null)
            {
                portCards.Clear();
                locationCommands = locationSummary = locationActions = null;
                if (body == null)
                {
                    body = new ScrollView();
                    details.Add(body);
                }
                else
                {
                    body.Clear();
                    body.RemoveFromClassList("fleet-panel");
                }
            }
            atlas.Select(selected);
            var notice = world.Notices.FirstOrDefault();
            if (world.CouncilPending && world.Council.Phase != CouncilPhase.Invitation)
            {
                if (modal?.userData != world.Council) CouncilDialog();
            }
            else if (notice != null)
            {
                if (modal?.userData != notice)
                {
                    var panel = OpenDialog(L(notice.Title), dismissible: false);
                    modal.userData = notice;
                    if (notice.UnlockedDesigns?.Count > 0)
                        ShowUnlockedDesigns(panel, notice);
                    else if (notice.NavalSides?.Count == 2)
                        ShowBattleSides(panel, notice.Message, notice.NavalSides, notice.Captives);
                    else if (notice.LandSides?.Count == 2)
                        ShowLandResult(panel, notice);
                    else
                    {
                        var scrollView = new ScrollView();
                        scrollView.AddToClassList("option-list");
                        panel.Add(scrollView);
                        Text(scrollView, notice.Message);
                        if (notice.JoinedOfficers != null)
                            foreach (int id in notice.JoinedOfficers)
                                if (world.People.Find(o => o.Id == id) is Officer officer)
                                    OfficerLink(scrollView, officer, Posting(officer));
                        ShowCaptives(scrollView, notice.Captives);
                    }
                    Act(panel, L("Continue"), () => world.Notices.Remove(notice));
                }
            }
            else if (encounter != null)
            {
                if (modal?.userData != encounter) BattleDialog(encounter);
            }
            else if (incident != null)
            {
                if (modal?.userData != incident) EventDialog(incident);
            }
            else if (world.CouncilPending)
            {
                if (modal?.userData != world.Council) CouncilDialog();
            }
            else if (world.Requests.FirstOrDefault() is DiplomaticRequest request)
            {
                if (modal?.userData != request) IncomingRequest(request);
            }
            else if (world.PeaceOffers.FirstOrDefault() is PeaceTerms offer)
            {
                if (modal?.userData != offer) PeaceDialog(world.Conflict(world.Player, offer.Proposer), offer);
            }
            else if (world.CouncilPeaceTarget >= 0)
            {
                var war = world.Conflict(world.Player, world.CouncilPeaceTarget);
                world.CouncilPeaceTarget = -1;
                if (war != null) PeaceDialog(war);
            }
            else if (modal?.userData is Encounter or NationalEvent or CampaignNotice or WarCouncil or DiplomaticRequest)
                CloseDialog();
            if (ended)
            {
                // Resolve any final battle reports before presenting the campaign result.
                if (modal == null && !campaignResultShown) ShowCampaignResult();
                return;
            }
            switch (tab)
            {
                case "Country":
                    CountryPanel(forecast);
                    break;
                case "Location":
                    LocationPanel(previews.Find(p => p.Port == selected));
                    break;
                case "Fleet":
                    UnitPanel(false);
                    break;
                case "Port unassigned":
                    PortUnassignedShips();
                    break;
                case "Army":
                    UnitPanel(true);
                    break;
                case "Treasury":
                    Treasury(forecast);
                    break;
                case "Naval design":
                    DesignPanel(forecast);
                    break;
                case "Government":
                    Government();
                    break;
                case "Diplomacy":
                    Diplomacy();
                    break;
                default:
                    Text(body, L("Campaign journal"), "heading");
                    Journal(body);
                    break;
            }
            body.scrollOffset = new Vector2(0, scroll);
        }

        void OpenPanel(string name)
        {
            if (world.Ended)
            {
                ShowCampaignResult();
                return;
            }
            tab = name;
            ClearUnitSelection();
            unitId = -1;
            body.scrollOffset = Vector2.zero;
            Refresh();
        }

        void Change(Action operation)
        {
            operation();
            Refresh();
        }

        void Act(VisualElement parent, string label, Action operation) =>
            Button(parent, label, () => Change(operation));

        Button Button(VisualElement parent, string label, Action action)
        {
            var b = new Button(action) { text = label };
            b.clicked += sound.Click;
            parent.Add(b);
            return b;
        }

        static Label Text(VisualElement parent, string value, string css = "register-line")
        {
            var l = new Label(value);
            l.AddToClassList(css);
            parent.Add(l);
            return l;
        }

        static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("control-row");
            parent.Add(row);
            return row;
        }

        VisualElement Panel(string css)
        {
            var v = new VisualElement();
            v.AddToClassList("chart-panel");
            v.AddToClassList(css);
            root.Add(v);
            return v;
        }

        void ShowCampaignResult()
        {
            campaignResultShown = true;
            var panel = OpenDialog(world.Alive(world.Player) ? L("Campaign complete") : L("Your country was defeated"));
            panel.AddToClassList("campaign-result");
            var summary = Row(panel);
            summary.AddToClassList("result-summary");
            summary.Add(Flag(Nation));
            var country = new VisualElement();
            country.AddToClassList("result-country");
            summary.Add(country);
            Text(country, Nation.DisplayName, "detail-heading");
            Text(country, date.text, "muted");
            summary.Add(SummaryIcon("Campaign3/OfficerIcons/seniority"));
            Text(summary, L("Prestige"), "result-caption");
            Text(summary, Nation.Prestige.ToString("N0"), "result-prestige");

            Text(panel, L("Campaign journal"), "section-title");
            var journal = new ScrollView();
            journal.AddToClassList("option-list");
            panel.Add(journal);
            Journal(journal);
            var actions = Row(panel);
            actions.AddToClassList("battle-actions");
            Button(actions, L("View map"), CloseDialog);
            Button(actions, L("Campaign menu"), OpenCampaignMenu);
        }

        void Journal(VisualElement host)
        {
            foreach (var entry in world.Journal.AsEnumerable().Reverse())
                Text(host, entry);
        }

        void OnDestroy()
        {
            PortraitPreferences.Changed -= RefreshPortraits;
            lifetime.Cancel();
            lifetime.Dispose();
        }
    }
}
