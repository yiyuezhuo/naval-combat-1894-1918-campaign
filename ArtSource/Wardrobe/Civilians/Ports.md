# Civilian ports and hospital staff

Open **Index Based Character Creator → Presets**. This collection adds four men's looks on Human Male 3.0 and five women's looks on Human Female 3.0. All nine have Human Female and Anime Female wardrobe fits. Their 32 recipes include alternate body cuts and hairstyles. Each [headwear recipe](README.md#shared-headwear) serves both female races. Shoes, short hair and the Manila updo come from the existing wardrobe.

## Design sources

The date on a preset indicates the source date or the chosen period within a broader range. These are fictional characters. Each outfit depicts one possible ensemble, with original textiles, inferred colours, ornaments and shoes. The catalogue dates do not limit the campaign. No photographs are included in the game.

| Preset | Reference and interpretation |
|---|---|
| Korean Gentleman 1904 | [Seoul couple in street dress, Library of Congress, published 1904](https://www.loc.gov/pictures/item/2003665580/). Wrap coat, gathered baji and a black gat with beaded strings. |
| Korean Lady 1904 | Same [Seoul street portrait](https://www.loc.gov/pictures/item/2003665580/). The jade jeogori, high plum chima and separate hairpin are a colour interpretation. |
| Ottoman Gentleman (Late 19th C.) | [Engin Özendes collection, NYU](https://findingaids.library.nyu.edu/akkasah/ad_mc_012/all/), particularly the 1889 portrait of a moustached man in a suit and fez. A dark high-collared coat and full trousers are combined with the tasselled fez. |
| Ottoman Bindalli (Late 19th C.) | [Ankara wedding dress, The Met](https://www.metmuseum.org/art/collection/search/126811), dated mid-19th to early 20th century. Formal velvet dress with gold vine embroidery. The coin headdress is an interpretation. |
| Filipino Gentleman (19th C.) | [Barong Tagalog, Asian Art Museum](https://searchcollection.asianart.org/objects/15483/mans-shirt-barong-tagalog), circa 1800–1900. Light untucked shirt, embroidered fronts, linen trousers and a removable woven salakot. |
| Filipina Maria Clara 1899 | [Manila portrait, Library of Congress, published 1899](https://www.loc.gov/pictures/item/2021640497/). Wide sleeves, folded pañuelo, embroidered tapis over a striped saya, and hair comb. |
| Indian Gentleman c.1900 | [Tunic and turban, Royal Collection Trust](https://www.rct.uk/collection/2915320/unknown-indian-man) and [kurta silhouettes, 1905–06](https://www.rct.uk/collection/2918828/portrait-of-members-of-staff-the-royal-tour-of-india-1905-6). Plain kurta with a woven stole, loose trousers and saffron turban. |
| Indian Sari (19th C.) | [Gujarat patola textile, The Met](https://www.metmuseum.org/art/collection/search/456962), late 18th–19th century, inspired the geometric edging. Pleated front, green choli and pallu over the left shoulder. |
| Meiji Hospital Nurse 1895 | [Kobayashi Kiyochika, field hospital visit in Hiroshima, The Met](https://www.metmuseum.org/art/collection/search/55348). Blue-grey uniform, white cross-back apron, folded cap and ankle boots. The cap is removable. |

## Reproduction

`Ports.blend` is the editable master. It shares the UMA3 A-pose and export pipeline with [Society](Society.md). The alternate collections hold fitted variants. Keep one packed PNG per collection key and the armature at rest. From the repository root, export the edited master with

```powershell
blender -b ArtSource/Wardrobe/Civilians/Ports.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/export_society.py
```

Use **Tools → Wardrobe → Import Civilian Ports** in Edit Mode to install the slots, overlays, recipes, masks, Addressables labels and presets. For new thumbnails run `Tools/Wardrobe/Civilians/verify_society.csx` via Unity CLI in Play Mode in the creator with `collection` set to `"Ports"` and `requireIcons` set to false in a working copy. Exit Play Mode, run `python Tools/Wardrobe/Civilians/society_icons.py Ports`, reimport and verify with icons enabled. Keep the renders under `AgentPreview/Civilians/Ports/`.

Reconstruction is optional and replaces the edited master. It uses the existing fitted trouser blocks in `Tailoring.blend`.

```powershell
python Tools/Wardrobe/Civilians/ports_textiles.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/ports.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit checks

On the same two neutral UMA3 bind bodies as [the first collection](README.md), sample the main bodice before trims, sleeves and overlaid fabric (first 72 × 32 quads). Use triangle area to weight the nearest-body distances at face centres. The chest and back sample boxes use |X| < 0.114 m and Z between 1.427 and 1.560 m, split by the sign of Y. Front waist uses Z between 1.369 and 1.427 m. Medians below are in cm.

| Cut | Chest | Upper back | Front waist |
|---|---:|---:|---:|
| Male reference uniform | 1.55 | 1.43 | 1.70 |
| Durumagi | 1.51 | 1.34 | 1.34 |
| Ottoman coat | 1.29 | 1.14 | 1.12 |
| Barong | 1.47 | 1.34 | 1.31 |
| Kurta | 1.48 | 1.34 | 1.31 |
| Female reference uniform | 0.80 | 1.52 | 1.79 |
| Jeogori | 1.42 | 1.84 | Above waist |
| Bindalli | 1.35 | 1.85 | 2.24 |
| Maria Clara | 1.38 | 1.92 | 3.06 |
| Choli | 1.40 | 1.44 | 1.90 |
| Nurse dress | 1.37 | 1.92 | 3.10 |

The nurse and Maria Clara have extra blouse fullness above the belt. All five skirts and the three longer coats use eight chain sectors. The coat profile allows more leg movement and gives extra clearance to trousers on a forward stride. The pallu and stole share the skirt chains below the waist. Hair and headdresses follow the head. Check extreme DNA, alternative hats and hair, seated poses and high kicks separately.

## Editor validation

Unity 6000.6.5f1 Play Mode checks covered 25 distinct civilian preset buttons with portraits, 32 Addressables wardrobe recipes and their slots and overlays across 22 fittings. Each of the nine primary outfits retained its hair and clothing when the headpiece was removed and restored. Motion checks included the T-pose, idle and formal walking. Import checks covered nine 256 px portraits and 41 single-sprite 128 px thumbnails.
