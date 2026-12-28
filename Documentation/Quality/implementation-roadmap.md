# FocusUp: Nachweis der Security- und Quality-Roadmap

Dieses Dokument verfolgt die Implementierungsreihenfolge aus
[`security-quality-guidelines.md`](../security-quality-guidelines.md).
Es unterscheidet Implementierung, ausgeführte Prüfung und noch offene Abnahme.
Die Richtlinie selbst bleibt unverändert.

| Schritt | Status / nächster Nachweis |
| --- | --- |
| 1 Branch Protection | `develop`: PR, 1 unabhängiger Review, Dismiss stale, letzter Push, geklärte Diskussionen, aktuelle Basis, Pflichtcheck `FocusUp Security and Quality Gate`, kein Admin-Bypass, keine Force Pushes/Löschung. `main`: vorhandene Schutzregel erweitert (1 Review, Code Owners, letzter Push, Diskussionen, linearer Verlauf, kein Bypass). Codeowners-Datei wird mit dem Governance-PR vorgeschlagen; auf `main` wirksam nach freigegebener Promotion. Die exakten Check-Namen von main müssen beim nächsten Release-PR verifiziert werden, ohne alte Pflichtchecks vorzeitig zu entfernen. |
| 2 Supply-Chain Basis | PR #7: Dependabot-Konfiguration, Gitleaks, native Secret/Push Protection. Versionsupdates greifen nach Promotion auf den Default-Branch. Historische Credential-Fundstellen erfordern separate Betreiberprüfung/Rotation; keine Werte in Dokumenten. |
| 3 Lint/Format/Typecheck | Bestehende Checks sind vorhanden; unverändernde CI-Checks und Format-/Analyzer-Gates im eigenen Quality-PR ergänzen. |
| 4 Testarten | Frontend, Backend, DB und Produktionsbundle-E2E vorhanden; PR #7 CI erfolgreich. Weitere Fach- und Negativfälle nach Coverage- und Sonar-Befunden. |
| 5 Coverage | Vollständige Zeilen-/Zweig-Abdeckung messen; Zielwerte der Richtlinie ohne künstliche Ausschlüsse oder abgesenkte Grenzen. |
| 6 CodeQL | PR #7: C# und JavaScript/TypeScript bestanden. |
| 7 Trivy | PR #7: Frontend, Backend Compose, Backend Railway Image-Gates bestanden. |
| 8 Docker / Deployment | Mehrstufige Images; Backend non-root. Frontend non-root und unveränderliches, gescanntes Release-Deployment noch zu verifizieren/ergänzen. |
| 9 Railway Health / Smoke | Separate Deployment-Infrastruktur und versionsgebundene Smoke-Tests aufbauen; kein Live-Deployment aus Feature-PRs. |
| 10 SQLite Backup / Restore | Konsistenz, verschlüsselte/geschützte Aufbewahrung und Wiederherstellung mit Testdaten nachweisen; Betreiberzugang für echte externe Sicherungen separat. |
| 11 ASVS | PR #7: Application Security und 253 Anforderungsnachweise im Prüfregister. Ziellevel noch nicht vollständig nachgewiesen. |
| 12 SonarQube / Dependency Review | Dependency Review bestanden; lokale SonarQube-Analyse, Qualitätsmetriken und Hotspot-Prüfung ausstehend. |
| 13 DAST / SBOM / Signing | PR #7: passiver isolierter ZAP und SBOM erfolgreich. Manuelle Cosign-Kandidatenfreigabe vorbereitet, keine Registry-Publikation oder produktive Signierung behauptet. |
| 14 Staging / Monitoring / Performance / Accessibility | Separate Test- und Infrastruktur-PRs; echte SLOs und produktive Anbieter-Einstellungen benötigen Abnahme. |

## Release-Regeln

Ein grüner CI-Lauf zeigt nur die dabei tatsächlich ausgeführten Checks. Die
Anforderungen an eine unabhängige Freigabe, produktive Infrastruktur,
Sicherheitsprüfung und wiederherstellbare Backups bleiben bestehen. Keine
automatische Freigabe von ungeprüften Hotspots und kein Überspringen von Gates.

Zielbranch für alle Implementierungs-PRs ist `develop`. `main` wird erst
über einen getrennt geprüften Release-PR aktualisiert.
