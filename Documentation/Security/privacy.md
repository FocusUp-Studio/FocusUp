# Datenschutz und Datenlebenszyklus (Schweizer DSG)

Stand 28.12.2026. Arbeitskonzept für FocusUp. Die tatsächlichen Auftragsbearbeiter, Speicherorte, Fristen, Verträge und betriebliche Umsetzung sind vor produktiver Freigabe zu verifizieren. Die vorhandene Datenschutzerklärung ist kein Beweis für Konformität; dieses Dokument ist kein fertiger Rechtstext, keine Rechtsberatung und keine Garantie der Gesetzeskonformität.

## 1. Dateninventar und Schutzklassen

Quelle: Quellcode `Project/Database/create.sql`, Migrationen, `AuthController.cs`, `PasswordResetService.cs`, `EmailService.cs`, Frontend `src/stores/authStore.ts`, `src/pages/Tasks.vue`, `src/pages/PrivacyPolicy.vue` und die produktiven Hosting-Konfigurationen (letztere müssen vom Owner überprüft werden). Freitext kann z. B. Gesundheits-, religiöse oder andere besonders schützenswerte Angaben enthalten, auch wenn diese Angaben nicht gezielt abgefragt werden.

| Datenklasse / Daten | Zweck und Ort | Empfänger/Zugriff | Retention / Löschziel (Vorschläge, noch freizugeben) |
|---|---|---|---|
| Öffentlich: statische Webseite und Badge-Katalog ohne Kontozuordnungen | Website und Gamification; Frontend statisch, Badge-Katalog in SQLite | öffentlich bzw. authentifizierte Katalogleser | solange benötigt |
| Vertraulich: Benutzer-ID, Name, E-Mail, Kontozeitpunkte | Konto, Login, Support; Tabelle User / Backend | Benutzer selbst; beschränktes Betriebspersonal, Hosting-Auftragsbearbeiter | bei Kontolöschung sofort aus aktiven Systemen löschen, rechtlich gerechtfertigte Ausnahmen separat |
| Vertraulich, potenziell besonders schützenswert: Titel, Beschreibung, Kategorien, Fälligkeit, Dauer | Aufgabenverwaltung; Task/Category SQLite | Benutzer selbst; nur technisch notwendiger Zugriff Betrieb | tatsächliche Funktion zum Löschen, Konto-Löschung kaskadierend prüfen |
| Vertraulich: TaskLog, XPEvent, UserStats und UserBadge/Zeiten | Fortschritt, Statistik, Freischaltungen | Benutzer selbst; Betrieb bei Bedarf | mit Konto-/Aufgabenlöschung konsistent löschen bzw. nur begründet und transparent aufbewahren |
| Streng vertraulich: Passwort-Hashes, JWT-Signierschlüssel, Datenbank-/Deploy-/Mail-Secrets | Authentifizierung und Betrieb; DB bzw. Secret Store | jeweils minimal berechtigte Komponente/Person | Passwortwechsel, Vorfall und Kontolöschung; betroffene Secrets sofort rotieren; keine Klartextpasswörter speichern |
| Streng vertraulich: Access-, Refresh- und Reset-Tokens, Refresh-/Reset-Hashes | Sitzung/Recovery; Browser-Speicher (Access-Token im Arbeitsspeicher des neuen Frontends), Cookie, SQLite, E-Mail-Reset | Benutzer, API; Reset-Nachricht durch E-Mail-Auftragsbearbeiter | Gültigkeit und Widerruf erzwingen; abgelaufene, benutzte oder widerrufene Tokens zeitnah physisch bereinigen (Ziel: täglich); Backup-Fristen beachten |
| Vertraulich: browserseitige Benutzer- und Auswahlzustände | Nutzerfreundliche UI; z. B. `checkedTasks_`-Schlüssel, UI-Modus | Browserprofil des Benutzers | sitzungsbezogene Daten bei Logout/Kontowechsel/Löschung entfernen; keine Auth-Geheimnisse unnötig persistent speichern |
| Vertraulich: Reset-E-Mail und Zustellmetadaten | Passwortwiederherstellung; Resend / Empfängerpostfach | Resend und E-Mail-Empfänger | Vertrags-/Providerfristen minimieren, kein zusätzlicher interner Nachrichtenarchivierungszwang |
| Vertraulich: IP-/Zeit-/Geräte-Metadaten, technische Logs | Verfügbarkeit, Missbrauchserkennung, Fehlerdiagnose; Proxy/Hosting/API | eingeschränkter Betrieb | Vorschlag 30 Tage regulär, bei konkretem Vorfall begründet länger; keine sensiblen Request-Bodies, URLs mit Token oder Cookies protokollieren |
| Streng vertraulich: SQLite-Backups | Wiederanlauf; nur geschützten Backup-Speicher verwenden | eingeschränkter Betrieb/zugelassener Backup-Auftragsbearbeiter | Vorschlag 30 Tage rollierend, verschlüsselt, danach löschen; vor Freigabe Restore und Umgang mit bereits gelöschten Konten prüfen |

**Schutzstandard je Klasse:** Minimaler Zugriff (Rollen und Autorisierung), Zweckbindung, definierte Lebensdauer, Integritätskontrollen, HTTPS bei Transport, datensparsame Ausgaben; vertrauliche Daten zusätzlich geschützte Volumes/Backups und kein öffentliches Caching/Logging. Streng vertrauliche Secrets im Secret Store, gehashte Authentifizierungsgeheimnisse soweit technisch geeignet, getrennte Schlüssel, Rotation, kein Zugriff für unprivilegierte Nutzer. Nur synthetische Daten für CI, DAST, lokale Reproduktion und Artefakte.

Entwicklung, Test, DAST und Produktion trennen. Keine echten E-Mail-Adressen im Testmailer, keine produktiven Datenbankkopien in GitHub, keine Secrets in `VITE_*` (werden im Client ausgeliefert) oder in Images.

## 2. Anforderungen aus DSG / DSV

Massgeblich sind insbesondere die konsolidierte SR 235.1 und SR 235.11; ergänzend der [amtliche Gesetzestext AS 2022 491](https://www.fedlex.admin.ch/eli/oc/2022/491/de):

- [DSG Art. 6](https://www.fedlex.admin.ch/redirect/rs/235.1/de) – verhältnismässige, transparente, zweckgebundene Bearbeitung; Daten minimieren und löschen/anonymisieren, wenn nicht mehr erforderlich. Richtigkeit prüfen.
- Art. 7 – Datenschutz durch Technikgestaltung und Voreinstellungen: Aufgaben und Profile standardmässig privat, nur notwendige Datenfelder, minimale Telemetrie/Weitergabe.
- Art. 8 / [DSV Art. 1 ff.](https://www.fedlex.admin.ch/eli/cc/2022/568/de) – risikogerechte technische/organisatorische Datensicherheit (Vertraulichkeit, Integrität, Verfügbarkeit, Nachvollziehbarkeit); Schutzbedarf und Wirksamkeit regelmässig bewerten.
- Art. 9 – Auftragsbearbeitung nur unter rechtlich zulässigen Bedingungen; vertraglich geeignete Sicherheitsmassnahmen, Unterauftragsbearbeiter und Kontrollrechte sicherstellen. [EDÖB zur Auftragsbearbeitung](https://www.edoeb.admin.ch/en/outsourcing-of-data-processing).
- Art. 12 – Verzeichnis der Bearbeitungstätigkeiten führen, sofern keine Ausnahme nach DSG/DSV greift. Das Inventar in Abschnitt 1 ist eine Grundlage, noch kein vollständiges Betriebsverzeichnis; Verantwortliche, Zweck, Betroffenengruppen, Empfänger, Auslandstransfers, Fristen und Massnahmen ergänzen. Ausnahme und allfällige besonders schützenswerte Bearbeitung gesondert prüfen.
- Art. 16 ff. – Datenexporte ins Ausland nur bei zulässigen Voraussetzungen (Angemessenheit/Garantien, ggf. gesetzliche Ausnahmen); Region, Unterauftragsbearbeiter, Zugriffsorte und tatsächliche Rechtsgrundlagen prüfen.
- Art. 19/20 – transparent informieren, insbesondere über Verantwortliche/Kontakt, Bearbeitungszwecke, Empfänger bzw. Empfängerkategorien sowie bei Auslandbekanntgabe Zielland und gegebenenfalls Garantien/Ausnahmen. [EDÖB zur Informationspflicht](https://www.edoeb.admin.ch/en/duty-to-provide-information).
- Art. 21 – bei automatisierten Einzelentscheidungen mit rechtlichen oder vergleichbar erheblichen Auswirkungen besondere Informations-/Überprüfungsrechte prüfen. Die derzeitige Gamification ist nach Zweckbeschreibung keine solche Entscheidung; bei Erweiterungen neu bewerten.
- Art. 22/23 – Datenschutz-Folgenabschätzung bei voraussichtlich hohem Risiko, ggf. vorgängige Konsultation; bei sensiblen Aufgabeninhalten, Minderjährigen, Profiling-Ausbau, neuer Analytik oder neuen Empfängern Risikoanalyse neu durchführen.
- Art. 24 – Verletzung der Datensicherheit bei voraussichtlich hohem Risiko dem EDÖB so rasch wie möglich melden; Betroffene informieren, soweit zum Schutz erforderlich oder vom EDÖB verlangt. Nicht mit einer pauschalen DSGVO-72-Stunden-Frist verwechseln. [EDÖB: DataBreach](https://www.edoeb.admin.ch/en/databreach-4).
- Art. 25 ff. – Zugang/Auskunft über eigene Personendaten ermöglichen; Auskunft grundsätzlich innert 30 Tagen, Ausnahmen/Fristverlängerung nach DSV prüfen. Art. 28/29 Datenherausgabe/-übertragung bei Voraussetzungen; Art. 32 Berichtigung/Löschung bei einschlägigen Voraussetzungen. Identität angemessen verifizieren, keine unnötigen zusätzlichen Ausweiskopien.

Das DSG unterscheidet sich von der EU-DSGVO. Deren allfällige Anwendbarkeit ist separat zu klären. Kein pauschaler Einwilligungszwang für sämtliche Bearbeitungen aus dem Schweizer DSG ableiten; Informationspflicht und Rechtfertigung je Bearbeitung prüfen.

## 3. Auftragsbearbeiter und Ausland

| Anbieter / Dienst | Zweck nach Projekt | Vor Freigabe zu klären |
|---|---|---|
| Railway (geplantes/aktuelles Hosting gemäss Deployment-Konfiguration) | Frontend, API, Datenvolume, Verfügbarkeit/Logs | tatsächliche Region, Daten- und Backup-Ort, Zugriffsstandorte, DPA/Datenschutzgarantien, Logretention, Subprozessoren, Rückgabe/Löschung |
| Resend (Mailservice im Code) | E-Mail für Kontowiederherstellung | DPA, tatsächliche Speicher-/Zugriffsorte, Subprozessoren, Mail- und Logaufbewahrung; nur Empfänger und notwendiger Wiederherstellungstext senden |
| Externe Schrift-/Ressourcenanbieter (Ausgangsbasis: Google-Fonts-Import; im Security-PR auf lokal gebündelte Schrift/Icons umgestellt) | Schriftdarstellung im Browser | im ausgelieferten Build nachweisen, dass keine entsprechenden externen Schrift-/Icon-Requests entstehen; Lizenz-/Notice-Pflichten wahren; bei erneuter externer Integration Auslandtransfer, Anbieter/Region und nötige Information vorab prüfen |
| GitHub (öffentliches Quellcode-Repository, CI) | Entwicklung, Security-Checks, Artefakte | keine produktiven Personendaten, Logs, DBs oder Secrets; Artefakte kurze Fristen, Zugriff minimiert; vereinbarte Anbieterbedingungen und etwaige personenbezogene Daten von Mitwirkenden dokumentieren |

Die tatsächlichen Regionen/Verträge werden nicht aus dem Quellcode abgeleitet. Im PR wurde die Datenschutzerklärung an die lokale Auslieferung der Schrift/Icons angepasst; weiterhin müssen alle tatsächlichen Verarbeitungen und Auftragsbearbeiter abgedeckt werden. Keine Behauptung der Angemessenheit einer Region oder Anbieterzertifizierung ohne aktuellen Nachweis. Bei regelmässigen Auslandsübermittlungen passende Regelung gemäss Art. 16 ff. und DSV-Anhang 1 (ggf. DP-Klauseln, ergänzende Massnahmen) vorab prüfen; Datenschutzerklärung entsprechend aktualisieren.

## 4. Nutzerrechte: Technik und organisatorischer Prozess

- Bestehende Funktion `DELETE /api/auth/me` ermöglicht Kontolöschung. Repo-Schema enthält Foreign-Key-Cascades, Tests prüfen einige Tabellen; vollständige Löschkette inklusive Passwort-Reset, Logs, Browserzustand, Sitzungswiderruf und Backups auf exaktem Release prüfen. Kein produktiver Löschtest.
- Nutzerkontakt: über den im Impressum und in der Datenschutzerklärung vorgesehenen Projektkontakt. Eingangsdatum protokollieren, Identität zweckmässig authentifizieren, Datenfelder bestimmen, Rechte prüfen, Auskunft/Berichtigung/geeigneten Export/Löschung sicher abwickeln. Keine Daten anderer Nutzer und keine eigenen Passwort-Hashes, internen Secrets oder Zutrittsinformationen herausgeben.
- Auskunft/Export sollte strukturiert, maschinenlesbar und sicher (z. B. geschützter JSON-/CSV-Export) verfügbar sein. Solange Self-Service fehlt, dokumentierte manuelle Erfüllung; kein unsicherer Versand per offenem Link/E-Mail-Anhang.
- Backups getrennt von aktivem Konto behandeln; kurze Rotation, Zugriff ausschliesslich bei notwendiger Wiederherstellung. Bei Restore bereits vollzogene Löschungen erneut durchsetzen; minimalen Löschabgleich ohne überschüssige Daten dokumentieren.
- Angaben in der vorhandenen Datenschutzerklärung gegen dieses tatsächliche Verzeichnis und die live beobachteten Provider-/Cookie-/Storage-Konfigurationen abgleichen und von den Verantwortlichen freigeben lassen.

## 5. Incident-Runbook (Art. 24 DSG)

1. Vorfallzeitpunkt, Detektion, betroffene Systeme/Version, Kategorien und mögliche Zahl Betroffener, Folgen und Zugriffspfad erfassen; keine sensiblen Details in öffentlichen Issues/PRs.
2. Eindämmen: Zugriff/Schlüssel widerrufen, betroffene Komponenten abtrennen, Sessions invalidieren, bei Bedarf Wiederherstellung; Integrität und nachvollziehbare Dokumentation sicherstellen.
3. Verantwortliche sofort informieren. Mit ihnen Wahrscheinlichkeit/Schwere der Auswirkungen auf Persönlichkeit/Grundrechte prüfen und Entscheidung dokumentieren. Bei voraussichtlich hohem Risiko EDÖB unverzüglich mit geeigneten Angaben gemäss Gesetz informieren; fehlende Details nachreichen. EDÖB-Meldeportal: [DataBreach](https://www.edoeb.admin.ch/en/databreach-4).
4. Betroffene informieren, wenn zu ihrem Schutz erforderlich oder vom EDÖB angeordnet. Auftragsbearbeiter auf unverzügliche Benachrichtigung der Verantwortlichen verpflichten.
5. Ursachen, Patch, Wiederanlauf, Regressionstest, Zeitpunkt, Entscheidung über Meldung/Nichtmeldung und Massnahmen zur Wiederholungsvermeidung dokumentieren. Keine Vorfallinformationen länger oder umfangreicher behalten als erforderlich; rechtliche Vorgaben beachten.

## 6. Abnahmeliste vor produktiver Freigabe

- [ ] Verantwortliche, Ansprechpartner und Befugnisse bestätigt; Datenschutzerklärung entspricht tatsächlichem Betrieb.
- [ ] Dateninventar, Schutzbedarf und ggf. Bearbeitungsverzeichnis/DSFA dokumentiert.
- [ ] Provider-/Transfer-/Subprozessoren-Check samt Verträgen und Backup-Ort bestätigt.
- [ ] TLS, Zugangsschutz, Verschlüsselung der Daten bei Speicherung/Backup, Sicherungs- und Restoreprüfung, keine unnötige Telemetrie.
- [ ] Nutzerrechte-Prozess inklusive verifizierter Konto- und Sitzungs-Löschung sowie Wiederherstellung aus Backup.
- [ ] Fristen/automatische technische Bereinigung für Tokens, Logs und Backups festgelegt, implementiert und nachgewiesen.
- [ ] Log-Schutz, Warnungen, Meldewege/Übung und verantwortliche Personen.
- [ ] CI-/ASVS-Prüfmatrix auf dem tatsächlichen Release-Commit vollständig abgenommen.

Mechanische Checks wie CodeQL, ZAP, Trivy und Gitleaks helfen als technische Belege, prüfen den Schweizer DSG-Betriebsprozess aber nicht vollständig.
