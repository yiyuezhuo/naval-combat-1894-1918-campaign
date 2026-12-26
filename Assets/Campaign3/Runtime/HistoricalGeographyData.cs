using NavalCombat.Unity;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using CoreUtils;
using UnityEngine;

namespace Campaign3
{
    internal static class HistoricalGeographyData
    {
        // Map changing governments to the country used in the officer and ship libraries.
        public static Country LibraryCountry(string key) => key switch
        {
            "GB" => Country.Britain,
            "ES" => Country.Spain,
            "CL" => Country.Chile,
            "AR" => Country.Argentina,
            "FR" => Country.France,
            "RU" or "SOV" or "WHITE" => Country.Russia,
            "IT" => Country.Italy,
            "DE" => Country.Germany,
            "PT" => Country.Portugal,
            "AH" => Country.AustriaHungary,
            "CN" or "REV" => Country.China,
            "JP" => Country.Japan,
            "US" => Country.UnitedStates,
            "TR" => Country.Turkey,
            "GR" => Country.Greece,
            _ => Country.General,
        };

        // Only consulted during world creation. From this point on, Owner follows the simulation.
        public static void Assign(NationalState state, DateTime start)
        {
            var xml = ContentFiles.Current.Read("Geography/HistoricalGeography.xml", path => XElement.Load(path));
            string date = start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            bool Effective(XElement row) => string.CompareOrdinal((string)row.Attribute("from"), date) <= 0;
            var definitions = xml.Element("countries").Elements("country").ToDictionary(c => (string)c.Attribute("id"));
            var nations = new Dictionary<string, ChartNation>();
            foreach (var (key, definition) in definitions)
            {
                if (!ColorUtility.TryParseHtmlString("#" + (string)definition.Attribute("color"), out var color))
                    throw new InvalidDataException("Invalid country color: " + key);
                var nation = new ChartNation { HistoricalKey = key, Color = color };
                foreach (var entry in definition.Elements("change").Where(Effective).Prepend(definition))
                {
                    nation.Name = (string)entry.Attribute("name") ?? nation.Name;
                    nation.HistoricalFlag = (string)entry.Attribute("flag") ?? nation.HistoricalFlag;
                    nation.OpeningStatus = (string)entry.Attribute("status") ?? nation.OpeningStatus;
                }
                nations.Add(key, nation);
            }

            var byName = state.Ports.ToDictionary(p => p.Name);
            foreach (var rule in xml.Element("ports").Elements("assignment").Where(Effective))
            {
                var controller = nations[(string)rule.Attribute("controller")];
                string polity = (string)rule.Attribute("polity");
                string note = (string)rule.Attribute("administration");
                foreach (string portName in rule.Value.Trim().Split('|'))
                {
                    var port = byName[portName];
                    port.Nation = controller;
                    port.Overseas = (bool?)rule.Attribute("overseas") ?? false;
                    port.OpeningPolity = polity == null ? controller.Name
                        : nations.TryGetValue(polity, out var local) ? local.Name : polity;
                    port.OpeningAdministration = note;
                }
            }

            var controlled = state.Ports.ToLookup(p => p.Nation ?? throw new InvalidDataException("No historical controller for " + p.Name));
            foreach (var definition in xml.Element("countries").Elements("country"))
            {
                var nation = nations[(string)definition.Attribute("id")];
                var ports = controlled[nation];
                if (!ports.Any()) continue;
                var candidates = ((string)definition.Attribute("seats")).Split('|').Select(name => byName[name]);
                nation.CapitalPort = candidates.FirstOrDefault(p => p.Nation == nation) ?? ports.First();
                nation.Capital = nation.CapitalPort.Id;
                state.Nations.Add(nation);
            }
        }
    }
}

