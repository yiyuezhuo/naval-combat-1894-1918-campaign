using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using NavalCombat.Unity;
using UnityEngine;

namespace Campaign3
{
    // English templates double as fallback text. Only translate presentation,
    // never the port keys, formation names or panel IDs used by the simulation.
    internal static class CampaignText
    {
        static readonly Dictionary<string, string> translations = new(StringComparer.Ordinal);
        static string loadedCulture;
        static ContentFiles source;
        static string Language => NavalText.Instance.Culture;
        internal static CultureInfo Culture => CultureInfo.GetCultureInfo(Language);
        internal static string FontPath => Language switch
        {
            "ja-JP" => "Naval/Fonts/NotoSansJP-Regular",
            "zh-TW" => "Naval/Fonts/NotoSansTC-Regular",
            _ => "Naval/Fonts/NotoSansSC-Regular",
        };

        static void Read(string culture)
        {
            translations.Clear();
            source = ContentFiles.Current;
            source.Merge("Localization/Campaign3.xml", xml =>
            {
                foreach (var row in XDocument.Parse(xml).Root.Elements("text"))
                {
                    string value = (string)row.Attribute(culture);
                    if (!string.IsNullOrEmpty(value) && (string)row.Attribute("en") is string key)
                        translations[key] = value;
                }
            });
            loadedCulture = culture;
        }

        internal static string L(string english)
        {
            if (string.IsNullOrEmpty(english) || Language == "en") return english;
            if (Language != loadedCulture || source != ContentFiles.Current) Read(Language);
            return translations.TryGetValue(english, out var translated) ? translated : english;
        }

        internal static string F(FormattableString message) =>
            string.Format(Culture, L(message.Format), message.GetArguments());

        internal static string CompactTons(double tons) => CompactNumber(tons) + " t";

        internal static string CompactNumber(double value)
        {
            if (value >= 1_000_000)
                return (Math.Floor(value / 100_000) / 10).ToString("0.#", Culture) + "m";
            if (value >= 1_000)
                return Math.Floor(value / 1_000).ToString("0", Culture) + "k";
            return value.ToString("0", Culture);
        }

        internal static string CountryName(string name)
        {
            var translated = L(name);
            if (translated != name || Language == "en" || name == null) return translated;
            int split = name.IndexOf(" of ", StringComparison.Ordinal);
            if (split < 0) return name;
            string root = name.Substring(split + 4);
            return name.Substring(0, split) switch
            {
                "Kingdom" => F($"Kingdom of {root}"),
                "Republic" => F($"Republic of {root}"),
                "Federation" => F($"Federation of {root}"),
                "Empire" => F($"Empire of {root}"),
                _ => name,
            };
        }

        internal static string FormationName(string name)
        {
            if (Language == "en" || name == null) return name;
            if (name == "First Flying Squadron") return L(name);
            int split = name.LastIndexOf(' ');
            if (split < 0 || !int.TryParse(name.Substring(split + 1), out int number)) return name;
            string stem = name.Substring(0, split);
            return stem switch
            {
                "Fleet" => F($"Fleet {number}"),
                "Regiment" => F($"Regiment {number}"),
                "Port garrison" => F($"Port garrison {number}"),
                "Marine Force" => F($"Marine Force {number}"),
                _ when stem.EndsWith(" Div", StringComparison.Ordinal) => F($"{stem.Substring(0, stem.Length - 4)} Div {number}"),
                _ => name,
            };
        }
    }
}
