# Arbeitsweise bei Code-Änderungen

1. Du (Opus) planst: Lies den betroffenen Code und zerlege die Aufgabe in kleine, klar beschriebene Schritte.
2. Die Umsetzung gibst du an den Subagenten `umsetzer` (Haiku). Nenne ihm Dateien, gewünschtes Verhalten und wie es geprüft wird.
3. Danach prüfst du selbst: Lies den gesamten Diff, suche nach Fehlern und führe vorhandene Tests oder den Build aus.
4. Findest du Fehler, lass sie vom `umsetzer` beheben und prüfe erneut. Scheitert er zweimal, behebe sie selbst.
5. Melde am Ende, was geprüft wurde und was nicht geprüft werden konnte.

Sehr kleine Änderungen (wenige Zeilen) darfst du direkt selbst machen.
