using NavalCombat.Unity;
using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Campaign3
{
    internal enum PortShipActivity { Building, Repairing, Unassigned, Bombardment }

    internal sealed class CampaignAtlas : VisualElement
    {
        static readonly Color GridInk = new(.77f, .85f, .79f, .20f), Gold = new(1, .85f, .46f);
        readonly CoastalDetail detail;
        PortSeaRegions regions;
        public bool RegionsVisible { get; private set; }
        public bool NeighborsVisible { get; private set; }
        readonly VisualElement overlay = new();
        readonly VisualElement activityLayer = new() { pickingMode = PickingMode.Ignore };
        readonly Dictionary<ChartPort, VisualElement> activityRows = new();
        readonly VectorImage shipbuilding = Resources.Load<VectorImage>("Campaign3/Shipbuilding"),
            shipRepair = Resources.Load<VectorImage>("Naval/HudIcons/order-wrench"),
            unassignedShip = Resources.Load<VectorImage>("Naval/HudIcons/national-fleet"),
            bombardment = Resources.Load<VectorImage>("Campaign3/CoastalBombardment");
        readonly VisualElement encounterLayer = new() { pickingMode = PickingMode.Ignore };
        readonly List<(VisualElement card, VisualElement fill, VisualElement forces, ChartPort port, bool land, Label title)> encounters = new();
        readonly VectorImage seaControl = Resources.Load<VectorImage>("Campaign3/SeaControl");
        readonly List<Vector2> encounterAnchors = new();
        readonly List<Rect> landCards = new();
        readonly HashSet<int> contestedPorts = new();
        readonly List<Label> labels = new();
        readonly List<Rect> occupied = new();
        NationalState state;
        ChartPort selected;
        
        Vector2 center = new(25, 15), pointer;
        bool pointerInside;
        readonly MapPointerDrag drag = new();
        readonly KeyboardZoom keyboardZoom = new();
        ChartPort pendingOrder;
        float zoom = 1;
        float Unit => Mathf.Max(1, contentRect.width / 360f) * zoom;
        public event Action<ChartPort> PortPicked;
        public event Action<ChartPort, PortShipActivity> PortActivityPicked;
        public event Action<ChartPort> PortOrdered;
        public event Action<Transit> TransitPicked;
        public event Action<ChartPort, Landing> ProgressPicked;
        public event Action<VisualElement> TooltipCreated;



        public CampaignAtlas(Texture2D texture)
        {
            name = "atlas";
            detail = new CoastalDetail(ContentFiles.Current, texture);
            style.position = Position.Absolute;
            style.left = style.top = style.right = style.bottom = 0;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = (Color)new Color32(25, 46, 55, 255);
            Add(detail);
            overlay.StretchToParentSize();
            overlay.pickingMode = PickingMode.Ignore;
            overlay.generateVisualContent += Draw;
            Add(overlay);
            activityLayer.StretchToParentSize();
            Add(activityLayer);
            encounterLayer.StretchToParentSize();
            Add(encounterLayer);
            RegisterCallback<GeometryChangedEvent>(_ => Refresh());
            RegisterCallback<PointerMoveEvent>(e =>
            {
                Vector2 next = e.localPosition;
                if (drag.Move(e, out var delta))
                {
                    center += new Vector2(-delta.x, delta.y) / Unit;
                    Refresh();
                }
                pointer = next;
                pointerInside = contentRect.Contains(next);
            });
            RegisterCallback<PointerLeaveEvent>(_ => pointerInside = false);
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (!drag.Tracks(e.pointerId)) return;
                var order = pendingOrder;
                pendingOrder = null;
                if (drag.EndWithRightClick(e) && order != null) PortOrdered?.Invoke(order);
            });
            RegisterCallback<PointerCancelEvent>(e => { if (drag.Tracks(e.pointerId)) CancelPan(); });
            RegisterCallback<PointerCaptureOutEvent>(e => { if (drag.Tracks(e.pointerId)) CancelPan(); });
            RegisterCallback<WheelEvent>(e =>
            {
                ZoomAt(e.localMousePosition, e.delta.y);
                e.StopPropagation();
            });
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (state == null || drag.Active) return;
                if (e.button == 2)
                {
                    BeginMapGesture(e);
                    return;
                }
                if (e.button == 0 || e.button == 1)
                {
                    var position = e.localPosition;
                    ChartPort activityPort = null;
                    if (e.target is Image image && image.userData is ValueTuple<ChartPort, PortShipActivity> activity)
                    {
                        activityPort = activity.Item1;
                        if (e.button == 0)
                        {
                            e.StopPropagation();
                            PortActivityPicked?.Invoke(activityPort, activity.Item2);
                            return;
                        }
                    }
                    if (activityPort == null && e.button == 0 && state.Player >= 0)
                    {
                        if (e.target is VisualElement card && card.ClassListContains("encounter-card"))
                        {
                            var mark = encounters.Find(m => m.card == card);
                            if (mark.port != null)
                            {
                                e.StopPropagation();
                                ProgressPicked?.Invoke(mark.port, card.userData as Landing);
                                return;
                            }
                        }
                        var trip = state.Trips.Where(t => t.Country == state.Player)
                            .OrderBy(t => (Project(t.Position) - (Vector2)position).sqrMagnitude).FirstOrDefault();
                        if (trip != null && Vector2.Distance(Project(trip.Position), position) < 9)
                        {
                            TransitPicked?.Invoke(trip);
                            return;
                        }
                    }
                    var port = activityPort ?? state.Ports.OrderBy(p => (Project(p.Location) - (Vector2)position).sqrMagnitude)
                        .FirstOrDefault(p => FlagRect(Project(p.Location)).Contains(position));
                    if (port == null)
                    {
                        port = labels.FirstOrDefault(l => l.style.display.value == DisplayStyle.Flex
                            && l.worldBound.Contains(e.position))?.userData as ChartPort;
                    }
                    if (e.button == 1)
                    {
                        BeginMapGesture(e, state.Player >= 0 ? port : null);
                        return;
                    }
                    if (port == null && state.Player >= 0)
                        port = state.RegionAt(Unproject(position));
                    if (port != null)
                        PortPicked?.Invoke(port);
                }
            });
        }

        public void Bind(NationalState world)
        {
            CancelPan();
            activityLayer.Clear();
            activityRows.Clear();
            state = world;
            if (world == null)
            {
                selected = null;
                encounterLayer.Clear();
                encounters.Clear();
                contestedPorts.Clear();
                Refresh();
                return;
            }
            world.RefreshPortForces();
            RefreshEncounters(Array.Empty<NationalState.NavalPreview>());
            Focus(state.Ports.FirstOrDefault(p => p.Owner == state.Player) ?? state.Ports[0]);
        }
        public void Focus(ChartPort port, float leftInset = 0)
        {
            center = port.Location;
            zoom = Mathf.Max(zoom, 5);
            if (leftInset > 0) center.x -= leftInset * .5f / Unit;
            Select(port);
        }
        internal void FrameExercise(ChartPort south, ChartPort north, float leftInset)
        {
            // A scheduled callback can run before the inspector has a layout.
            if (!(leftInset > 0 && contentRect.width > leftInset && contentRect.height > 0)) return;
            // Fit the entire crossing between the inspector and the right-hand queues.
            float span = north.Location.y - south.Location.y;
            float pixels = Mathf.Min(contentRect.height * .48f / span, (contentRect.width - leftInset) / 8f);
            zoom = Mathf.Clamp(pixels / Mathf.Max(1, contentRect.width / 360f), 5, 40);
            center = (south.Location + north.Location) * .5f;
            center.x -= (leftInset - 110) * .5f / Unit;
            Refresh();
        }

        internal bool OverPortLabel(ChartPort port, Vector2 point) =>
            labels.Any(label => label.userData == port && label.style.display.value == DisplayStyle.Flex
                && label.worldBound.Contains(point));

        internal Rect FlagBounds(ChartPort port) => this.LocalToWorld(FlagRect(Project(port.Location)));

        internal VisualElement EncounterCard(ChartPort port, bool land)
        {
            foreach (var mark in encounters)
                if (mark.port == port && mark.land == land && mark.card.style.display.value != DisplayStyle.None)
                    return mark.card;
            return null;
        }

        public void FocusPosition(Vector2 position)
        {
            center = position;
            zoom = Mathf.Max(zoom, 5);
            Refresh();
        }
        public void Select(ChartPort port) { selected = port; Refresh(); }

        public void ToggleNeighbors()
        {
            NeighborsVisible = !NeighborsVisible;
            overlay.MarkDirtyRepaint();
        }

        public void ToggleRegions()
        {
            regions ??= new PortSeaRegions(ContentFiles.Current.Bytes("Geography/PortRegions.bytes"));
            RegionsVisible = !RegionsVisible;
            overlay.MarkDirtyRepaint();
        }

        internal void BeginMapGesture(PointerDownEvent e, ChartPort order = null)
        {
            if (drag.Active) return;
            if (e.button == 1 && !RightDragPreference.Enabled)
            {
                e.StopPropagation();
                if (order != null) PortOrdered?.Invoke(order);
                return;
            }
            pendingOrder = order;
            drag.Begin(this, e);
        }

        internal void CancelPan()
        {
            pendingOrder = null;
            drag.Cancel();
        }

        internal static Vector2 KeyboardPan()
        {
            var keys = Keyboard.current;
            if (keys == null) return Vector2.zero;
            int right = keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1 : 0;
            int left = keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1 : 0;
            int up = keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1 : 0;
            int down = keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1 : 0;
            return new Vector2(right - left, up - down);
        }

        void ZoomAt(Vector2 at, float deltaY)
        {
            var anchor = Unproject(at);
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-deltaY * .075f), 1, 96);
            var after = Unproject(at);
            center += new Vector2(WorldSeaChart.Delta(after.x, anchor.x), anchor.y - after.y);
            Refresh();
        }

        internal void ReadZoomKeys()
        {
            if (state != null && keyboardZoom.TryRead(this, out var deltaY))
                ZoomAt(pointerInside ? pointer : contentRect.center, deltaY);
        }

        public void PanCamera(float seconds)
        {
            if (state == null || drag.Active) return;
            ReadZoomKeys();
            Vector2 direction = KeyboardPan();
            if (pointerInside && direction == Vector2.zero)
            {
                var size = contentRect.size;
                const float edge = 26;
                float Edge(float pos, float extent) => Mathf.Clamp01((pos - extent + edge) / edge) - Mathf.Clamp01((edge - pos) / edge);
                direction = new Vector2(Edge(pointer.x, size.x), -Edge(pointer.y, size.y));
            }
            if (direction.sqrMagnitude < .001f) return;
            center += Vector2.ClampMagnitude(direction, 1) * (520 * seconds / Unit);
            Refresh();
        }

        Vector2 Project(Vector2 geo) => contentRect.center + new Vector2(WorldSeaChart.Delta(center.x, geo.x), center.y - geo.y) * Unit;
        Vector2 Unproject(Vector2 point)
        {
            var delta = (point - contentRect.center) / Unit;
            return new Vector2(WorldSeaChart.Wrap(center.x + delta.x), center.y - delta.y);
        }

        public void Refresh()
        {
            if (!(contentRect.width > 0 && contentRect.height > 0)) return;
            float halfLat = Mathf.Min(90, contentRect.height / (2 * Unit));
            center = new Vector2(WorldSeaChart.Wrap(center.x), Mathf.Clamp(center.y, -90 + halfLat, 90 - halfLat));
            detail.SetView(center, Unit, contentRect, zoom);
            overlay.MarkDirtyRepaint();
            UpdateLabels();
            PositionPortActivity();
            PositionEncounters();
        }

        void RefreshPortActivity()
        {
            foreach (var port in state.Ports)
            {
                var counts = port.ShipActivity;
                bool underFire = state.Player >= 0 && state.BombardmentIntensity(port, port.Owner) > 0;
                if (state.Player < 0 || (counts == default && !underFire))
                {
                    if (activityRows.Remove(port, out var old)) old.RemoveFromHierarchy();
                    continue;
                }
                if (!activityRows.TryGetValue(port, out var row))
                {
                    row = new VisualElement { pickingMode = PickingMode.Ignore };
                    row.AddToClassList("port-activity");
                    activityRows.Add(port, row);
                    activityLayer.Add(row);
                    void Icon(VectorImage vector, string kind, PortShipActivity activity)
                    {
                        var icon = new Image { vectorImage = vector, userData = (port, activity) };
                        icon.AddToClassList(kind);
                        row.Add(icon);
                        TooltipCreated?.Invoke(icon);
                    }
                    Icon(shipbuilding, "building", PortShipActivity.Building);
                    Icon(shipRepair, "repairing", PortShipActivity.Repairing);
                    Icon(unassignedShip, "unassigned", PortShipActivity.Unassigned);
                    Icon(bombardment, "bombardment", PortShipActivity.Bombardment);
                }
                void UpdateIcon(int index, int count, string description)
                {
                    var icon = row[index];
                    icon.style.display = count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                    if (count > 0) icon.tooltip = $"{port.DisplayName} · {L(description)} · {count}";
                }
                UpdateIcon(0, counts.building, "Under construction");
                UpdateIcon(1, counts.repairing, "Under repair");
                UpdateIcon(2, counts.unassigned, "Unassigned Ships");
                var warning = row[(int)PortShipActivity.Bombardment];
                warning.style.display = underFire ? DisplayStyle.Flex : DisplayStyle.None;
                if (underFire)
                    warning.tooltip = port.DisplayName + " · " + port.BombardmentDuration;
            }
            PositionPortActivity();
        }

        void PositionPortActivity()
        {
            foreach (var (port, row) in activityRows)
            {
                var at = Project(port.Location);
                row.style.display = contentRect.Contains(at) ? DisplayStyle.Flex : DisplayStyle.None;
                var flag = FlagRect(at);
                row.style.left = flag.xMin;
                row.style.top = flag.yMin - 18;
            }
        }

        sealed class MapFlag : VisualElement
        {
            ChartNation nation;

            public MapFlag()
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("national-flag");
                generateVisualContent += ctx => DrawFlag(ctx, contentRect, nation);
            }

            public void Bind(ChartNation country)
            {
                if (country == nation) return;
                nation = country;
                MarkDirtyRepaint();
            }
        }

        sealed class LandRow : VisualElement
        {
            public readonly MapFlag Friendly = new(), Enemy = new();
            public readonly Label Ratio = new() { pickingMode = PickingMode.Ignore };

            public LandRow()
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("land-strength");
                Add(Friendly);
                Add(Ratio);
                Add(Enemy);
            }
        }

        sealed class ForceRow : VisualElement
        {
            public readonly MapFlag Flag = new();
            public readonly Label Tons, Control, Share, Ships;

            public ForceRow(VectorImage icon)
            {
                pickingMode = PickingMode.Ignore;
                AddToClassList("encounter-force");
                Add(Flag);
                Tons = Column("force-tons");
                Add(new Image { vectorImage = icon, pickingMode = PickingMode.Ignore });
                Control = Column("force-control");
                Share = Column("force-share");
                Ships = Column("force-ships");
            }

            Label Column(string css)
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList(css);
                Add(label);
                return label;
            }
        }

        internal void UpdateForces(VisualElement container, NationalState.NavalPreview preview)
        {
            int count = preview.Forces.Count;
            while (container.childCount > count) container.RemoveAt(container.childCount - 1);
            for (int i = 0; i < count; i++)
            {
                var force = preview.Forces[i];
                if (i == container.childCount) container.Add(new ForceRow(seaControl));
                var line = (ForceRow)container[i];
                line.Flag.Bind(force.nation);
                line.Tons.text = CompactTons(force.tons);
                line.Control.text = CompactNumber(force.control);
                line.Share.text = force.share.ToString("0.#%", Culture);
                line.Ships.text = force.ships;
            }
        }

        public void RefreshEncounters(IReadOnlyList<NationalState.NavalPreview> previews,
            IReadOnlyDictionary<Landing, string> landStrength = null)
        {
            RefreshPortActivity();
            int used = 0;
            contestedPorts.Clear();
            foreach (var landing in state.Landings)
            {
                contestedPorts.Add(landing.Port);
                var port = state.Ports[landing.Port];
                if (landStrength != null && landStrength.ContainsKey(landing))
                    SetMarker(port, landing, null);
            }
            foreach (var preview in previews)
                SetMarker(preview.Port, null, preview);
            while (encounters.Count > used)
            {
                encounters[^1].card.RemoveFromHierarchy();
                encounters.RemoveAt(encounters.Count - 1);
            }

            void SetMarker(ChartPort port, Landing landing, NationalState.NavalPreview preview)
            {
                bool land = landing != null;
                if (used == encounters.Count)
                {
                    var card = new VisualElement { tooltip = L("View battle forecast") };
                    card.AddToClassList("encounter-card");
                    encounterLayer.Add(card);
                    var track = new VisualElement { pickingMode = PickingMode.Ignore };
                    track.AddToClassList("encounter-track");
                    card.Add(track);
                    var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                    fill.AddToClassList("encounter-fill");
                    track.Add(fill);
                    var midpoint = new VisualElement { pickingMode = PickingMode.Ignore };
                    midpoint.AddToClassList("land-midpoint");
                    track.Add(midpoint);
                    TooltipCreated?.Invoke(card);
                    var title = new Label { pickingMode = PickingMode.Ignore };
                    title.AddToClassList("encounter-title");
                    card.Add(title);
                    var forces = new VisualElement { pickingMode = PickingMode.Ignore };
                    card.Add(forces);
                    card.RegisterCallback<GeometryChangedEvent>(e =>
                    {
                        if ((e.newRect.size - e.oldRect.size).sqrMagnitude > .25f)
                            encounterLayer.schedule.Execute(PositionEncounters);
                    });
                    encounters.Add((card, fill, forces, port, land, title));
                }
                var mark = encounters[used];
                if (land != mark.land) mark.forces.Clear();
                mark.port = port;
                mark.land = land;
                mark.card.userData = landing;
                mark.card.EnableInClassList("land-battle", land);
                double progress = port.EncounterProgress;
                mark.title.text = land
                    ? $"{port.DisplayName} · {L("Land battle")} · {F($"Day {landing.Days}")}"
                    : $"{port.DisplayName} · {progress:0.#}%";
                string caption = land ? state.Nations[landing.Attacker].DisplayName + " → " + port.Nation.DisplayName
                    : preview.Description;
                if (land)
                {
                    if (mark.forces.childCount == 0) mark.forces.Add(new LandRow());
                    var row = (LandRow)mark.forces[0];
                    row.Friendly.Bind(state.Nations[state.Player]);
                    row.Enemy.Bind(landing.Attacker == state.Player ? port.Nation : state.Nations[landing.Attacker]);
                    row.Ratio.text = landStrength[landing];
                    caption += "\n" + L("Frontline and reserve firepower (ours : theirs)") + " · " + row.Ratio.text;
                }
                else UpdateForces(mark.forces, preview);
                mark.card.tooltip = caption + "\n" + L("View battle forecast");
                mark.fill.parent.style.display = land ? DisplayStyle.None : DisplayStyle.Flex;
                if (!land) mark.fill.style.width = Length.Percent((float)progress);
                encounters[used++] = mark;
            }
        }

        void PositionEncounters()
        {
            if (encounters.Count == 0) return;
            encounterAnchors.Clear();
            landCards.Clear();
            foreach (var mark in encounters)
                encounterAnchors.Add(Project(mark.land ? mark.port.Location : mark.port.RegionCenter));
            for (int i = 0; i < encounters.Count; i++)
            {
                var mark = encounters[i];
                var at = encounterAnchors[i];
                bool visible = contentRect.Contains(at);
                mark.card.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                // Crowded markers keep their port, percentage and track. Full forces
                // remain available on hover and return as the player zooms in.
                int nearby = 0;
                foreach (var other in encounterAnchors)
                    if (Mathf.Abs(at.x - other.x) < 245 && Mathf.Abs(at.y - other.y) < 110
                        && ++nearby == 3) break;
                mark.forces.style.display = !mark.land && nearby >= 3 ? DisplayStyle.None : DisplayStyle.Flex;
                var size = mark.card.layout.size;
                if (!(size.x > 0 && size.y > 0)) size = new Vector2(225, 66);
                float left = Mathf.Clamp(at.x - size.x / 2, 0, Mathf.Max(0, contentRect.width - size.x));
                float top = at.y;
                if (mark.land)
                {
                    // Allow room for the garrison count and nearby port names below the flag.
                    top += 8;
                    var area = new Rect(left, top, size.x, size.y);
                    foreach (var label in occupied)
                        if (area.Overlaps(label)) top = Mathf.Max(top, label.yMax + 4);
                    if (top + size.y > contentRect.height) top = at.y - size.y - 24;
                }
                // Land battles are laid out first. Keep their flags and ratios clear of later cards.
                var bounds = new Rect(left, Mathf.Clamp(top, 0, Mathf.Max(0, contentRect.height - size.y)), size.x, size.y);
                foreach (var land in landCards)
                {
                    if (!bounds.Overlaps(land)) continue;
                    float below = land.yMax + 5;
                    float above = land.yMin - size.y - 5;
                    if (below + size.y <= contentRect.height && (above < 0 || below - bounds.y <= bounds.y - above))
                        bounds.y = below;
                    else if (above >= 0) bounds.y = above;
                }
                if (mark.land) landCards.Add(bounds);
                mark.card.style.left = bounds.x;
                mark.card.style.top = bounds.y;
            }
        }

        void UpdateLabels()
        {
            occupied.Clear();
            int used = 0;
            if (state != null)
            {
                LabelPort(selected);
                if (zoom >= 2.5f)
                    foreach (var p in state.Ports) if (p != selected) LabelPort(p);
            }
            for (int i = used; i < labels.Count; i++) labels[i].style.display = DisplayStyle.None;
            void LabelPort(ChartPort port)
            {
                if (port == null) return;
                var pos = Project(port.Location);
                if (!contentRect.Contains(pos)) return;
                var flag = FlagRect(pos);
                string portName = port.DisplayName;
                float nameWidth = 0;
                foreach (char ch in portName)
                    nameWidth += ch >= 0x3000 ? 14f : 7.6f;
                double tons = port.StationedFleet.tons;
                string forces = "";
                if (port.StationedFleet.ships > 0)
                    forces = tons >= 1000 ? $"{tons / 1000:0.#}k" : $"{tons:0}";
                if (port.StationedRegiments > 0)
                    forces += (forces.Length > 0 ? ", " : "") + port.StationedRegiments + "R";
                var box = new Rect(flag.xMax + 4, flag.center.y - 9,
                    Mathf.Max(nameWidth, forces.Length * 7.6f) + 10, forces.Length > 0 ? 36 : 19);
                foreach (var r in occupied) if (r.Overlaps(box)) return;
                occupied.Add(box);
                if (used == labels.Count)
                {
                    var created = new Label { pickingMode = PickingMode.Ignore };
                    created.AddToClassList("chart-label"); Add(created); labels.Add(created);
                }
                var label = labels[used++];
                label.userData = port;
                label.EnableInClassList("selected-port", port == selected);
                label.text = forces.Length > 0 ? portName + "\n" + forces : portName;
                label.style.left = box.x; label.style.top = box.y;
                label.style.display = DisplayStyle.Flex;
            }
        }

        static void Line(Painter2D pen, Vector2 a, Vector2 b)
        { pen.BeginPath(); pen.MoveTo(a); pen.LineTo(b); pen.Stroke(); }

        Rect FlagRect(Vector2 anchor)
        {
            float w = Mathf.Clamp(11 + zoom, 12, 25);
            return new Rect(anchor.x - w * .5f, anchor.y - w * .62f, w, w * .62f);
        }

        static void Rectangle(Painter2D pen, Rect r)
        {
            pen.BeginPath(); pen.MoveTo(r.min); pen.LineTo(new Vector2(r.xMax, r.yMin));
            pen.LineTo(r.max); pen.LineTo(new Vector2(r.xMin, r.yMax)); pen.ClosePath();
        }

        internal static void DrawFlag(MeshGenerationContext ctx, Rect r, ChartNation nation)
        {
            if (!string.IsNullOrEmpty(nation.HistoricalFlag))
            {
                HistoricalFlags.Draw(ctx, r, nation.HistoricalFlag);
                return;
            }
            var pen = ctx.painter2D;
            void Band(float x, float y, float w, float h, Color color)
            {
                pen.fillColor = color;
                Rectangle(pen, new Rect(r.x + x * r.width, r.y + y * r.height, w * r.width, h * r.height));
                pen.Fill();
            }
            Color light = new Color32(241, 229, 190, 255);
            Band(0, 0, 1, 1, nation.Color);
            switch (nation.FlagPattern)
            {
                case 0: Band(0, .33f, 1, .34f, light); Band(0, .67f, 1, .33f, nation.Secondary); break;
                case 1: Band(.33f, 0, .34f, 1, light); Band(.67f, 0, .33f, 1, nation.Secondary); break;
                case 2: Band(.29f, 0, .16f, 1, light); Band(0, .41f, 1, .18f, light); break;
                case 3: Band(0, .5f, 1, .5f, nation.Secondary); Band(0, 0, .4f, .5f, light); break;
                case 4: Band(0, .2f, 1, .6f, light); Band(0, .35f, 1, .3f, nation.Secondary); break;
                default:
                    pen.fillColor = light; pen.BeginPath(); pen.Arc(r.center, r.height * .29f, 0, 360); pen.Fill(); break;
            }
        }

        void MapLine(Painter2D pen, Vector2 a, Vector2 b)
        {
            var from = Project(a);
            var to = from + new Vector2(WorldSeaChart.Delta(a.x, b.x), a.y - b.y) * Unit;
            if (Mathf.Min(from.y, to.y) > contentRect.height || Mathf.Max(from.y, to.y) < 0) return;
            for (int copy = -1; copy <= 1; copy++)
            {
                var shift = new Vector2(copy * 360 * Unit, 0);
                if (Mathf.Min(from.x, to.x) + shift.x <= contentRect.width && Mathf.Max(from.x, to.x) + shift.x >= 0)
                    Line(pen, from + shift, to + shift);
            }
        }

        void Draw(MeshGenerationContext ctx)
        {
            if (!(contentRect.width > 0)) return;
            var pen = ctx.painter2D;
            int step = zoom < 3 ? 30 : zoom < 9 ? 10 : zoom < 25 ? 5 : 1;
            pen.lineWidth = 1; pen.strokeColor = GridInk;
            for (int lon = -180; lon < 180; lon += step)
            {
                float x = Project(new Vector2(lon, 0)).x;
                if (x >= 0 && x <= contentRect.width) Line(pen, new(x, 0), new(x, contentRect.height));
            }
            for (int lat = -90; lat <= 90; lat += step)
            {
                float y = Project(new Vector2(0, lat)).y;
                if (y >= 0 && y <= contentRect.height) Line(pen, new(0, y), new(contentRect.width, y));
            }
            if (state == null) return;
            DrawPolarLimits(pen);
            if (RegionsVisible) regions.Draw(pen, center, Unit, contentRect);
            if (NeighborsVisible)
            {
                pen.strokeColor = new Color32(201, 165, 217, 165);
                pen.lineWidth = 1.4f;
                foreach (var (a, b) in state.PortLinks) MapLine(pen, a.Location, b.Location);
                if (selected != null)
                {
                    pen.strokeColor = new Color32(247, 188, 255, 255);
                    pen.lineWidth = 2.5f;
                    foreach (var neighbor in selected.Neighbors) MapLine(pen, selected.Location, neighbor.Location);
                }
            }
            foreach (var p in state.Ports)
            {
                var at = Project(p.Location);
                if (!contentRect.Contains(at)) continue;
                var flag = FlagRect(at);
                DrawFlag(ctx, flag, p.Nation);
                pen.strokeColor = p == selected ? Color.white : new Color32(21, 34, 39, 255);
                pen.lineWidth = p == selected ? 2 : 1;
                Rectangle(pen, flag); pen.Stroke();
                if (state.Player >= 0 && state.War(state.Player, p.Owner))
                {
                    pen.strokeColor = new Color32(228, 51, 49, 255);
                    pen.lineWidth = 2;
                    Rectangle(pen, new Rect(flag.x - 2, flag.y - 2, flag.width + 4, flag.height + 4));
                    pen.Stroke();
                }
                if (contestedPorts.Contains(p.Id))
                    DrawLandBattleBadge(pen, new Vector2(flag.xMin - 11, flag.center.y));
            }
            foreach (var c in state.Corps.Where(c => c.Country == state.Player && c.Port >= 0 && c.Target >= 0 && !c.Fighting))
            {
                var from = state.Ports[c.Port].Entrance;
                var to = state.Ports[c.Target].Entrance;
                var delta = new Vector2(WorldSeaChart.Delta(from.x, to.x), to.y - from.y);
                int count = Mathf.Clamp(Mathf.CeilToInt(delta.magnitude * Unit / 13), 1, 320);
                pen.strokeColor = new Color32(255, 132, 88, 255);
                pen.lineWidth = 2.5f;
                for (int i = 0; i < count; i++)
                    MapLine(pen, from + delta * ((float)i / count), from + delta * ((i + .63f) / count));
            }
            foreach (var trip in state.Trips)
            {
                // A landing force can wait offshore after reaching its final waypoint.
                var target = trip.Next < trip.Path.Count ? trip.Path[trip.Next] : trip.Position;
                if (trip.Country == state.Player) DrawRoute(pen, trip.Position, trip.Path, trip.Next, Gold);
                DrawFleet(pen, trip.Position, target, state.Nations[trip.Country].Color, .8f);
            }
        }

        static void DrawLandBattleBadge(Painter2D pen, Vector2 center)
        {
            pen.fillColor = new Color32(43, 38, 31, 255);
            pen.BeginPath();
            pen.Arc(center, 8, 0, 360);
            pen.Fill();
            pen.strokeColor = Gold;
            pen.lineWidth = 1.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 Point(float x, float y) => center + new Vector2(side * x, y);
                Line(pen, Point(-4, 4.5f), Point(4.5f, -4.5f));
                Line(pen, Point(-4.5f, 1), Point(-1, 4.5f));
            }
        }

        void DrawPolarLimits(Painter2D pen)
        {
            void DrawCap(float latitude, bool north)
            {
                float y = Project(new Vector2(center.x, latitude)).y;
                float clipped = Mathf.Clamp(y, 0, contentRect.height);
                var cap = Rect.MinMaxRect(0, north ? 0 : clipped, contentRect.width, north ? clipped : contentRect.height);
                if (cap.height > 0)
                {
                    pen.fillColor = new Color32(185, 219, 234, 42);
                    Rectangle(pen, cap);
                    pen.Fill();
                }
                if (y >= 0 && y <= contentRect.height)
                {
                    pen.strokeColor = new Color32(186, 229, 244, 235);
                    pen.lineWidth = 2;
                    Line(pen, new Vector2(0, y), new Vector2(contentRect.width, y));
                }
            }
            DrawCap(state.PolarLimit, true);
            DrawCap(-state.PolarLimit, false);
        }

        void DrawRoute(Painter2D pen, Vector2 position, IReadOnlyList<Vector2> route, int next, Color color)
        {
            pen.strokeColor = color;
            pen.lineWidth = 2.5f;
            for (int i = next; i < route.Count; i++)
            {
                MapLine(pen, position, route[i]);
                position = route[i];
            }
        }

        void DrawFleet(Painter2D pen, Vector2 position, Vector2 target, Color color, float size)
        {
            var fleet = Project(position);
            if (!contentRect.Contains(fleet)) return;
            var delta = new Vector2(WorldSeaChart.Delta(position.x, target.x), position.y - target.y);
            var direction = (delta == Vector2.zero ? Vector2.up : delta.normalized) * size;
            var side = new Vector2(-direction.y, direction.x);
            pen.fillColor = color; pen.strokeColor = new Color32(18, 38, 43, 255); pen.lineWidth = 2 * size;
            pen.BeginPath(); pen.MoveTo(fleet + direction * 12);
            pen.LineTo(fleet - direction * 2 + side * 6); pen.LineTo(fleet - direction * 8 + side * 4);
            pen.LineTo(fleet - direction * 8 - side * 4); pen.LineTo(fleet - direction * 2 - side * 6);
            pen.ClosePath(); pen.Fill(); pen.Stroke();
        }
    }
}
