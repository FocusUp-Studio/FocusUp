# Frontend-Reliability: Findings aus neuer Sonar-Analyse

Basis: develop `1d0f568c80ab9256e0bb61448f93a173812ab2c0`.
Quelle: SonarQube-Export des GitHub-Actions-Laufs
[52212773648](https://github.com/FocusUp-Studio/FocusUp/actions/runs/52212773648),
Artefakt 18016637535. Erneuter Scan erforderlich, um die Schliessung zu bestätigen.

| Sonar-Regel | Umsetzung (relativ zu Project/Frontend/focusUp) | Auslöser und sichtbare Wirkung |
| --- | --- | --- |
| S2871 | `scripts/collect-license-notices.mjs:86–88` | Die Lizenzdateien werden explizit in deterministischer UTF-16-Codeunit-Reihenfolge wie zuvor sortiert (unabhängig von Locale und ICU). Numerisch und alphabetisch ähnliche Dateinamen sind getestet. Keine sichtbare UI-Änderung. |
| S9383 | `src/pages/Dashboard.vue:57–77,473–475` | Bei Auswahl von 14T, 1M oder 3M wird der Promise erwartet und eine aktuelle Ablehnung abgefangen. Schlägt die Produktivitätsabfrage fehl, erscheint eine neutrale Meldung im Diagrammbereich. Andere Dashboard-Kennzahlen bleiben sichtbar. Veraltete Anfragen können weder Daten noch Fehler des neueren Zeitraums überschreiben; bei erfolgreichem Wechsel verschwindet die Meldung. |
| InputWithoutLabelCheck (2) | `src/pages/Tasks.vue:440–448,703–711` | Die Suchfelder der hohen bzw. kompakteren Layoutvariante besitzen je eine eigene ID und ein explizit zugeordnetes, visuell verborgenes Label „Tasks suchen“. Screenreader können beide Eingaben korrekt benennen; Suchfunktion und sichtbare Darstellung bleiben gleich. |
| InputWithoutLabelCheck (2) | `src/components/ui/Filter.vue:348–354,366–372` | Tasks → Filter → Erweiterter Filter → Zeitraum: beide Datumsfelder besitzen eindeutige, zugeordnete Labels „Zeitraum von“/„Zeitraum bis“. Sichtbare Gestaltung und inklusive Enddatumsfilterung bleiben erhalten. |

## Fachliche Prüfung Web:S6845

`src/pages/Stats.vue:744–752`: Die horizontal scrollbare Aktivitäts-Heatmap
auf kleinen Geräten ist absichtlich als beschriftete, fokussierbare native
Sektion aufgebaut. Eine Nutzerin oder ein Nutzer kann mit der Tabulatortaste
die Region fokussieren und anschliessend mit der Pfeiltaste nach rechts
scrollen. Entfernen von `tabindex="0"` würde diesen ausdrücklich getesteten
Tastaturablauf verschlechtern. Der bestehende Playwright-Test für 375 px Breite
(`e2e/activity-heatmap.spec.ts`) prüft Fokus, horizontales Scrollen und den
XP-/Datum-Tooltip. Der Ablauf wurde in der vorherigen integrierten Abnahme
erfolgreich ausgeführt und die Komponente bleibt unverändert. Das Finding
ist daher als fachlich begründeter False Positive zur manuellen Review
vorgesehen, nicht durch Scanner-Unterdrückung oder Entfernen der
Tastaturbedienbarkeit geschlossen.

## Testnachweis

- Lizenztool: tatsächliche Dateiinhalte, feste lexikalische Reihenfolge,
  deterministische Ausgabe und Schutz vor Symlinks.
- Dashboard: aktuelle API-Fehler, unerwartete Promise-Ablehnung, erfolgreiche
  Erholung nach Zeitraumwechsel sowie veraltete Fehler bei umgekehrter
  Antwortreihenfolge.
- Tasks: Label-Verknüpfung und Suchfunktion bei 800/1200 px Fensterhöhe;
  Zeitraum: beide unterschiedlichen Label-Ziele und fachliche Grenzwerte.
- Kein Produktionszugriff oder externer Datensatz. Sonar-Status wird erst
  nach neuem Scan bewertet.
