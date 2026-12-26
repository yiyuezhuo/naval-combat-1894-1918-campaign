using NavalCombatCore;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

internal sealed partial record ShipClassHelp
{
    public static ShipClassHelp Armor(ArmorType? current)
    {
        static string Help(string key, params object[] args) => L("ArmorHelp." + key, args);
        var body = new VisualElement();
        body.AddToClassList("ship-help-grow");
        body.Add(new MarkdownRenderer
        {
            name = "armorReferenceIntro", selectable = true,
            value = Help("Introduction", "Table of Metallurgical Properties of Naval Armor and Construction Materials", ArmorRating.ArmorTypeReferenceUrl)
        });

        // SK5 A14 and Okun crosswalk from the earlier ShipClassEditor.ArmorTypeReferenceMarkdown.
        // Keep the published material names and reference factors independent of a ship's overrides.
        var rows = new List<string[]>();
        int selected = -1;
        void Add(ArmorType type, string factor, string material, string field, string value, string derivation)
        {
            if (type == current) selected = rows.Count;
            rows.Add(new[] { NavalText.Instance.GetEnum(type), factor, material, field, value, derivation });
        }
        Add(ArmorType.NoArmor, "0", "-", "-", "-", Help("Placeholder"));
        Add(ArmorType.WroughtIron, "0.60", "WROUGHT IRON ARMOR", Help("AverageQuality"), "≈ 0.55-0.60", Help("SelectedRounded"));
        Add(ArmorType.MildSteel, "0.75", "AVE. “MILD/MEDIUM” STEEL", Help("AverageQuality"), "0.75", Help("Direct"));
        Add(ArmorType.CompoundHardSteelFacedWroughtIron, "0.68", "“COMPOUND” HARD-STEEL-FACED WROUGHT IRON", "Q / QD", "Q=0.75, QD=0.60", Help("MeanRounded"));
        Add(ArmorType.NickelSteel, "0.90", "AVE. NICKEL-STEEL ARMOR", Help("AverageQuality"), "0.90", Help("Direct"));
        Add(ArmorType.HarveyMildSteel, "0.74", "AVE. HARVEYIZED MILD STEEL", "Q / QD", "Q=0.78, QD=0.70", "(Q + QD) / 2");
        Add(ArmorType.HarveyNickelSteel, "0.78", "AVE. HARVEYIZED NICKEL-STEEL", "Q / QD", "Q≈0.805, QD≈0.75", Help("MeanRounded"));
        Add(ArmorType.KruppChromeNickelSteel, "0.95", "Krupp “HIGH-%” Nickel-Steel", Help("AverageQuality"), "0.95", Help("Direct"));
        Add(ArmorType.KruppCemented1894, "0.83", "Original KC / KC a/A", "Q", "Q=0.828", Help("Rounded"));
        Add(ArmorType.HighTensileSteel, "0.82", "AVE. HIGH-TENSILE STEEL", Help("AverageQuality"), Help("HighTensile"), Help("Interpolated"));
        Add(ArmorType.ClassAArmor1900, "0.83", "AVE. WWI-ERA CLASS “A” ARMOR / early Class A rule", "Q", "Q≈0.828", Help("Rounded"));
        Add(ArmorType.KruppNickelSteel, "0.83", "likely KC a/A or default pre-1911 FH armor", "Q", "Q≈0.828", Help("Rounded"));
        Add(ArmorType.KruppNonCemented, "0.95", "KRUPP NON-CEMENTED / KNC-like homogeneous armor", Help("AverageQuality"), "0.95", Help("Direct"));
        Add(ArmorType.KruppCementedWW1Era1905, "0.83", "default face-hardened armor through 1910", "Q", "Q=0.828", Help("Rounded"));
        Add(ArmorType.WitkowitzerKC, "0.95", "IMPROVED AUSTRO-HUNGARIAN WITKOWITZER KC", "Q", "Q=0.947", Help("Rounded"));
        Add(ArmorType.ClassAArmorMidvaleNonCemented, "0.88", "MIDVALE NON-CEMENTED CLASS “A”", Help("SpecialCase"), "Q=0.889", Help("Truncated"));
        Add(ArmorType.ClassBArmor1910, "0.95", "early STS / WWI-era Class “B” homogeneous armor", Help("AverageQuality"), "0.95", Help("Direct"));
        Add(ArmorType.SpecialTreatmentSteel, "1.00", "SPECIAL TREATMENT STEEL / STS", Help("AverageQuality"), "1.00", Help("Direct"));
        Add(ArmorType.ClassAArmor1911, "0.89", "AVE. WWI-ERA CLASS “A” ARMOR", "Q", "Q=0.889", Help("Rounded"));
        Add(ArmorType.KruppCementedWW1Era1911, "0.85", "default FH armor 1911–1921", "Q", "Q=0.850", Help("Direct"));
        Add(ArmorType.KruppWotanHardNickelSteel, "1.00", "German WOTAN HART / Wh / Wotan Härte", Help("AverageQuality"), "1.00", Help("Direct"));
        Add(ArmorType.DSiliconManganeseHTSteel, "0.90", "AVE. EXTRA-HIGH-STRENGTH “D” SILICON-MANGANESE HT STEELS", Help("AverageQuality"), "0.90", Help("Direct"));
        Add(ArmorType.NewVickersNonCemented, "0.95", "NEW VICKERS NON-CEMENTED / NVNC", Help("AverageQuality"), "0.95", Help("Direct"));
        Add(ArmorType.NonCementedArmor, "1.00", "AVE. NON-CEMENTED ARMOR / NCA", Help("AverageQuality"), "1.00", Help("Direct"));
        Add(ArmorType.KruppCemented1928, "1.00", "Krupp Cemented new type / KC n/A", "Q", "Q=1.00", Help("Direct"));
        Add(ArmorType.POHomogenousPlate, "1.00", "PIASTRE OMOGENEE / PO", Help("AverageQuality"), Help("Estimated", "1.00"), Help("Direct"));
        Add(ArmorType.ItalianWW2EraKruppCemented, "1.00", "ITALIAN WWII KRUPP CEMENTED", "Q", Help("Estimated", "Q=1.00"), Help("Direct"));
        Add(ArmorType.BritishCementedArmor, "1.00", "BRITISH CEMENTED ARMOR / CA", "Q", "Q=1.00", Help("Direct"));
        Add(ArmorType.ClassBArmor1933, "1.00", "WWII-era CLASS “B” ARMOR", Help("AverageQuality"), "1.00", Help("Direct"));
        Add(ArmorType.ClassAArmor1933, "1.00", "improved USN CLASS “A” ARMOR / post-1921 FH default", "Q", "1.00", Help("Default"));
        Add(ArmorType.VickersNonCemented, "0.84", "VICKERS HARDENED NON-CEMENTED / VH", "Q", "Q=0.839", Help("Rounded"));
        Add(ArmorType.MolybdenumNonCemented, "0.97", "MOLYBDENUM NON-CEMENTED / MNC", Help("AverageQuality"), "0.97", Help("Direct"));

        var titles = new[] { L("ArmorType"), Help("Factor"), Help("Material"), Help("Field"), Help("Value"), Help("Derivation") };
        body.Add(ReferenceTable("armorReference", rows, titles, [22, 10, 27, 12, 15, 14], 60, selected));
        return new(Help("Title"), body);
    }
}
