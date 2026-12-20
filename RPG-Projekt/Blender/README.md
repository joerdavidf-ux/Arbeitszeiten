# Blender + MakeHuman (MPFB): Figuren für Unity

Hier werden realistische Charaktere per Skript gebaut und für Unity exportiert.

## Was installiert ist (Cloud-Umgebung)
- Blender 4.5 LTS: `/opt/blender45` (Befehl `blender45`). Das apt-Blender 4.0 ist zu alt für MPFB.
- MPFB 2.0.18 (MakeHuman für Blender) als Blender-Extension.
- Asset-Pakete (CC0): `makehuman_system_assets`, `shirts01`, `pants01`, `shoes01`, `hats01`, `hair01`.
  Weitere Pakete (Haare, Anzüge, Kleider, Posen): https://static.makehumancommunity.org/assets/assetpacks/index.html

## Figur bauen
```bash
blender45 -b --python make_character.py -- koch gast_a gast_b
```
Figuren, Aussehen, Kleidung und Frisur stehen oben in `make_character.py` (`CHARACTERS`).
Ausgabe: `Exports/<name>.fbx` und `.glb` (mit Skelett `game_engine`, für Unity geeignet).
`Exports/` ist nicht im Git (je ca. 20 MB), man erzeugt sie mit dem Befehl neu.
Vorschaubilder: `Vorschau/`.

## Schamanen-Look und Lebensphasen
Figuren: `schamane` (Mann) und `schamanin` (Frau). Zubehör im Skript: Federstab, Knochenkette, Fellumhang,
Fransenrock (nur Frau), Kriegsbemalung. Alles ist am Skelett befestigt und wächst mit der Figur.

Lebensphasen als Namenszusatz, passend zum Konzept (Level 1 / 7 / 15 / 25):
```bash
blender45 -b --python make_character.py -- schamane_kind schamane_heranwachsend schamane_teen schamane
```
Ohne Zusatz = Erwachsener. Die Frau genauso mit `schamanin_...`.
Übersicht: `Vorschau/altersstufen_mann.png`, `altersstufen_frau.png`, `look_ansichten.png`.

## Neu einrichten (z. B. in einer frischen Umgebung)
1. Blender 4.5 von download.blender.org laden und entpacken.
2. MPFB-Extension von extensions.blender.org laden, dann
   `blender45 --command extension install-file -r user_default --enable mpfb.zip`
3. Asset-Pakete mit `AssetService.fix_and_extract_asset_pack_zip(zip, LocationService.get_user_data())` entpacken.

Lizenz: MPFB ist GPL-3.0, die Asset-Pakete sind CC0. Die erzeugten Figuren darfst du im Spiel verwenden.

## Figuren im Unity-Projekt
- `RPG/Assets/Resources/Characters/` enthält die abgespeckten Web-Figuren (`LOWPOLY=1`, 512px-Texturen).
- Neue Figuren übernehmen: `Blender/Exports_web/*.fbx`, `*.materials.json` und `textures/*.png` dorthin kopieren,
  dann `unity run RPG -- -executeMethod CharacterPrep.Process` (baut URP-Materialien aus den JSON-Daten).
- Web-Build: `unity run RPG -- -nographics -executeMethod PrototypeBuilder.BuildWebGL`.
