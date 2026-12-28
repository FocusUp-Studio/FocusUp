# FocusUp – Security & Quality

Stand: 28.12.2026. Ausgangsbasis: `develop` bei Commit `be6265a97ed6d0a3514c8b1c1a28d4f99fae1e50`. Dieses Konzept definiert das Sicherheitsziel und die Abnahmeregeln; es bescheinigt keine tatsächliche Konformität oder laufende Produktionsprüfung. Änderungen in einem Pull Request sind von bereits wirksamen Einstellungen auf GitHub/Railway zu unterscheiden.

Ergänzende Projektvorgaben: [Security & Quality Guidelines](../security-quality-guidelines.md). Ausführlicher Massnahmenabgleich mit den 14 Punkten des Projektberichts und anklickbare UI-Codezeilen: [Application Security](application-security.md).

## 1. Standards und Umfang

| Standard | Verwendung |
|---|---|
| [OWASP ASVS 5.0.0](https://asvs.owasp.org/downloads/) | Alle anwendbaren Anforderungen Level 1 **und** 2, einzeln nachweisbar; 253 Prüfpunkte vor Anwendbarkeitsentscheidung |
| [OWASP Top 10:2025](https://top10.owasp.org/2025/) | Risikokategorien für Webanwendung; kein Zertifikat |
| [OWASP API Security Top 10:2023](https://api-security.owasp.org/editions/2023/en/0x11-t10/) | API-Risikokategorien; Negativtests und Threat Model |
| [MITRE CWE](https://cwe.mitre.org/) | Klassifikation der Fehlerursache; Befunde mit konkreten CWE-IDs erfassen |
| [SemVer 2.0.0](https://semver.org/) | Versionierung des dokumentierten öffentlichen API-Vertrags und der Anwendung |
| Schweizer [DSG](https://www.fedlex.admin.ch/redirect/rs/235.1/de), [DSV](https://www.fedlex.admin.ch/eli/cc/2022/568/de) | Risikoadäquate technische **und** organisatorische Datenschutzmassnahmen; siehe [Datenschutz-Konzept](privacy.md) |

In Scope: Vue/TypeScript-Webclient, ASP.NET Core API, SQLite-Datenbank und Migrationen, Authentifizierung/Session, Aufgaben, Kategorien, XP/Badges/Statistiken, E-Mail-Kontowiederherstellung, öffentlich ausgelieferte Assets, Container/Hosting, Quellcode und CI/CD. Entwicklungs- und Integrationsumgebungen sind Bestandteil der Schutzmassnahmen, aber kein Ersatz für Tests am exakten Release. Die abschliessende Abnahme umfasst das tatsächliche Frontend, API, Reverse Proxy/TLS, Railway-Konfiguration und Prozesse der verantwortlichen Personen.

### Prüfmatrix

Die CSV [asvs-5.0.0-l2.csv](asvs-5.0.0-l2.csv) enthält je Zeile die offizielle Anforderungs-ID, Level, Kapitel/Abschnitt, vorgeschlagene Prüfmethode und einen qualifizierten Scope-/Nachweisstatus. Der Originaltext bleibt bewusst bei [OWASP v5.0.0](https://github.com/OWASP/ASVS/tree/v5.0.0). Stand der Matrix: 70 Level-1- und 183 Level-2-Zeilen. Davon 156 offen, 49 mit Teilnachweis und 48 vorläufige N/A-Kandidaten; kein vollständiger Abnahmenachweis. Die ID-Liste wurde aus dem [versionsgebundenen offiziellen JSON](https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/docs_en/OWASP_Application_Security_Verification_Standard_5.0.0_en.json) erzeugt (SHA-256 `bcdbec214d70abcfad9284a31d4f9e5134305831d628aad3aa85d7e26626cb35`). IDs sind als `v5.0.0-<Kapitel>.<Abschnitt>.<Anforderung>` angegeben.

- **OFFEN**: kein vollständiger Nachweis, nicht automatisch ein bestätigter Fehler.
- **TEILNACHWEIS**: überprüfbarer vorhandener Code/Testansatz, aber Anforderung bisher nicht vollständig verifiziert.
- **N/A-KANDIDAT**: Architekturmerkmal laut Code nicht vorhanden; Scope nach Release-Inventar bestätigen. Nicht als erfüllt zählen.
- Bei Abnahme pro Zeile exakte Version/Commit, Umfang, reproduzierbaren Test oder Review, Ergebnis, ausführende Person, Datum und ggf. Begründung für N/A ergänzen; erst dann auf **BESTANDEN**, **NICHT BESTANDEN** oder geprüftes **N/A** ändern.
- Fehlt ein Nachweis, bleibt die Zeile offen. Teilnachweise sind keine bestandenen Prüfungen. Keine Prozentangabe als Konformitätsersatz. Wird eine ASVS-Vorgabe durch Alternativkontrollen erfüllt, ist der Nachweis pro Vorgabe erforderlich.
- **L2-Behauptung erst nach vollständiger Prüfung** aller anwendbaren Zeilen inklusive unabhängigen Reviews. Risikoakzeptanz allein ersetzt keine ASVS-Anforderung; sie ist als Abweichung auszuweisen.

## 2. System, Datenflüsse und Vertrauensgrenzen

```
Browser / nicht vertrauenswürdig
   | HTTPS: öffentlicher Vue-Client (nginx, Railway)
   | HTTPS: REST-API, JSON, Bearer Access-Token, Refresh-Cookie
   v
ASP.NET Core / vertrauenswürdige Authentifizierung + Autorisierung
   | parametrisierte Datenbankzugriffe, Transaktionen
   v
SQLite / persistentes Volume (keine öffentliche DB-Schnittstelle)

API -> E-Mail-Dienst Resend (Kontowiederherstellung; HTTPS)
Browser -> externe Ressourcen (Bestand: lokale Schriftarten/Icons im PR vorgesehen; ausgehende Requests im Release prüfen)
GitHub Quellcode + CI -> Image/Registry -> Railway
GitHub/Railway-Konten -> administrative Konfiguration, getrennt von App-Konten
```

- Browser-Parameter, JSON, IDs, Header, Cookies und externe Antworten sind untrusted; auch angemeldete Benutzer dürfen niemals die Autorisierung oder XP-Berechnung beeinflussen.
- Anonyme Rolle: öffentliche statische Seiten sowie ausdrücklich freigegebene Konto-Endpunkte.
- Authentifizierter Benutzer: eigene Aufgaben/Kategorien/Profil, eigene Statistik, eigene XP- und Badge-Zuordnungen; öffentlich definierter Badge-Katalog nur als Lesedaten im authorisierten API-Kontext.
- Betriebsadministration: GitHub, Registry, CI-Secrets, Railway-Settings und Datenvolumes nur für berechtigte Maintainer. Keine freizugängliche administrative App-Schnittstelle.
- Secrets, E-Mail- und Aufgabentexte, Sitzungsdaten, XP/Log-Verlauf sowie Backups sind zu schützen. Aufgabenfreitext kann sensible Inhalte enthalten.
- Vertrauensgrenzen: Browser–API; API–DB; API–E-Mail; Hosting–GitHub; Daten/Secrets–CI-Logs/Artefakte; Repo–Drittkomponenten.

### Bedrohungsmodell (STRIDE-orientiert)

| Bedrohung | Risiko für FocusUp | Verbindlicher Test / Massnahme |
|---|---|---|
| Spoofing | Kontoübernahme, abgefangene Sitzung, Missbrauch von Reset-Prozess | Passwortpolicy, Schutz vor Credential-Stuffing, MFA-Ziel, kryptografisch sichere kurzlebige Einmalcodes und Rotation; Tests für Login/Reset/Abmeldung/Token-Manipulation |
| Tampering | Fremde Ressourcen oder XP manipulieren | Eigentümerprüfung in API/Services; serverseitige XP-Berechnung; keine Massen-Zuweisung geschützter Felder; parallele Requests mit Testdaten prüfen |
| Repudiation | Kritische Aktionen nicht nachvollziehbar | Ereigniszähler und sichere Logs mit UTC, minimierten Identifikatoren, Korrelation und überprüftem Alerting; kein Passwort/Token/Request-Body |
| Information Disclosure | Fremde Aufgaben, Sitzungsdaten, E-Mail, Debug-Ausgabe, Kopien | DTOs, Zugriffskontrolle, No-Store, TLS, Browser-Header, Logs und Backup-Regeln; zweites Testkonto und Ausgabekontrollen |
| Denial of Service | Last, Anmelde- oder Reset-Spam, SQLite-Sperren | IP-/kontobezogene Limits, begrenzte Request-Grösse, Queue/Timeouts; lokale Belastungstests mit kleinen kontrollierten Raten; keine Produktionslasttests ohne Freigabe |
| Elevation of Privilege | Rechteüberschreitung, kompromittierte CI/Releases | default-deny, verzahnte Autorisierungstests, minimale GitHub-Tokenberechtigungen, Branch-Schutz, geprüfte Actions und Image-Digests |

## 3. Autorisierungsmatrix (Soll)

| Ressource/Aktion | Anonym | Besitzer | Anderer angemeldeter Benutzer |
|---|---|---|---|
| Registrierung, Login, Passwort vergessen/Reset mit gültigem Einmaltoken | erlaubt, limitiert | erlaubt mit gleichen Schutzmassnahmen | erlaubt mit gleichen Schutzmassnahmen |
| Refresh/Logout | keine gültige Sitzung: kein Zugriff / sichere Abmeldung | nur eigene gültige Sitzung | kein Zugriff auf fremde Sitzung |
| `GET/DELETE /api/auth/me` | verweigert | eigene Daten, Löschvorgang abgesichert | ausschliesslich eigene Daten |
| Aufgaben lesen/erstellen/ändern/löschen/abschliessen | verweigert | eigene Ressourcen; Zustandsregeln | keine fremde Ressource noch fremde Kategorie |
| Kategorien lesen/erstellen/ändern/löschen | verweigert | eigene Ressourcen | keine fremde Ressource |
| Badges, Statistik, Dashboard | verweigert | eigene Zuordnung/Werte; definierter Katalog lesbar | niemals fremde Zuordnung/Werte |
| System/DB/Secrets, interne Verwaltung | verweigert | verweigert | verweigert |

Die Benutzeridentität wird ausschliesslich aus verifizierter Sitzung im API-Dienst abgeleitet. Geschützte Felder wie Benutzer-ID, XP, Badge-Freischaltung und Statusübergänge werden serverseitig bestimmt. Kein Passwort- oder Token-Hash und keine Daten eines anderen Benutzers im DTO. Für neue Endpunkte entsprechende Matrixzeile und zwei-Benutzer-Tests einschliessen.

## 4. Risikozuordnung

CWE-Zuordnung beschreibt die jeweiligen möglichen Fehlerursachen, nicht automatisch einen nachgewiesenen Befund. Alle Risiken werden in der Abnahme berücksichtigt.

| OWASP Web 2025 | Beispielrisiko | CWE-Beispiele / Gegenmassnahme / Nachweise |
|---|---|---|
| A01 Zugriffskontrolle | Benutzertrennung, Session/CSRF, Zugriff auf andere Ressourcen | CWE-639, 862, 352, 918; Autorisierungsmatrix, Eigentümer-/Origin-Prüfungen |
| A02 Konfigurationsfehler | Debug-Endpunkte, CORS, Header, Host/Container | CWE-16, 942, 209; Konfigurationsreview, Header-Tests, DAST |
| A03 Software-Lieferkette | verwundbare Pakete/Actions, Base-Images | CWE-1104, 829; Dependabot, Dependency Review, CodeQL, Trivy, SBOM, überprüfte Quellen |
| A04 Kryptografische Fehler | Passwort-Hashing, sichere Zufallszahlen, Secret-Management/TLS | CWE-327, 326, 798; Konfigurations- und Auth-Review |
| A05 Injection | SQL/HTML/SVG/Script/Logs aus Eingaben | CWE-89, 79, 117; parametrisierte Queries, sichere Ausgabe, Tests und SAST |
| A06 unsicheres Design | unbeschränkte Auth-/E-Mail-Flows, XP-Manipulation | CWE-840, 400; Threat Model, Limit, Transaktion und Idempotenztests |
| A07 Authentifizierungsfehler | Kontoübernahme, ungeeignete Session-Lebensdauer | CWE-287, 307, 613; Auth-/Recovery-/Lebenszyklusprüfungen |
| A08 Software-/Datenintegrität | unkontrollierte Änderungen an Code/Images | CWE-345, 494; PR-Schutz, Artefakt-Digest, Cosign-Verifikation vor Einsatz |
| A09 Logging und Alerting | verdächtige Ereignisse nicht erkannt | CWE-778, 532; redigierte Sicherheits- und Audit-Ereignisse, Alarmtest |
| A10 Ausnahmebehandlung | unvollständige Transaktionen, Fail-open, Debug-Fehler | CWE-754, 755, 209; negative Integrationstests und Wiederherstellung |

| OWASP API 2023 | Schutz- und Prüfschwerpunkt |
|---|---|
| API1 Objekt-Autorisierung | IDs in Tasks/Kategorien und Zuordnungen niemals ohne Besitzerprüfung; zweites Testkonto; CWE-639/862 |
| API2 Authentifizierung | Login/Refresh/Logout/Reset/Token-Validierung, MFA und Rate Limits; CWE-287/307 |
| API3 Eigenschafts-Autorisierung | DTO-Allowlist für schreibbare Felder, kein Hash/Token/fremdes Profil im Response; CWE-915/200 |
| API4 Ressourcenverbrauch | Begrenzte Body-Grösse, Raten, Queue, Listen/Zeitraum, Timeout; CWE-400/770 |
| API5 Funktions-Autorisierung | alle nicht explizit öffentlichen API-Routen geschützt; kein App-Admin ohne nötige Funktion; CWE-862 |
| API6 Geschäftsflüsse | XP nicht wiederholt verdienen, Tasks nur einmal abschliessen, Reset/Registrierung nicht automatisiert missbrauchen; CWE-840 |
| API7 SSRF | ausgehende Verbindungen und URLs inventarisieren; keine benutzergesteuerte Server-URL, Redirect-/Egress-Kontrolle; CWE-918 |
| API8 Fehlkonfiguration | TLS, CORS, Header, Limits, Fehlerantworten, Datenvolume; CWE-16/942 |
| API9 Inventar | REST-Routen, dokumentierte öffentliche API, obsolete Routen entfernen, OpenAPI mit passendem Zugriff; CWE-1059 |
| API10 externer API-Konsum | Resend nur freigegebener Endpoint, Timeout, Fehlerkontrolle und minimierte Daten; CWE-20/252 |

## 5. Nachweise aus der Ausgangsbasis, nicht Abschlussprüfung

- `Project/Backend/FocusUp/Controllers/`: authentifizierte Controller, Anspruchs-/Objektprüfungen, ausgewählte DTOs. `ApiTests.cs`, `EndpointContractsTests.cs`: Quellcode enthält anonyme und Zwei-Benutzer-Negativtests, ausgewählte Invalid-Request-, Cookie-, Rotation-, Deletion-Prüfungen.
- `Application/Services/Auth/` und `Infrastructure/Repositories/UserRefreshTokenRepository.cs`: BCrypt, signierte Access-Tokens, gehashte zufällige Refresh-Tokens. `PasswordResetService.cs`, `PasswordResetTokenRepository.cs` und `PasswordResetTests.cs`: zeitlich begrenzte Reset-Tokens, bedingte Einmalnutzung/Transaktion.
- `TaskRepository.cs`, `UserRepository.cs` enthalten parametrisierte SQL-Anfragen. `ConsistencyTests.cs`, `TaskCompletionConcurrencyTests.cs`, `RepositoryTests.cs` und `SchemaTests.cs` enthalten Tests für Transaktionen/Integrität/Parallelität.
- Frontend enthält Vitest- und Playwright-Tests für Authentifizierung, Navigation, Aufgaben und Sitzung. Diese müssen Security-Negativfälle erweitern; ein normaler Aufgabenablauf ersetzt keine Sicherheitsprüfung.
- `Project/Frontend/focusUp/src/pages/PrivacyPolicy.vue` und `LegalNotice.vue`: vorhandene Nutzerinformationen; tatsächliche Anbieter/Datentransfers, Logs, Datenlöschung und Fristen unabhängig abgleichen.
- Im Security-PR vorgesehen/implementiert (Code- und Testnachweis noch am exakten integrierten Commit zu bestätigen): Zugriffstokens im Frontend nur im Speicher, vorhandene Alt-Tokens aus der persistenten Ablage entfernen, nicht geheimes Sitzungshinweis-Flag für Reload (keine Autorisierung), koordinierte Refresh-Aufrufe und kein Retry bei 403. Badge-SVGs werden auf zugelassene Geometrie reduziert und nicht als fremdes HTML eingebettet; Schriftarten/Icons werden lokal gebündelt. Nginx-Header einschliesslich CSP mit explizit begrenzten Quellen und `frame-ancestors` werden vorbereitet; die Freigabe von Inline-Styles ist für Vue/ECharts erforderlich und separat zu bewerten. Live-Header, Browser-/Cookie-Verhalten (auch bei blockierten Drittanbieter-Cookies) und tabübergreifende Sessions bleiben zu verifizieren.
- Nicht bestätigt: vollständige MFA- und Passwortblocklisten-Abnahme, Sitzungslebenszyklus inkl. Re-Authentifizierung und globalem Widerruf, Security-Header am produktiven Proxy, sichere Ausgabe aller Assets, TLS/Volume- und Backup-Verschlüsselung, vollständige Ereignisüberwachung, unabhängige Sicherheitstests und tatsächliche GitHub-/Railway-Einstellungen. Diese Punkte bleiben unabhängig von erfolgreichen Scanner-Jobs offen. Die anwendungsbezogenen Änderungen im selben PR können einzelne Lücken reduzieren; ihre Ergebnisse werden erst mit demselben geprüften Commit in die Matrix übernommen.

### Implementierte Härtung und Rollout-Hinweise (Security-PR)

- Verifizierte Backend-Sitzung: 15 Minuten Access-Token, serverseitig geprüfte Session-ID, atomare Einmalrotation des gehashten Refresh-Tokens, 24 Stunden Inaktivitätsgrenze (seit erfolgreicher Rotation) und unveränderliche absolute Frist von maximal 30 Tagen. Browser-Erneuerung koordiniert parallele Aufrufe. Ein Logout, Kontolöschung oder Passwort-Reset beendet die betroffenen Backend-Sitzungen; bei Passwort-Reset alle Sitzungen des Kontos. Grund für die Zeitgrenzen: persönlicher Produktivitätsdienst ohne administrative App-Rolle, kurze Bearer-Lebensdauer und sofortiger serverseitiger Entzug; die 24-Stunden-Grenze verlangt am nächsten Tag ohne Aktivität eine neue Anmeldung. Eine risikobasierte L2-Abnahme und Re-Authentifizierung sensibler Aktionen bleiben notwendig.
- Alte Access-Tokens ohne Session-ID sind nach dem Update ungültig. Ein noch gültiger Refresh-Cookie kann die Sitzung migrieren; andernfalls muss sich der Benutzer erneut anmelden. Sichere Cookies sind für HTTPS ausgelegt; ein lokaler Test verwendet ausschliesslich Loopback/Testdaten.
- Passwort-Hashing: neue und beim erfolgreichen Login aktualisierte ältere Hashes verwenden den **ASP.NET Core Identity PasswordHasher** (IdentityV3, PBKDF2-HMAC-SHA512 mit 220’000 Iterationen, zufälliger Salt und eingebettete Versionsparameter). Gleiche Passwortprüfung für Registrierung und Reset, Legacy-bcrypt wird ausschließlich nach erfolgreicher eindeutiger Prüfung migriert; bei Legacy-Passwörtern über 72 UTF-8-Bytes ist ein sicherer Passwort-Reset statt mehrdeutiger Migration nötig. Die Passwort-Blockliste und MFA sind weiterhin offene ASVS-Anforderungen.
- **Vor einem produktiven Update** eine konsistente, verschlüsselte SQLite-Sicherung und den Restore in einer getrennten Instanz prüfen. Migration 005 ergänzt die Session-Familie. Ein Downgrade der alten Backend-Software auf eine bereits aktualisierte Datenbank kann die neuen Passwort-Hashes nicht lesen. Deshalb Rollback mit nachweislich kompatiblem Datenbank-Snapshot oder geprüftem Vorwärts-Fix planen; keine Benutzerdaten leichtfertig zurücksetzen. Auch die nicht privilegierte Container-Identität muss das bestehende Railway-Volume lesen und schreiben können. Niemals produktive Daten durch Testdaten ersetzen.
- Fehler-/Header-/Ratenbegrenzungs- und Eingabeprüfungen im Backend, geschützte DTOs und Statusübergänge, sichere SVG-Geometrie, lokale Schriften und Speicherminimierung im Frontend. Auf einer isolierten Instanz geprüft; der echte Edge, HSTS, CORS, Cookie-Policy bei blockierten Drittanbieter-Cookies, Reset-Mail und Volume-Berechtigungen benötigen danach eine Betriebsabnahme. Die Anwendung nutzt weiterhin dieselbe bestehende Railway-Schnittstelle; es gibt keine automatische Produktionsfreigabe aus diesem PR.

## 6. Automatisierte Gates und Kosten

Das öffentliche Repository kann die Kernfunktionen ohne zusätzliches kostenpflichtiges Advanced-Security-Abo nutzen. Siehe [GitHub-Dokumentation zu Public-Repos](https://docs.github.com/en/billing/concepts/product-billing/github-advanced-security).

| Priorität | Baustein | Ziel / Nachweis |
|---|---|---|
| MUSS | Dependabot | Alerts und Sicherheitsupdates in Repo-Settings; versionsbasierte npm/NuGet/Docker/Actions Updates per `dependabot.yml`; Reviews nie überspringen |
| MUSS | GitHub Secret Scanning / Gitleaks | Secrets vor/nach Push erkennen; Scans nur mit redigierten Ausgaben; keine Geheimnisse in Reports |
| MUSS | Native Push Protection | Aktivierung in Repo-/Org-Settings verifizieren; Gitleaks-CI verhindert Merge, nicht Push; auch optionale lokale Hooks sind kein Ersatz |
| MUSS | CodeQL SAST | C# und JS/TS (Vue-Unterstützung nicht mit 100% Coverage verwechseln); SARIF / Code-Security-Ansicht, relevante Befunde prüfen |
| MUSS | Trivy Container Scan | unveränderliche Built-Images des Frontends/Backends prüfen, kritische und hohe Risiken blockieren gemäss dokumentierter Policy |
| SOLL | Dependency Review | neu eingeführte verwundbare Abhängigkeiten im PR erkennen |
| SOLL | OWASP ZAP | lokale isolierte Testinstanz mit synthetischen Daten; kein externer/produktiver Scanner ohne ausdrückliche Freigabe |
| SOLL | SBOM | SBOM je geprüftem Image archivieren; Zuordnung zu Commit und Image-Digest |
| SOLL | Cosign | nur vertrauenswürdige geschützte Main-/Release-Ausführung mit verifiziertem Image-Digest; manueller Opt-in, keine Herausgabe in PRs |
| SOLL | Lizenzprüfung | Lizenzinventar und Richtlinienbefunde prüfen; unbekannte Lizenz manuell klären, erforderliche Notices/Quellangebote einhalten; kein rein technisches Rechtskonformitätsversprechen |

GitHub Actions auf Standard-Runnern im öffentlichen Repo sind grundsätzlich kostenlos; Storage, besondere Runner, Registry oder Railway-/Drittanbieter-Usage können separat kostenpflichtig sein. Die separate wöchentliche Security-Prüfung scannt den Standardbranch ausserhalb einer Code-Änderung erneut; sie führt kein Deployment aus. Analyseartefakte mit kurzen Aufbewahrungsfristen, möglichst wenige Duplikatläufe und keine kostenpflichtigen GitHub-Sicherheitsprodukte automatisch buchen. Private Repos haben andere Leistungs-/Preisgrenzen. Es wird kein zusätzlicher externer Scanner-Dienst benötigt.

### Verifizierter GitHub-Stand und verbleibende Owner-Einrichtung

Am 28.12.2026 in den GitHub-Settings geprüft: **Secret Scanning/Secret Protection und Push Protection eingeschaltet**. Dependency Graph, Dependabot alerts, Dependabot security updates sowie Private Vulnerability Reporting wurden eingeschaltet und anschliessend verifiziert. Keine kostenpflichtigen Optionen verändert. Grouped Security Updates und automatische Dependency Submission blieben ausgeschaltet. Die vorhandenen Code-Scanning-Check-Schwellenwerte sind High oder höher und Standard-Alerts nur Error; paralleles CodeQL Default Setup wurde nicht aktiviert. Die versionsbasierten Updates aus der neuen `dependabot.yml` werden erst auf dem Standardbranch `main` wirksam. Eine aktivierte Einstellung ist kein Nachweis über bereits erfolgreich ausgeführte Scans.

Noch ausstehend bzw. bei späteren Änderungen erneut zu prüfen:

1. Repo **Settings → Security/Code security**: Dependency Graph, Dependabot alerts/security updates, Secret Scanning und Push Protection bei späteren Änderungen erneut prüfen; native CodeQL-Konfiguration nicht parallel zum eigenen Workflow vervielfachen.
2. **Settings → Rules → Rulesets** bzw. Branch protection: `develop` und `main` schützen. PRs, mindestens ein unabhängiges Review, gelöste Discussions, neue Freigabe bei wesentlichen Änderungen, Branch-Tip aktuell, keine Force-Pushes/Löschungen; für Maintainer keine ungeprüfte Ausnahme. Für `main` Release-/Deploy-Rechte einschränken.
3. Passende CI-Statuschecks **nach erstmaliger echter Ausführung** aus der Liste auswählen. Benötigt werden Test/Build, die blockierenden Jobs für Dependency/Secrets/SAST, Container-Sicherheit, DAST und bei entsprechender Policy weitere Artefakt-/Lizenzjobs. Erst mit tatsächlichen Namen/Ergebnissen auswählen. Ein Upload von SARIF allein garantiert kein blockierendes Gate: Code-Scanning-Ergebnisse/Schwellwerte und Merge-Schutz separat prüfen.
4. **Settings → Actions**: Standard-Token read-only; nur einzelnen erforderlichen Jobs zusätzliche Rechte, keine secrets/publish/deploy auf PRs aus Forks. Keine fremden Skripte unter `pull_request_target` mit Schreibrecht/Secrets ausführen.
5. Privates Vulnerability Reporting aktivieren und zuständige Personen festlegen. Security Alerts und Dependabot-Befunde regelmässig prüfen.
6. **Railway**: paralleles Git-Auto-Deployment deaktiviert halten, wenn GitHub-Deployment der autorisierte Pfad ist; tatsächlichen Stand prüfen. Deploy-Token ausschliesslich im geschützten Produktions-Environment. Vor Freigabe nachweisen, welche Images tatsächlich laufen, und bei signierten Images die geprüfte Signatur des Digests verifizieren. Ein manuell signiertes GHCR-Image ist **kein** Beleg dafür, dass Railway denselben Digest ausführt.

Verifizierter Stand am 28.12.2026: `develop` ist noch nicht geschützt; `main` ist geschützt und verlangt aktuell Frontend-, Backend-, Datenbank- und E2E-Checks. Die neuen Security-Gates müssen nach ihrem ersten nachgewiesenen Lauf als Pflichtchecks für beide Zielbranches eingerichtet werden. Branch-Schutz, externe Dienste, automatische Übertragung von Produktionsdaten und kostenpflichtige Optionen können nicht aus YAML allein zugesichert werden.

## 7. Release-Regeln und SemVer

Öffentliche API: dokumentierte `/api`-Routen, Ein-/Ausgabeschema, Authentifizierung, Statuscodes und relevante Semantik. Zu Anfang ist `0.x.y` eine Entwicklungsphase; diese Regel wird für stabile Releases verbindlich. Frontend/Backend führen eine einheitliche Produktversion; keine Änderung einer veröffentlichten Version. In diesem PR ist `0.1.0` als einheitlicher Entwicklungsstand in Frontend und Backend vorgesehen; das ist kein publizierter Release.

- Bei stabilen Releases: **MAJOR** für inkompatible API-/Daten-Änderungen, **MINOR** für rückwärtskompatible Funktionalität, **PATCH** für rückwärtskompatible Korrekturen, z. B. Security-Fixes; vor 1.0 Änderungen ebenfalls genau dokumentieren.
- `vMAJOR.MINOR.PATCH` oder z. B. `v0.1.0-rc.1` als Tag; Tag, Git-Commit, Frontend-/Backend-Version, Changelog und Image-Digests abgleichen.
- Branches: `feature/*` → PR an `develop`; geprüfter Stand → PR an `main`. Keine automatische Freigabe aus einem untrusted Branch. Deploy nur von geschütztem Main nach erfolgreichen Checks.
- Vor produktiver Freigabe: Security-/Quality-Gates grün, Ergebnisse geprüft, Security-Ausnahmen befristet, keine offenen kritischen/missbrauchbaren hohen Risiken, Datenmigration und Rollback/Restore nachgewiesen, Dependency- und Lizenzinventar vorhanden.
- Nach produktivem Deploy: sichere Smoke-Tests, tatsächlichen Image-/Release-Stand, TLS und Headers prüfen. Kein DAST/Lasttest gegen Produktionssystem ohne Genehmigung.
- L2-Freigabe zusätzlich: vollständige anwendbare ASVS-Matrix, dokumentierte Einschränkungen und Datenschutzprüfung. Kein automatisches Level-2-Label aufgrund bestandener Tool-Checks.

## 8. Befunde, Ausnahmen, Incident Response

| Priorität | Ziel für Bearbeitung (interne Richtlinie) |
|---|---|
| Kritisch / aktiv ausgenutzt | sofort eindämmen, produktive Freigabe blockieren, Patch/Rotation so schnell wie möglich |
| Hoch | neue Freigabe grundsätzlich blockieren; Korrekturziel 7 Tage |
| Mittel | risikobasiert, Korrekturziel 30 Tage |
| Niedrig | dokumentieren, Korrekturziel 90 Tage |

CWE, CVE (falls vorhanden), betroffene Version/Komponente, Auswirkung, Quelle/Prüfer, Abhilfemassnahme, Regressionstest und Release vermerken. Nicht öffentliche Schwachstellendetails vertraulich behandeln. Ein False Positive benötigt belastbare Begründung; Ausnahmen brauchen Verantwortliche, Ablaufdatum und kompensierende Massnahme. Abgelaufene Ausnahme schliesst kein Gate.

Historische Credential-Rotation und Vorfallbewertung bleiben als betrieblicher Prüfpunkt bestehen; konkrete Befunde ausschliesslich vertraulich behandeln. Bei Vorfall: Zugriff einschränken, Beweise datensparsam sichern, Zugangsdaten umgehend widerrufen/rotieren, betroffene Version isolieren und sicher wiederherstellen. Betroffene Konten/Sitzungen widerrufen; Verantwortliche und Vorfallzeitpunkt erfassen. Bei möglicher Verletzung der Datensicherheit umgehend Datenschutz-Bewertung nach [DSG Art. 24 / EDÖB](https://www.edoeb.admin.ch/en/databreach-4) durchführen (siehe [Datenschutz-Konzept](privacy.md)). Nach Abschluss Ursachenanalyse, Regressionstest und überprüfte Wiederherstellung dokumentieren.

## 9. Verbindliche nächste Sicherheitsabnahme

1. Pro Review die geänderten ASVS-IDs, Datenschutz- und CWE-Risiken sowie neue Negativtests notieren; bei UI-/API-Änderungen auch zwei-Benutzer-, Token-/Cookie-, Validierungs- und Ausgabefälle testen.
2. Frontend, Backend, DB und E2E auf dem exakten PR-Commit sowie die Security-Gates tatsächlich ausführen. Reports auf Secrets und Personendaten prüfen; keine produktiven Daten in öffentlichen Artefakten.
3. Bei Integration der Änderungen auf `develop` erneut testen. Unterbrechungen/Quota-Fehler/fehlende Tools nicht als bestanden zählen.
4. Vor `main`-Merge / Deployment die Releasekonfiguration, Datenwiederherstellung, tatsächliche Artefakte und Datenschutznachweise prüfen.
5. Kontrollmatrix und Betriebsnachweise aktualisieren; unabhängiges Review der wichtigsten Authentifizierungs-, Autorisierungs- und Datenschutzfälle. Erst nach bestandenen anwendbaren Level-1-/Level-2-Kontrollen darf von ASVS-L2-Erfüllung für den verifizierten Releaseumfang gesprochen werden.
