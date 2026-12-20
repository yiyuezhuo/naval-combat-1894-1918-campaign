# Army Command

Fourteen Human Male 3.0 presets in **Index Based Character Creator → Presets**. Choose individual clothing in **Helmet**, **Chest** and **Legs**. The female recipes fit Human Female 3.0 and Anime Female, with the shared headwear fitting callback. All three use the existing Infantry Field Boots. The tall shafts belong to the breeches. Headwear leaves hair enabled, so check tall or voluminous hairstyles separately.

## Reference and interpretation

Dates on wardrobe items identify the period depicted. Some sources are undated, some show only the head or torso and some show an officer in another order of dress. The choices below combine these references with the project's fitted tailoring patterns. The face shapes are approximations with stock skin maps. Colours, trousers, headgear, embroidery, medal arrangements and rank devices are interpreted for recognition at game scale. The garment images are original procedural designs. No archival imagery is packaged in the cloth atlases.

| Preset and visual reference | Interpretation |
|---|---|
| [Herbert Kitchener, National Army Museum, c.1910](https://collection.nam.ac.uk/detail.php?acc=1963-07-62-1) | Scarlet dress tunic, blue sash, embroidered cuffs and white plumes on a cocked hat. |
| [Paul von Hindenburg, Deutsches Historisches Museum, 1915](https://www.dhm.de/lemo/bestand/objekt/20014892) | Field grey with red facings and gold collar embroidery, two cap cockades and a broad moustache. |
| [Joseph Joffre, 1915 portrait](https://commons.wikimedia.org/wiki/File:General_Joffre,_Commander_in_Chief_of_the_French_Armies.jpg) | Double-breasted dark tunic, braided red kepi and red trousers. |
| [Aleksei Brusilov, 1916](https://commons.wikimedia.org/wiki/File:Aleksei_Brusilov_in_1916.jpeg) | Khaki, offset placket, shoulder boards, leather strap and dark riding breeches. |
| [Franz Conrad von Hötzendorf, Hermann Torggler, 1915](https://commons.wikimedia.org/wiki/File:Franz_Conrad_von_H%C3%B6tzendorf_%28Hermann_Torggler%2C_1915%29.jpg) | Pike grey coat with covered front, contrasting collar tabs and field cap. |
| [Luigi Cadorna, 1916](https://commons.wikimedia.org/wiki/File:Luigi_Cadorna_-_1916.jpg) | Grey-green tunic, paired collar stars and braided cap. |
| [John J. Pershing in France, US National Archives](https://commons.wikimedia.org/wiki/File:111-SC-9031_-_General_Pershing_in_France,_Prot_of_Embarkation_-_NARA_-_55178420.jpg) | 1917–18 service dress, standing collar with US letters, leather shoulder belt and four pockets. |
| [Nogi Maresuke, National Diet Library](https://www.ndl.go.jp/portrait/datas/160/index.html) | 1904–05 dark field uniform with red cap band and gold star. The white beard follows the project portrait Maresuke_Nogi.jpg. |
| [Yuan Shikai, March 1912](https://commons.wikimedia.org/wiki/File:Yuan_Shikai_with_army_officers.jpg) and [uniform portrait](https://commons.wikimedia.org/wiki/File:Yuan_Shikai_in_uniform.jpg) | Early Republican dress, fringed shoulder pieces, five-colour cap roundel and diagonal sash. |
| [Valeriano Weyler, c.1890](https://commons.wikimedia.org/wiki/File:Valeriano_Weyler_bust.jpg) | Dark general's tunic with ornate cuffs, a broad red waist sash and a dress cap. |
| [Ōyama Iwao, National Diet Library](https://www.ndl.go.jp/portrait/datas/39) | Meiji full dress c.1905. Project portrait Ōyama_Iwao.jpg informs the sleeve loops, sash and group of orders. |
| [Alfred von Waldersee, China command](https://commons.wikimedia.org/wiki/File:AWalderseeChina.jpg) | 1900 Prussian blue dress, red cuffs, gilded helmet eagle, spike and broad waist belt. |
| [Nie Shicheng, portrait](https://commons.wikimedia.org/wiki/File:General_Nie_Shicheng.jpg) | Late Qing winter hat, pale collar and dark jacket with front fastenings. Also informed by the project's Nie Shicheng.jpg. The hem pattern and lower body are extrapolated. |
| [Douglas Haig, National Portrait Gallery, 1916](https://www.npg.org.uk/collections/search/portrait/mw252737/Douglas-Haig-1st-Earl-Haig) | British khaki service dress with tie, red gorget patches, leather shoulder belt and red cap band. |

## Editing and import

1. The editable [ArmyCommand.blend](ArmyCommand.blend) holds the neutral male and female patterns, colour atlases and linked displays. Keep the hidden **Patterns** objects at the origin. For ordinary edits change the linked meshes and packed PNGs. From the project root run Blender with `-b ArtSource/Wardrobe/ArmyCommand/ArmyCommand.blend -P Tools/Wardrobe/ArmyCommand/export.py`.
2. Only to rebuild the Blender master from the procedural designs, run `python Tools/Wardrobe/ArmyCommand/textiles.py` with NumPy, Pillow and Times New Roman Bold installed. Then run Blender with `-b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend -P Tools/Wardrobe/PeriodInfantry/build.py -- --command`. This replaces manual edits. Export again as in step 1.
3. In Unity Edit Mode use **Tools → Wardrobe → Import Army Command**. The importer registers the clothing, shared Addressables labels, portraits and presets. The columns of `styles.json` are key, preset, hat pattern, tunic pattern, trouser pattern, wardrobe title, colour palette and hat label. The palette order is coat, trousers, collar, hat crown, band, belt and metal. The optional facial adjustments and whisker measurements in `portraits.json` are in millimetres. DNA uses normalized values.
4. In Play Mode in the Creator scene run `Tools/Wardrobe/ArmyCommand/verify.csx` via Unity Pipeline script eval from a scratch copy with a .cs suffix. On first capture set requireIcons to false. The check selects each male preset and applies the corresponding outfit on both female races. It checks the assembled slots, the shared headwear adjustment, and the 84 clothing recipe labels. It writes static review captures under `AgentPreview/ArmyCommand/`.
5. In Edit Mode run `python Tools/Wardrobe/ArmyCommand/icons.py` and choose **Tools → Wardrobe → Update Army Command Thumbnails**. Repeat the Play Mode verification with requireIcons set to true.
