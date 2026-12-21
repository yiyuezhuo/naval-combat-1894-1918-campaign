using static Campaign3.CampaignText;
using System;
using System.Linq;
using UnityEngine.SceneManagement;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        ScrollView shipyardQueue;

        void ShowPortActivity(ChartPort port, PortShipActivity activity)
        {
            if (activity == PortShipActivity.Bombardment)
            {
                SelectPort(port, false);
                return;
            }
            bool Matches(Hull h) => activity switch
            {
                PortShipActivity.Building => h.BuildDaysLeft > 0,
                PortShipActivity.Repairing => h.RepairDaysLeft > 0,
                PortShipActivity.Unassigned => h.UnassignedAtPort,
                _ => false
            };
            var ships = world.Hulls.Where(h => h.Country == world.Player && h.Port == port.Id && Matches(h)).ToList();
            if (ships.Count > 0) SelectPort(port, false, "Fleet", ships);
            else if (activity == PortShipActivity.Unassigned) SelectPort(port, false, "Port unassigned");
            else SelectPort(port, false);
        }

        void PortUnassignedShips()
        {
            Button(body, L("Location overview"), () => OpenPanel("Location"));
            Text(body, selected.DisplayName, "heading");
            var ships = world.Hulls.Where(h => h.Port == selected.Id && h.UnassignedAtPort).OrderBy(h => h.Name).ToList();
            Text(body, L("Unassigned Ships") + " · " + ships.Count, "section-title");
            foreach (var h in ships)
            {
                var row = Button(body, "", () => ShipDetail(h));
                row.name = "port-ship-" + h.Id;
                row.AddToClassList("port-ship-row");
                Text(row, h.Name, "option-name");
                Text(row, world.Spec(h).name.GetShortName(), "muted");
            }
        }

        static Image SummaryIcon(string path)
        {
            var icon = new Image { vectorImage = Resources.Load<VectorImage>(path), userData = path, pickingMode = PickingMode.Ignore };
            icon.AddToClassList("summary-icon");
            return icon;
        }

        void ShowWork(object job)
        {
            CloseForecast();
            switch (job)
            {
                case Hull building when building.BuildDaysLeft > 0 && building.Port >= 0:
                    SelectPort(world.Ports[building.Port], true);
                    break;
                case Hull ship:
                    ShipDetail(ship);
                    return;
                case DesignSlot:
                    OpenPanel("Naval design");
                    break;
                case Regiment regiment:
                    SelectPort(world.Ports[regiment.Port], true);
                    break;
            }
            var target = body.Query<VisualElement>().Where(item => item.userData == job).First();
            if (target == null) return;
            target.AddToClassList("work-highlight");
            target.schedule.Execute(() => body.ScrollTo(target));
        }

        void RefreshShipyardQueue()
        {
            var jobs = world.Hulls.Where(h => h.Country == world.Player && h.InYard)
                .Select(h => (Target: (object)h, h.Name, Port: (int?)h.Port, Days: world.ShipDaysLeft(h), Progress: world.ShipWorkProgress(h),
                    Status: world.ShipWorkStatus(h), Icon: h.BuildDaysLeft > 0 ? "Campaign3/Shipbuilding" : "Naval/HudIcons/order-wrench"))
                .Concat(world.Regiments.Where(r => r.Country == world.Player && r.RecruitDaysLeft > 0)
                    .Select(r =>
                    {
                        double progress = 1 - (double)r.RecruitDaysLeft / NationalState.RecruitDays;
                        string status = r.RecruitDaysLeft == 1 && !world.RegimentRoom(r.Country,1) ? L("Deployment held by treaty") : F($"Recruiting · {Math.Floor(100 * progress + 1e-8):0}% · Due {world.Date.AddDays(r.RecruitDaysLeft):yyyy-MM-dd}");
                        return (Target: (object)r, Name: r.DisplayName, Port: (int?)r.Port, Days: r.RecruitDaysLeft, Progress: progress, Status: status, Icon: "Naval/HudIcons/national-rifle");
                    }))
                .Concat(Nation.Slots.Select(slot =>
                {
                    int days = NationalState.DesignDays - slot.DaysWorked;
                    double progress = (double)slot.DaysWorked / NationalState.DesignDays;
                    // The selected design stays secret until completion.
                    string name = F($"Design {slot.Number} · {ShipClass.GetAcronymFor(slot.Type)}");
                    string status = F($"{Math.Floor(100 * progress):0}% · Due {world.Date.AddDays(days):yyyy-MM-dd}");
                    return (Target: (object)slot, Name: name, Port: (int?)null, Days: days, Progress: progress, Status: L("Design") + " · " + status, Icon: "Naval/HudIcons/national-design");
                }))
                .OrderBy(job => job.Days).ThenBy(job => job.Name, StringComparer.Ordinal).ToList();
            shipyardQueue.parent.style.display = jobs.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var rows = shipyardQueue.contentContainer;
            for (int i = 0; i < jobs.Count; i++)
            {
                if (i == rows.childCount)
                {
                    var row = Button(shipyardQueue, "", null);
                    row.clicked += () => ShowWork(row.userData);
                    row.AddToClassList("campaign-summary-row");
                    row.Add(SummaryIcon(jobs[i].Icon));
                    Text(row, "", "sidebar-name");
                    Text(row, "", "sidebar-value");
                    icons.AttachTooltip(row,alignRight:true);
                }
                var job = jobs[i];
                var entry = rows[i];
                entry.userData = job.Target;
                var icon = entry.Q<Image>();
                if (!Equals(icon.userData,job.Icon))
                {
                    icon.vectorImage = Resources.Load<VectorImage>(job.Icon);
                    icon.userData = job.Icon;
                }
                entry.Q<Label>(className:"sidebar-name").text = job.Name;
                entry.Q<Label>(className:"sidebar-value").text = $"{Math.Floor(Math.Clamp(job.Progress,0,1) * 100 + 1e-8):0}%";
                entry.tooltip = job.Name + (job.Port == null ? "" : job.Port >= 0
                    ? " · " + world.Ports[job.Port.Value].DisplayName : L(" · At sea")) + "\n" + job.Status;
            }
            while (rows.childCount > jobs.Count) rows.RemoveAt(rows.childCount - 1);
        }

        (string location, string formation, string status) ShipPosting(Hull h)
        {
            var division = world.Divisions.Find(d => d.Id == h.Division);
            var fleet = world.Fleets.Find(f => f.Id == division?.Fleet);
            string formation = h.BuildDaysLeft > 0 ? L("Under construction") : division == null ? L("Unassigned ship")
                : fleet == null ? division.DisplayName : fleet.DisplayName + " / " + division.DisplayName;
            string status = h.Ready ? L("In service") : world.ShipWorkStatus(h);
            if (h.Port >= 0) return (world.Ports[h.Port].DisplayName, formation, status);
            var trip = world.Trips.Find(t => !t.Army && !t.SingleRegiment && t.Country == h.Country &&
                t.Unit == (t.WholeFleet ? fleet?.Id : t.IndependentShip ? h.Id : h.Division));
            return (trip == null ? L("At sea") : F($"At sea · {world.Ports[trip.Origin].DisplayName} → {world.Ports[trip.Destination].DisplayName}"), formation, status);
        }

        string FleetShipLabel(Hull ship) =>
            F($"{ship.Name} · {world.Tons(ship):N0} t · {world.Spec(ship).speedKnots:0.##} kn");

        void ShipDetail(Hull ship, bool editCaptain = false)
        {
            var panel = OpenDialog(ship.Name, nested: true);
            panel.AddToClassList("vessel-dossier");
            ShowVessel(panel, catalog.Designs[ship.Design], ship, editCaptain);
        }

        void ShowUnlockedDesigns(VisualElement panel, CampaignNotice notice)
        {
            panel.AddToClassList("vessel-dossier");
            var ids = notice.UnlockedDesigns;
            var tabs = Row(panel);
            tabs.style.flexWrap = Wrap.Wrap;
            var content = new VisualElement();
            content.style.minHeight = 0;
            panel.Add(content);
            int current = -1;
            if (ids.Count > 1)
                foreach (int id in ids)
                    Button(tabs, catalog.Designs[id].Specification.name.GetShortName(), () => Show(id)).userData = id;
            Show(ids[0]);

            void Show(int id)
            {
                if (id == current) return;
                current = id;
                foreach (var tab in tabs.Children())
                    tab.EnableInClassList("command-selected", (int)tab.userData == id);
                content.Clear(); // Detaching the old preview releases its camera, texture and mesh.
                ShowVessel(content, catalog.Designs[id], null);
            }
        }

        void ShowVessel(VisualElement panel, WorldShipDesign design, Hull ship, bool editCaptain = false)
        {
            var spec = design.Specification;
            int country = ship?.Country ?? world.Player;
            var header = Row(panel);
            header.Add(Flag(world.Nations[country]));
            Text(header, $"{spec.name.GetShortName()} · {ShipClass.GetAcronymFor(spec.type)} · {spec.referenceYear}", "option-name");
            var scroll = new ScrollView();
            scroll.AddToClassList("option-list");
            panel.Add(scroll);
            var columns = Row(scroll);
            columns.AddToClassList("vessel-columns");
            var overview = new VisualElement();
            overview.AddToClassList("vessel-overview");
            columns.Add(overview);
            ShipModel(overview, spec, country, ship == null ? world.DesignPaint(country, spec) : world.PaintFor(ship));
            Text(overview, L("Drag to rotate · Scroll to zoom"), "muted");
            Button(overview, F($"{spec.name.GetShortName()} class · View design"), () => ShipClassDetail(design, country)).name = "viewShipClass";
            Stat(overview, L("Displacement"), F($"{spec.displacementTons:N0} t"));
            Stat(overview, L("Design speed"), F($"{spec.speedKnots:0.##} kn"));
            if (ship != null && world.RetiredShips.Contains(ship))
                Text(overview, L("Out of service"), "section-title");
            else if (ship != null)
            {
                Stat(overview, L("Crew"), F($"{ship.Crew:N0}/{ship.Complement:N0} ({ship.CrewRatio:P0})"));
                var posting = ShipPosting(ship);
                Text(overview, world.Nations[country].DisplayName, "section-title");
                Text(overview, $"{posting.location} · {posting.status}");
                Text(overview, posting.formation);
                if (editCaptain && ship.Country == world.Player)
                    Post(L("Captain"), Duty.Captain, ship.Id, host: overview);
                else
                    Text(overview, L("Captain · ") + (world.Assigned(Duty.Captain, ship.Id)?.Name ?? L("Vacant")));
                Text(overview, F($"Damage · {ship.Damage:P1}     Ship points · {design.Points:N0}"));
            }
            if (ship != null)
            {
                var history = Text(scroll, L("Combat history"), "section-title");
                if (ship.History.Count > 0)
                    Button(overview, L("Combat history") + $" · {ship.History.Count}", () => scroll.ScrollTo(history));
                if (ship.History.Count == 0) Text(scroll, L("No recorded engagements."), "muted");
                for (int i = ship.History.Count - 1; i >= 0; i--)
                    Text(scroll, ship.History[i], "officer-action");
            }
            var stats = new VisualElement();
            stats.AddToClassList("vessel-specs");
            columns.Add(stats);
            Text(stats, L("Armament"), "section-title");
            foreach (var battery in spec.batteryRecords)
            {
                int count = battery.mountLocationRecords.Sum(m => m.barrels);
                if (count > 0)
                    Stat(stats, battery.name.GetShortName(), $"{battery.shellSizeInch:0.###}″ × {count}");
            }
            for (int i = 0; i < spec.rapidFireBatteryRecords.Count; i++)
            {
                var rf = spec.rapidFireBatteryRecords[i];
                int count = rf.barrelsLevelPort.FirstOrDefault() + rf.barrelsLevelStarboard.FirstOrDefault();
                if (count > 0) Stat(stats, $"RF{i + 1} · {rf.name.GetShortName()}", $"× {count}");
            }
            int tubes = spec.torpedoSector.mountLocationRecords.Sum(m => m.barrels);
            if (tubes > 0) Stat(stats, L("Torpedo tubes"), $"× {tubes}");
            Text(stats, L("Armor thickness"), "section-title");
            bool armored = false;
            foreach (ArmorLocation loc in Enum.GetValues(typeof(ArmorLocation)))
            {
                if (loc == ArmorLocation.Ineffective) continue;
                double inches = spec.armorRating.GetRecord(loc).actualInch;
                if (inches <= 0) continue;
                armored = true;
                Stat(stats, NavalText.Instance.GetEnum(loc), $"{inches:0.###}″");
            }
            if (!armored) Text(stats, L("Unarmored"), "muted");

            static void Stat(VisualElement parent, string label, string value)
            {
                var row = Row(parent);
                row.AddToClassList("vessel-stat");
                Text(row, label, "vessel-stat-name");
                Text(row, value, "vessel-stat-value");
            }
        }

        void ShipModel(VisualElement panel, ShipClass spec, int country, ShipPaintScheme scheme)
        {
            var image = new Image { name = "shipModel", scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("ship-model");
            panel.Add(image);
            Mesh MakeMesh() => NavalWorld.BuildShipModel(spec, scheme, world.Date.Year, world.PaintCountry(country));
            var mesh = MakeMesh();
            var paint = new Material(Resources.Load<Shader>("Naval/ShipyardPreview"));
            var stage = new GameObject("Campaign vessel inspection", typeof(MeshFilter), typeof(MeshRenderer));
            stage.layer = NavalWorld.PreviewLayer;
            stage.transform.position = new Vector3(0, -20000, 0);
            var filter = stage.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            void RepaintShip()
            {
                Destroy(mesh);
                mesh = MakeMesh();
                filter.sharedMesh = mesh;
            }
            NavalPaintPreferences.Changed += RepaintShip;
            stage.GetComponent<MeshRenderer>().sharedMaterial = paint;
            var camera = new GameObject("Vessel inspection camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.cullingMask = 1 << stage.layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.075f, .13f, .15f);
            camera.orthographic = true;
            var texture = new RenderTexture(960, 420, 24);
            camera.targetTexture = texture;
            image.image = texture;
            float yaw = 66, zoom = 1;
            float radius = Mathf.Max(1, mesh.bounds.extents.magnitude);
            void Pose()
            {
                var center = stage.transform.TransformPoint(mesh.bounds.center);
                camera.transform.position = center + Quaternion.Euler(-18, yaw, 0) * Vector3.forward * (3 * radius);
                camera.transform.LookAt(center);
                camera.orthographicSize = radius * .65f * zoom;
                camera.farClipPlane = 5 * radius;
            }
            Pose();
            image.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) image.CapturePointer(e.pointerId); });
            image.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!image.HasPointerCapture(e.pointerId)) return;
                yaw += e.deltaPosition.x * .5f;
                Pose();
            });
            image.RegisterCallback<PointerUpEvent>(e => { if (image.HasPointerCapture(e.pointerId)) image.ReleasePointer(e.pointerId); });
            image.RegisterCallback<WheelEvent>(e =>
            {
                zoom = Mathf.Clamp(zoom * Mathf.Exp(e.delta.y * .055f), .5f, 2f);
                Pose();
                e.StopPropagation();
            });
            image.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                NavalPaintPreferences.Changed -= RepaintShip;
                stage.SetActive(false);
                image.image = null;
                camera.targetTexture = null;
                texture.Release();
                Destroy(texture);
                Destroy(stage);
                Destroy(mesh);
                Destroy(paint);
            });
        }

        void ShipClassDetail(WorldShipDesign design, int country)
        {
            var panel = OpenDialog(design.Specification.name.GetShortName(), nested: true);
            var dialog = modal;
            Scene inspection = default;
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "ShipClassEditor" || mode != LoadSceneMode.Additive) return;
                SceneManager.sceneLoaded -= Loaded;
                inspection = scene;
                if (dialog.panel == null)
                {
                    SceneManager.UnloadSceneAsync(scene);
                    return;
                }
                var editor = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<ShipyardController>()).Single();
                editor.Inspect(design.Specification, GetComponent<UIDocument>().panelSettings.sortingOrder + 1, () =>
                {
                    if (modal == dialog) CloseDialog();
                }, design.CatalogId, world.Date.Year, world.PaintCountry(country));
            }
            panel.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (inspection.IsValid() && inspection.isLoaded)
                    SceneManager.UnloadSceneAsync(inspection);
            });
            SceneManager.sceneLoaded += Loaded;
            try { SceneManager.LoadSceneAsync("ShipClassEditor", LoadSceneMode.Additive); }
            catch
            {
                SceneManager.sceneLoaded -= Loaded;
                CloseDialog();
                throw;
            }
        }

        Button OrderIcon(VisualElement parent, string icon, string hint, Action action)
        {
            var button = Button(parent, "", action);
            button.tooltip = hint;
            icons.Attach(button, icon);
            button.AddToClassList("order-action");
            return button;
        }

        void ShipOrders(ChartPort port)
        {
            var panel = OpenDialog(L("Order a warship at ") + port.DisplayName);
            var search = new TextField(L("Find class or type"));
            panel.Add(search);
            var list = new ScrollView { name = "shipOrders" };
            list.AddToClassList("option-list");
            panel.Add(list);
            void Fill()
            {
                list.Clear();
                var designs = Nation.Designs.Select(id => catalog.Designs[id])
                    .OrderByDescending(d => Nation.FavoriteDesigns.Contains(d.Id))
                    .ThenByDescending(d => d.Specification.referenceYear)
                    .ThenBy(d => d.Specification.name.GetShortName(), StringComparer.OrdinalIgnoreCase);
                foreach (var design in designs)
                {
                    var spec = design.Specification;
                    string title = spec.name.GetShortName();
                    int days = world.BuildDays(NationalState.BaseBuildDays(spec.displacementTons), port.Owner);
                    string summary = F($"{title} · {ShipClass.GetAcronymFor(spec.type)} {spec.referenceYear} · {spec.displacementTons:N0} t");
                    var query = search.value?.Trim() ?? "";
                    if ((summary + " " + spec.type).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        !ShipyardController.MatchesClassName(spec, design.CatalogId, query))
                        continue;
                    var row = Row(list);
                    row.AddToClassList("ship-order-row");
                    var details = Button(row, "", () => ShipClassDetail(design, world.Player));
                    details.userData = design.Id;
                    details.AddToClassList("order-design");
                    Text(details, summary, "option-name");
                    Text(details, F($"{days} days · Due {world.Date.AddDays(days):yyyy-MM-dd}"), "muted");
                    var actions = new VisualElement();
                    row.Add(actions);
                    OrderIcon(actions, "order-wrench", L("Build at ") + port.DisplayName, () =>
                    {
                        if (world.BuildShip(port.Id, design.Id) == null)
                            Toast(!world.ShipRoom(world.Player,spec.displacementTons,true) ? L("The naval treaty limit prevents this order.") : L("Insufficient funds or reserve manpower."));
                        else Refresh();
                    }).AddToClassList("order-build");
                    bool starred = Nation.FavoriteDesigns.Contains(design.Id);
                    var star = OrderIcon(actions, "order-star", starred ? L("Remove from favorites") : L("Add to favorites"), () =>
                    {
                        if (!Nation.FavoriteDesigns.Remove(design.Id)) Nation.FavoriteDesigns.Add(design.Id);
                        Fill();
                    });
                    star.EnableInClassList("command-selected", starred);
                }
                if (list.contentContainer.childCount == 0) Text(list, L("No matching designs."), "muted");
            }
            search.RegisterValueChangedCallback(_ => Fill());
            Fill();
            search.Focus();
        }
    }
}
