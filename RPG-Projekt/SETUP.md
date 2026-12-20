# Setup: Unity + Blender (Checkliste für dich)

Das kann nur auf deinem eigenen Rechner passieren (Lizenz, Oberfläche):

1. **Unity Hub** installieren: https://unity.com/download
2. Mit Unity-Konto einloggen, **Personal-Lizenz** aktivieren (Bedingungen/Umsatzgrenze selbst auf unity.com prüfen).
3. Im Hub eine aktuelle **Unity 6 (LTS)** installieren. Modul "Windows/Mac/Linux Build Support" mitnehmen.
4. Neues Projekt anlegen: Vorlage **"Universal 3D"** (URP) – Name z. B. `RPG`. Ordner: dieser Ordner (`RPG-Projekt/`) bzw. Projekt-Inhalt hier hinein.
5. **Blender** installieren: https://www.blender.org/download/
6. Optional, damit ich Blender steuern kann: `blender-mcp` (Blender-Addon + MCP-Server), danach Verbindung zu mir einrichten.
7. Projekt in Git/GitHub halten; das `.gitignore` hier ist für Unity schon passend.

Danach: Pfad zum Projekt nennen, dann können wir loslegen.

## Empfehlung für den Start
- Perspektive: **Diablo-artig von oben** (Top-Down/Isometrisch), weil Figuren aus Distanz weniger Detail brauchen.
- Erst ein kleiner Prototyp: eine Figur, Klick-Bewegung, ein Gegner, Kampf, ein Beute-Drop, Inventar.
- Danach schrittweise Richtung Oblivion (Dialoge, Quests, größere Welt).
- Figuren: Blender-Modelle (Export glTF/FBX), ergänzt durch MakeHuman / fertige Assets.
