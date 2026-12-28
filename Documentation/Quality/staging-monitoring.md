# Staging, Monitoring und Reliability

Zielstand nach [Security & Quality Guidelines](../security-quality-guidelines.md). Diese Anleitung beschreibt die kostengünstige Einführung; weder Railway-Ressourcen noch Monitoring-Konten wurden durch diesen PR angelegt oder aktiviert. Keine Lasttests gegen die öffentliche Anwendung durchführen.

## 1. Kostengünstige Staging-Strategie

**Stufe 1 – PR und lokale Abnahme (jetzt):** GitHub-Standardrunner im öffentlichen Repository und lokal isolierte Testinstanz mit frischer SQLite-Datei und Test-Mailbox. Der [E2E-Host](../../Project/Backend/FocusUp.E2EHost/Program.cs) verwendet ausschliesslich Testdaten. Die tatsächliche gebaute Vue-Anwendung wird via Vite Preview mit den Produktions-Headern und Loopback-API geprüft. Das deckt Anwendung, API-Vertrag und ausgewählte Browser-Sicherheits- und Accessibility-Prüfungen ab. Es ersetzt kein öffentlich erreichbares Staging mit Railway-Proxy, Routing, Volume und realer TLS-Terminierung.

**Stufe 2 – optionales Railway-Staging:** Nur anlegen, wenn die Kosten und die Datenverarbeitung vom Owner freigegeben sind. Ein zweites laufendes Railway-Deployment verursacht ggf. Compute-, Netzwerk- und Volume-Kosten. Kein automatisches PR-Environment für jeden Branch erzeugen.

| Parameter | Staging | Production |
| --- | --- | --- |
| Environment | eigenständig, z. B. `staging` | `production` |
| Deployment | explizit ausgewählter, überprüfter Candidate-Digest; keine Auto-Deploys aus Forks | geschützter `main`-Stand, freigegebener Digest |
| Betriebsdaten | fiktive Konten und synthetische Tasks | reale Benutzerdaten |
| SQLite | eigenes neues persistentes Volume, Backend genau eine Replik | getrenntes produktives Volume, eine Backend-Replik |
| JWT/Provider/Deploy-Secrets | separat, ausschliesslich für Staging | getrennt, nie in Staging kopieren |
| Frontend-Origin | zulässiger eigener HTTPS-Host des Staging-Frontends | geprüfte Produktions-Origin |
| E-Mail | Test-Mailbox/Mock oder explizit freigegebener Testbetrieb, keine realen Nutzer | Resend nach Datenschutz- und Secret-Freigabe |
| Zugriff | nur Tester/Maintainer; keine öffentliche Registrierung | gemäss Anwendungsrichtlinie |

Einrichtung (Owner):
1. In Railway das Projekt öffnen, oben Environment-Auswahl → neues, **leeres** Environment erstellen. Keine Produktionsdaten oder Variablen via Clone übernehmen. Siehe [Railway Environments](https://docs.railway.com/environments).
2. Je Frontend/API den geprüften Build aus der Releasekette konfigurieren; kein ausschliesslich `latest`. Auto-Update/Deploy-Zeitpunkte anhand der Deployment-Policy kontrollieren, keine Umgehung der `main`-Checks.
3. Eigenen Volume-Mount, SQLite-Pfad, JWT-Signierschlüssel, Issuer/Audience und erlaubten Frontend-Origin setzen. Kein externer Mailversand aus Staging ohne geprüften Testadapter und beschränkte Empfänger. Der aktuelle E2E-Host ist **kein** Produktions-Staging-Server und soll nicht öffentlich bereitgestellt werden.
4. Infrastrukturgrenzen, HTTPS/CORS, Readiness `/health` (sofern im geprüften Candidate vorhanden), Migrationen und kontrollierte Wiederherstellung mit synthetischen Daten prüfen.
5. Ziel-Digests und Testergebnisse dokumentieren, vor produktiver Promotion erneut vergleichen. Staging-Volumen nach Testlauf nur nach ausdrücklicher Owner-Freigabe verwerfen; Kostenlimit/Usage überwachen. Keine Datenkopien aus Production als Testdataset.

## 2. Railway Metrics (MUSS)

Railway liefert Basisressourcen-Metriken im bestehenden Hosting ohne zusätzlichen SDK-/Monitoring-Agenten; plan-/nutzungsbasierte Kosten und Aufbewahrung bleiben zu prüfen.

1. Railway → Projekt → Environment wählen → Service bzw. Observability → Metrics/Explorer. CPU, RAM, Network/HTTP und beim Backend Volume-Belegung aufnehmen ([offizielle Anleitung](https://docs.railway.com/observability/metrics)).
2. Je Service getrennte Charts nach Deployment/Replica; Ressourcengrenzen der tatsächlich gewählten Railway-Konfiguration erfassen. Zur Fehlerdiagnose ausschliesslich berechtigten Zugriff auf redigierte Logs.
3. Beispiel-Warnwerte zur Kalibrierung, keine gemessenen Ist-Werte:
   - RAM > 80 % der Servicegrenze 10 Minuten; kritisch > 90 % oder OOM/Restart.
   - CPU > 80 % der Servicegrenze 10 Minuten, mit Request-Latenz korrelieren.
   - Backend-Volume > 80 %; kritisch > 90 %, Migration/Backup-Wachstum prüfen.
   - Ansteigende HTTP-5xx, erhöhte Latenz, fehlgeschlagene Deploys und wiederholte Neustarts separat untersuchen.
4. Alarmkontakt (Maintainer), Vertretung und Incident-Runbook pflegen. Falls ein nativer Alert im Plan nicht verfügbar ist, zunächst manuelle Review-/Benachrichtigungslösung ohne Upgrade; nie unbemerkt einen kostenpflichtigen Connector hinzufügen.
5. Freigabenachweis: Dashboard pro Umgebung, Test eines kontrollierten synthetischen Alarms (keinen Produktionsausfall provozieren), gemessene Zeit bis Benachrichtigung und verantwortliche Person.

Ressourcenauslastung und erfolgreiche Deployments sind keine unmittelbare Messung der Nutzerverfügbarkeit.

## 3. UptimeRobot (SOLL, kostenloser Opt-in)

Der [Free-Tarif](https://uptimerobot.com/free-uptime-monitoring/) umfasst nach Anbieterangabe 5-Minuten-Checks. Er eignet sich als günstiger externer Stichprobenmonitor für Start-/Readiness-Endpunkte. Keine neuen Konten/Monitore wurden aktiviert.

Nach Owner-Freigabe:
1. Free-Tarif im eigenen Konto wählen; aktuelle Grenzen kontrollieren. Kein SMS-/Premium-Upgrade.
2. Zwei HTTP(S)-Monitore für die tatsächlich freigegebene Frontend-Startseite und den öffentlichen API-Readiness-Endpunkt (`/health`, nur wenn dieser eine anonyme, minimale Antwort ohne Details liefert). Nur offiziell freigegebene URLs eintragen; keine Admin-API, Query-Tokens, Bearer-Header, Login-Daten oder personenbezogenen Daten.
3. Mindestens eine E-Mail-/App-Benachrichtigung an zuständige Person; kein öffentliches Status-Dashboard ohne ausdrückliche Freigabe. Monitoring-Pings und Anbieterzugriff im Datenschutzinventar berücksichtigen.
4. Test der Alarmierung an einem freigegebenen, isolierten Testendpunkt; Produktionsdienst dabei nicht beeinträchtigen.

### SLO-Verfügbarkeit richtig bewerten

Ziel: 99.9 % pro 30-Tage-Fenster (43.2 Minuten zulässige Nichtverfügbarkeit pro 30 Tage). Die Definition muss Zeitraum, Nutzer-Service, geplante Wartung, Teilstörungen und Erfassungsmethode ausdrücklich festlegen. Beispiel: ein HTTP-Check ist erfolgreich, wenn die freigegebene Frontend- oder API-Readiness-Abfrage rechtzeitig per HTTPS mit erwartetem Status antwortet. Frontend und Backend getrennt auswerten; Dienst-SLO umfasst beide.

5-Minuten-Stichproben können kurze Unterbrechungen verpassen und sind **keine** SLA und kein präziser Nachweis von 99.9 %. Dazu Health-/Smoke-Tests, realen Request-Fehleranteil und Incident-Zeiten kombinieren, Datenlücken ausweisen, keine nicht beobachteten Zeiten als verfügbar ausgeben. Für bessere Messgenauigkeit erst nach Kosten-/Privacy-Bewertung ein engeres Intervall oder einen eigenen Monitor vorsehen.

## 4. Sentry und OpenTelemetry (SOLL, erst nach Datenschutzfreigabe)

**Empfehlung:** zuerst vorhandene Railway-Logs/Ressourcenmetriken mit minimalem Aufwand; SDK/APM nur bei konkretem Bedarf. Keine DSNs, Tokens, externen Collector-Endpunkte, SDK-Installation oder automatische Telemetrie-Aktivierung durch diesen PR.

### Sentry

- Vor Einführung Vertrag, Unterauftragsbearbeiter/Region, Datenkategorien, Übermittlungsgrundlage, Retention und aktuellen kostenlosen Tarif bestätigen; dabei [Datenschutz-Konzept](../Security/privacy.md) aktualisieren.
- Falls genehmigt: Projekte für Frontend und API, `environment` auf getrennte Umgebungen setzen. DSN/Secrets nicht in Quellcode/Build-Logs, kein Release-Upload ohne Review, Sampling-/Usage-Grenzen im Konto konfigurieren.
- Standard-PII aus, Session Replay/Screen Recording und Nutzerdaten aus. Fehlertexte, Stack-Locals, Breadcrumbs, URLs samt Query/Fragment, Cookies/Headers, Request-/Response-Bodies, Benutzer-ID/E-Mail, Aufgabeninhalte und Token dürfen nicht übermittelt werden. SDK-Filter **vor** Export, zusätzlich serverseitige Scrubbing-Regeln. Fehler künftig über erlaubte statische Fehlercodes, Service, Release und grobe Kategorie erfassen.
- Genauen Konfigurationsmechanismus für die ausgewählte SDK-Version verwenden (siehe [Sentry ASP.NET Options](https://docs.sentry.io/platforms/dotnet/guides/aspnet/configuration/options/)). Defaults können sich ändern; `SendDefaultPii=false` allein genügt nicht. Explizite Sammlung sämtlicher unnötiger Daten deaktivieren.
- Mit synthetischem Vorfall im lokalen/Staging-Setup und lokaler Empfangssenke prüfen, dass nur freigegebene Felder ankommen; erst dann externer DSN zulässig. Widerruf/Deaktivierung ohne Code-Änderung planen.

### OpenTelemetry

- OpenTelemetry ist ein offener Standard/SDK, kein automatisch kostenloser Hosting-Dienst. Collector/Grafana können laufende Infrastrukturkosten verursachen. Zunächst Bibliotheks-/Exportkonfiguration lokal erproben, kein öffentlich erreichbarer OTLP-Port.
- Allowlist für Attribute: Service/Deployment/Release, HTTP-Methode, **Route-Template** ohne benutzergesteuerte Pfadteile, Statusklasse, Dauer, technische DB-Zähler ohne SQL-Text/Parameter. Kein Roh-URL-Tag, Query, Auth-Cookie oder User-/Task-Identifier; keine personenbezogene Kardinalität.
- Sampling und begrenzte Queues/Timeouts, Redaction-/Filter-Processor vor Export, TLS und Zugriffskontrolle für einen freigegebenen Collector. Aufbewahrung begrenzen, Ausfall des Exporters darf die Anwendung nicht blockieren.
- Standard: Exporter nicht aktivieren, solange kein geeigneter Endpunkt und kein genehmigtes Dateninventar vorliegt. Bei Umsetzung `OTEL_EXPORTER_OTLP_ENDPOINT`, Credentials und TLS-Konfiguration nur über getrennte Betriebsvariablen; Opt-in je Umgebung.
- Siehe [OpenTelemetry: Handling sensitive data](https://opentelemetry.io/docs/security/handling-sensitive-data/). Vor jeder Collector-/SDK-Aktualisierung prüfen, welche automatisch erfassten Attribute tatsächlich entstehen.

Grafana bleibt KANN: nur bei Bedarf ein bestehendes, datenschutzgeprüftes Dashboard integrieren; andernfalls Railway-UI und zeitlich begrenzte CI-Reports für lokale Messungen genügen.

## 5. Frontend-Metriken und verbleibende Abnahme

- Lighthouse Performance ≥90, Accessibility ≥95, Best Practices ≥95 bleiben Zielwerte bis zu einer reproduzierbaren Messung des gebauten Releasekandidaten auf einem definierten Profil. Kein Wert aus axe oder k6 ableiten.
- Core Web Vitals (LCP ≤2.5s, INP ≤200ms, CLS ≤0.1) möglichst am 75. Perzentil tatsächlicher Nutzung über ausreichenden Zeitraum messen; eine einzelne Laborfahrt ist kein Nachweis. Falls zukünftig RUM eingesetzt wird, ohne Inhalt/URL-Parameter/Benutzer-ID, nur nach Datenminimierungs-/Privacy-Review.
- Keine automatisierte Production-Last erzeugen. Messdaten, Commit, Image-Digest, Netz-/Hardwarebedingungen, Browser, Stichprobenumfang und Unsicherheiten dokumentieren; fehlende Werte als nicht gemessen markieren.
- Monitoring-/Staging-Abnahme bleibt bis tatsächlicher, autorisierter Einrichtung, isoliertem Test und Datenschutzfreigabe offen.
