# Civilian society

These eleven presets complete the first sixteen civilian looks alongside [the original five](README.md). Open **Index Based Character Creator → Presets**. Men's presets use Human Male 3.0, with women's cuts available to Human Female 3.0 and Anime Female. The women's presets use Human Female 3.0 and the clothes are also available to Anime Female.

## Sources and design choices

Dates follow the source catalogue or the period used for design. The people are fictional. Colour, pattern, portrait, hairstyle and accessory combinations are interpretations. No source images are distributed.

| Preset | Visual reference and scope |
|---|---|
| Dock Worker 1890-1910 | [London Museum, Dockers call on](https://www.londonmuseum.org.uk/collections/v/object-777606/dockers-call-on/). Separate flat cap, rolled shirt with braces, and work trousers, with boots from the existing period infantry wardrobe. |
| Victorian Walking Dress 1894-96 | [James McCreary suit, The Met](https://www.metmuseum.org/art/collection/search/106673). Violet day dress with banded yoke, full upper sleeves, fitted cuffs and bell skirt. The plumed hat is an interpretation. |
| Victorian Ball Gown 1898-1900 | [Doucet gown, The Met](https://www.metmuseum.org/art/collection/search/158194). Rose silk interpretation with a low neckline, gathered bands and a flowered hem. The pearl comb, long gloves and satin slippers are removable. |
| Edwardian Blouse and Skirt 1900s | [FIT, 1900–1909](https://fashionhistory.fitnyc.edu/1900-1909/). Early-decade fullness over a high waistband. The blouse, gored skirt and straw boater can be worn separately. |
| Victorian Maid 1894 | [Judy illustration dated 31 October 1894, Victorian Web](https://www.victorianweb.org/victorian/art/costume/90s/1.html). The dress includes a bib apron and a bow at the back. The linen cap is separate. |
| Meiji Gentleman (19th C.) | [Man's haori, The Met](https://www.metmuseum.org/art/collection/search/70630). A muted blue haori over a check nagagi with a narrow obi. |
| Meiji Formal Hakama (Early 20th C.) | [Formal haori, The Met](https://www.metmuseum.org/art/collection/search/45403). The stylized crests, white cord and striped hakama complete an ensemble around the jacket. The hakama uses a closed pleated shell. Both men wear white tabi with dark straps. |
| Qing Gentleman c.1900 | [Shanghai street portrait, Historical Photographs of China](https://www.hpcbristol.sjtu.edu.cn/visual/da01-18). A dark silk magua over a long slate gown. The skullcap and queue are separate. |
| Qing Han Lady (19th C.) | [Woman's skirt, The Met](https://www.metmuseum.org/art/collection/search/69737). Broad embroidered front and back panels, pleated sides and a green side-fastening ao with matching sleeve borders. |
| Qing Manchu Lady (Late Qing) | [Manchu informal robe, The Met](https://www.metmuseum.org/art/collection/search/69864), late 19th to early 20th century. Contrast piping, floral borders, winged headdress and platform shoes. |
| Qing Labourer c.1896 | [Hong Kong labourers, Library of Congress](https://www.loc.gov/resource/cph.3c20581/). The date follows the stereograph publication. Short indigo jacket, loose trousers, tied headcloth, queue and round-toe cloth shoes. |

## Production

`Society.blend` is the editable master. Enable one outfit collection at a time. Alternate collections hold the second tailoring or hairstyle. See [shared headwear](README.md#shared-headwear) for the hat fit settings. Shared pieces (e.g. shoes, queue and rolled hair) appear with their first outfit. Keep the rig at rest, edit the meshes and weights in place, and pack each shared atlas as a single PNG. Export from the repository root.

```powershell
blender -b ArtSource/Wardrobe/Civilians/Society.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/export_society.py
```

In Edit Mode run **Tools → Wardrobe → Import Civilian Society**. The importer reads `Tools/Wardrobe/Civilians/society.json`. Each row contains the preset title, default cut, new pieces (stem, category, display name) and shared items. The importer registers presets in the creator and updates UMA and Addressables dependencies. After editing, run `Tools/Wardrobe/Civilians/verify_society.csx` via Unity CLI script eval in the creator in Play Mode. On a fresh import without icons, set `requireIcons` to false for the initial capture only. Exit Play Mode and run `python Tools/Wardrobe/Civilians/society_icons.py`, repeat the import and verify with icons enabled.

To reconstruct the editable file from scratch, run the following before export. This replaces the edited master and uses the fitted trouser block in Tailoring.blend.

```powershell
python Tools/Wardrobe/Civilians/silks.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/society.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and testing

The nine long outfits bind eight skirt chains apiece. Haori sleeves use four extra supports per arm. The closed-skirt profile allows the leg to move within the cut before raising the hem. The queue follows head and spine weights. Body masks use the male baked body and the shared female body separately.

The neutral measurements use the method and sample boxes from [the original five](README.md), in cm, with the base bodice isolated before adding ornaments and the haori outer layer. Values below are area-weighted median nearest distances at face centres.

| Bodice | Chest | Front waist | Upper back |
|---|---:|---:|---:|
| Male reference jacket | 1.55 | 1.70 | 1.43 |
| Male work shirt | 1.63 | 2.20 | 1.17 |
| Male haori inner layer | 1.56 | 1.34 | 1.35 |
| Male magua | 1.52 | 1.36 | 1.36 |
| Female reference jacket | 0.80 | 1.79 | 1.52 |
| Walking dress | 1.39 | 1.73 | 1.43 |
| Ball gown | 1.20 | 1.74 | 1.42 |
| Blouse and maid bodice | 1.37 | 3.10 | 1.92 |
| Han ao | 1.35 | 2.65 | 2.09 |
| Manchu robe | 1.38 | 2.62 | 2.09 |

The blouse and apron bodices have extra fabric above the waistband. The ao and robe are intentionally loose. The verification script checks 27 fittings and 41 wardrobe recipes, including button selection, slot and overlay loading by recipe label, motion binding, walking playback and preview references. Review images go in `AgentPreview/Civilians/Society/`. Extreme DNA, seated poses, kicks and arbitrary mixed hair and hats need separate fitting checks.
