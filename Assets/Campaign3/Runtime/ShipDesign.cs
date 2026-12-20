using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using CoreUtils;
using NavalCombat.Application.Editing;
using NavalCombatCore;
using YYZ;

namespace Campaign3
{
    internal sealed class WorldShipDesign
    {
        public readonly int Id;
        public readonly string CatalogId;
        public readonly double Points;
        public readonly ShipClass Specification;

        public WorldShipDesign(int id, XElement definition)
        {
            Id = id;
            CatalogId = (string)definition.Element("objectId");
            definition.Element("objectId")?.Remove();
            // Some historical classes reuse the same battery IDs. Scope component definitions
            // and their graphic/authoring references together before they enter a battle registry.
            var parts = definition.Descendants("objectId").Where(e => e.Value.Length > 0).ToArray();
            var partIds = new Dictionary<string, string>();
            foreach (var part in parts)
            {
                string localId = $"wc3-part-{id}-{partIds.Count + 1}";
                partIds.Add(part.Value, localId);
                part.Value = localId;
            }
            foreach (var e in definition.Descendants())
            {
                switch (e.Name.LocalName)
                {
                    case "batteryId":
                    case "superfiresOverMountId": case "mountRecordId":
                    case "mainBridgeId":
                    case "parentId":
                    case "mirrorId":
                    case "first":
                    case "second":
                        if (partIds.TryGetValue(e.Value, out var link))
                            e.Value = link;
                        break;
                    case "string" when e.Parent?.Name.LocalName == "automaticFields":
                        int colon = e.Value.IndexOf(':');
                        if (
                            colon > 0
                            && partIds.TryGetValue(e.Value.Substring(0, colon), out var battery)
                        )
                            e.Value = battery + e.Value.Substring(colon);
                        break;
                }
            }
            Specification = XmlUtils.FromXML<ShipClass>(
                definition.ToString(SaveOptions.DisableFormatting)
            );
            Points = Specification.GetPoint();
            Specification.objectId = $"wc3-design-{Id}";
        }

        public ShipClass ToShipClass() => ShipClassEditing.Copy(Specification);
    }
}
