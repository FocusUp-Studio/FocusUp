# Integrierte Roadmap-Abnahme: lokaler Nachweis und offene CI-Gates

Diese Integrationsfassung dient ausschliesslich der gemeinsamen Prüfung auf
einer isolierten Entwicklungsumgebung. Die einzelnen Pull Requests bleiben
reviewpflichtig; hier wurde weder ein produktives Deployment ausgelöst noch
eine Branch-Schutzregel umgangen.

## Zugehörige Änderungen

| Pull Request | Umfang |
| --- | --- |
| [#7](https://github.com/FocusUp-Studio/FocusUp/pull/7) | ASVS-Härtung und Sicherheits-CI (bereits in develop) |
| [#8](https://github.com/FocusUp-Studio/FocusUp/pull/8) | Repository-Governance |
| [#9](https://github.com/FocusUp-Studio/FocusUp/pull/9) | Formatierung, Typprüfung und Qualitäts-Gates |
| [#10](https://github.com/FocusUp-Studio/FocusUp/pull/10) | Coverage-Messung und Tests |
| [#11](https://github.com/FocusUp-Studio/FocusUp/pull/11) | Unveränderliche Releases und Healthchecks |
| [#12](https://github.com/FocusUp-Studio/FocusUp/pull/12) | SQLite-Backups und Recovery |
| [#13](https://github.com/FocusUp-Studio/FocusUp/pull/13) | Frontend-Sonar-Findings |
| [#14](https://github.com/FocusUp-Studio/FocusUp/pull/14) | Performance, Accessibility, Monitoring |
| [#15](https://github.com/FocusUp-Studio/FocusUp/pull/15) | Backend-Sonar-Findings und lokales Quality Gate |

## Verifizierter integrierter Ausgangspunkt

Die lokale gemeinsame Testausführung erfolgte auf dem exakten Git-Tree
**867ffee520ee9fe9b2359d7137ea01105c0200ca**. Dieser Tree wurde nach Ausfall der
Cloud-Umgebung aus den publizierten Einzelbranches byte-identisch
rekonstruiert (lokaler Wiederherstellungscommit eaa7225). Folgende Nachweise
beziehen sich **nur auf diesen Stand** und die danach einzeln ausdrücklich
bezeichneten Fixes, nicht auf die neueste kombinierte Fassung:

| Prüfung | Tatsächliches lokales Resultat |
| --- | --- |
| Vitest | 181/181 bestanden |
| xUnit Release | 275/275 bestanden |
| Playwright, Produktionsbundle mit Testbackend | 25/25 bestanden, darunter 9 Accessibility-Tests |
| SQLite-Schema, Migrationen, SQL-Tests und Rollback | 134/134 bestanden (Python-SQLite-Engine, nicht PowerShell-Wrapper) |
| Python-Policy-/Deployment-/Coverage-/DAST-/Versions-/Container-Tests | 48/48 bestanden |
| Node-Werkzeugtests | 6/6 bestanden |
| Vue TSC, E2E-TypeScript, ESLint, Oxlint, Prettier, dotnet format, Actionlint, Build | erfolgreich; Lint und .NET-Compiler ohne Warnungen/Fehler |

Das Produktionsbundle wurde mit echten Browserabläufen gegen eine temporäre
ASP.NET-/SQLite-Umgebung und strikter CSP geprüft. Diese Ergebnisse sind
weder Produktivtests noch ein vollständiger WCAG-AA-Konformitätsnachweis.

## Kompatibilität nach Zusammenführung

- Coverage-Gates laufen nach den nicht verändernden Formatierungs-/Lint-,
  Typ- und Build-Checks; ein fehlgeschlagener Coverage-Grenzwert kann deren
  vorherige Ausführung nicht verhindern.
- Startup-Validierung (inkl. persistenter SQLite-Datei), Backup-Registrierung
  und Readiness bleiben gemeinsam aktiv. Der historische Reward-Test
  verwendet den neuen Service-Konstruktor; die Category-Authorization-Prüfung
  vor Request-Validierung bleibt erhalten.
- Vue-Formular-IDs, Labels, Tastatursteuerung, Fokus, Farben und semantische
  Navigation aus den beiden Frontend-Phasen sind zusammengeführt.
- Die beiden Produktions-Dockerfiles kopieren die globalen C#-Aliase und die
  gemeinsame, explizite Analyzer-Policy. Der DAST-Archiv-Kontext enthält die
  erforderlichen Projektdateien und dieselbe Policy. Lokale Build-/Publish-
  Simulationen aus exakt diesen Input-Dateien und die MSBuild-Properties
  wurden geprüft (Tree b48e0f0e22d523419983f0f2dcf5b5b798b67ce8).
  Echte Docker-Container-Builds und Railway-Staging bleiben CI-/Abnahmepflicht.
- Baked Release-Metadaten werden strikt auf ASCII und Längen geprüft (keine
  Regex-Auswertung): 40-stellige klein geschriebene Hex-Revision oder
  development, Versionszeichen 1–80. 12/12 gezielte Release-Tests bestanden
  (Tree 248eaa9c88a52998f28ca7db7810173ec54bd277).
- Die kritische Coverage-Auswahl schliesst neu Startup, Health und Backups
  ein. Zusätzliche 12 gezielte Backup-/Readiness-/Session-Tests bestanden
  isoliert vor dem Cloud-Ausfall; nach der Zusammenführung sind die
  vollständigen Coverage-Grenzwerte erneut zu messen. Kein Grenzwert wurde
  abgesenkt. Deklarative, technisch nicht messbare Dateien sind mit
  überprüften Fingerprints dokumentiert.
- Die Normalisierung synthetischer Performance-Route-Namen nutzt replaceAll
  mit demselben globalen Regex; Syntax und Ergebnis repräsentativer Pfade
  wurden geprüft. Der kombinierte integrierte Lasttest wurde durch den
  Umgebungsabbruch unterbrochen. Der vollständige isolierte Phase-14-Lauf
  ist in [performance-accessibility.md](performance-accessibility.md)
  dokumentiert; keine neuen kombinierten Lastmesswerte werden behauptet.

## Sonar: fachliche Nachprüfung statt Testabschwächung

Die Backend- und Frontend-Remediation ist in den Einzelberichten dokumentiert:
[SQL-Hotspots](../Security/Backend-Sonar-Hotspots.md),
[Frontend-Review](sonar-frontend-review.md),
[lokales Quality Gate](../Security/SonarQube-Local.md). Der kombinierte Scan
muss nach allen neuen Fixes und Tests wiederholt werden.

- Autocomplete: current-password bzw. new-password ist bei dynamisch
  ein-/ausblendbaren Passwortfeldern fachlich korrekt; Passwortmanager-
  Unterstützung wird nicht entfernt, um einen statischen Parser zu beruhigen.
- Stats-Heatmap: die native beschriftete Sektion ist absichtlich per Tab
  fokussierbar, damit horizontaler Inhalt per Tastatur erreichbar bleibt.
  Dieser Verhaltenstest hat bestanden.
- Tailwind @custom-variant ist eine gültige Framework-Direktive. Keine
  Scanner-Unterdrückung oder Framework-Entfernung.
- Projectdescription.html: exportiertes CSS enthält bei der Erwähnungs-
  Darstellung absichtlich display:inline-block als Fallback und anschliessend
  display:-webkit-inline-box für WebKit-Zeilenbegrenzung. Die generierte
  Kompatibilitätsfolge bleibt erhalten (Sonar css:S4656, Zeile 10).
- Die Regel S6444 zu zwei Regex-Ausdrücken in DeploymentReadiness wurde durch
  echte begrenzte Zeichenprüfungen behoben; die zwei globalen Regex-Replacements
  im Performance-Harness nutzen nun replaceAll. Rescan für Status und neue
  Funde ausstehend.

## Freigabebedingung

**Keine produktive Freigabe anhand dieses Berichts.** Der aktuelle
Integrationsstand enthält zusätzliche Änderungen seit dem oben nachgewiesenen
Test-Tree. Vor Freigabe CI inkl. Unit-, Integrations-, DB-, E2E-, Security-,
Coverage-Gates, SonarQube-Qualitätsgate, Container-Build/Scan und
Deployment-Staging erneut ausführen. Isolierte Backup-Restore-Tests
ersetzen keinen produktiven Restore-/RPO-/RTO-Nachweis. Offene Findings
und verbleibende False-Positive-Reviews dokumentieren; keine Findings nur
aufgrund von Prozent- oder Anzahl-Zielen schliessen.
