using UMA;
using UnityEngine;

public sealed class VesperPanelSetup : ScriptableObject
{
    public static string PanelPrefix(string slotName) => slotName switch
    {
        "VesperHabit" => "VesperPanel",
        "CrimsonChapel" or "RoseChapel" or "WhiteWolfDogDress" or "HighPriestWhite" => slotName + "Panel",
        "Licy_Filtered_OriginalClothing" => "LicyFilteredPanel",
        _ => null
    };

    internal static bool GalleryOutfit(string name) =>
        name != null && name.StartsWith("Gallery", System.StringComparison.Ordinal)
        && name.EndsWith("Outfit", System.StringComparison.Ordinal);

    internal static bool Haori(string slotName) => slotName is "IndigoHaoriMale" or "IndigoHaoriFemale" or "CrestHaoriMale" or "CrestHaoriFemale";

    internal static bool Kimono(string name) => Haori(name) || name is "MeijiKomon" or "MeijiFurisode" or "MeijiMarshalFurisode";

    internal static bool CivilianSkirt(string name) => Haori(name) || name is "VioletGigot" or "GildedTulle" or "GoredSkirt"
        or "ServiceApron" or "SilkMaguaMale" or "SilkMaguaFemale" or "PeonyMamian" or "OrchidRobe"
        or "JadeHanbok" or "VelvetBindalli" or "PanueloDress" or "RubySari" or "HospitalPinafore";

    internal static bool CivilianCoat(string name) => name is "IvoryDurumagiMale" or "IvoryDurumagiFemale"
        or "StamboulCoatMale" or "StamboulCoatFemale" or "CottonKurtaMale" or "CottonKurtaFemale";

    public static bool SupportsSlot(string slotName) => Kimono(slotName) || CivilianSkirt(slotName) || CivilianCoat(slotName) || GalleryOutfit(slotName) || PanelPrefix(slotName) != null ||
        slotName is "RedcoatSkirt" or "RedcoatDress" or "MeijiSkirt" or "AdmiralSkirt" or "MeijiHakama" or "AdmiralDress" ||
        slotName is "JapaneseSailorSkirt" or "JapaneseSailorNavySkirt" or "JapaneseSailorDress" or "RanNanjouSkirt" ||
        slotName is "RussianAdmiralSkirt" or "RussianAdmiralDress" or "RussianAdmiralWinterDress" ||
        slotName is "MeijiMarshalTailcoat" or "MeijiMarshalBellDress" ||
        slotName is "AustrianGeneralSkirt" or "AustrianGeneralDress" ||
        slotName is "USGeneralSkirt" or "USGeneralCoat" ||
        slotName is "QingAdmiralSkirt" or "QingAdmiralDress" or "QingAdmiralMamian" or "QingAdmiralQipao" ||
        slotName == "PriestDress" || slotName == "Bride4_Dress_OriginalClothing" ||
        slotName == "Shiona_Skirt_2_OriginalClothing" || slotName == "SakuraHakama" || slotName == "CameoWalkingDress" ||
        slotName == "LilySeraphGown" || slotName is "ChangKaishenOutfit" or "HeroOutfit" or "GMOutfit" or
        "ROCStudentOutfit" or "ROCFloralOutfit" or "ElainaOutfit" or
        "MagicSchoolOutfit" or "EnglandSchoolOutfit" or "FrenchSchoolOutfit" or "ManorMaidOutfit" or
        "SeifukuOutfit" or "AcademyBlazerOutfit" or "WingedValkyrieOutfit" or "KunoichiOutfit" or
            "IvoryKnightOutfit" or "AzureKnightOutfit" or
        "ReimuOutfit" or "AliceMargatroidOutfit" or "KoishiOutfit" or "DaiyouseiOutfit" or
        "YukineOutfit" or "SayuriOutfit" or "PearlKnightOutfit" or "NoirOutfit" or
        "RedHighPriestRobe" or "WhiteHighPriestRobe" or "IWS2000Outfit" or "KyudoSkirt" or "ChapelClericOutfit" or "MitredClericOutfit" or "LunaciaOutfit" or "ElysiaOutfit" or
            "StarHealerOutfit" or "LaurelHealerOutfit" or "CrownHealerOutfit";

    public void Configure(UMAData data)
    {
        if (!Application.isPlaying) return;
        if (!data.TryGetComponent<VesperPanelMotion>(out var motion))
            motion = data.gameObject.AddComponent<VesperPanelMotion>();
        motion.Bind(data);
    }
}
