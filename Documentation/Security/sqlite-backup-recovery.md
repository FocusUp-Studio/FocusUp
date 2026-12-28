# FocusUp – SQLite-Backup und Wiederherstellung

## Ziel und Architektur

Gemäss [Security & Quality Guidelines](../security-quality-guidelines.md#9-docker-und-railway-security) benötigt FocusUp konsistente tägliche SQLite-Sicherungen, 30 Tage Aufbewahrung sowie ein überprüfbares Recovery-Verfahren. RPO ≤ 24 Stunden und RTO ≤ 1 Stunde sind **Betriebsziele**; sie sind noch nicht auf Railway mit echten Daten und Ausfallbedingungen nachgewiesen.

Der neue, nur ausdrücklich aktivierbare Hintergrunddienst verwendet den offiziellen [SQLite Online Backup API](https://learn.microsoft.com/de-de/dotnet/standard/data/sqlite/backup) über `Microsoft.Data.Sqlite.BackupDatabase`. Er kopiert keine laufende Datenbankdatei und keine WAL-Datei mit einem Dateikopierbefehl. Eine eigene, nur lesende Verbindung erstellt eine konsistente SQLite-Snapshot-Datei inklusive der zum Snapshot gehörenden bereits bestätigten Daten. Während dieser kurzen Kopie können gemäss der Microsoft-Dokumentation Schreibzugriffe blockiert werden; Latenz und Sperrzeiten müssen mit realistischen Daten im Staging gemessen werden.

Ablauf:

1. Beim Start wird eine kürzlich erstellte Sicherung vollständig auf einer Wegwerfkopie verifiziert, andernfalls sofort ein Backup gestartet. Danach prüft der Dienst alle 15 Minuten, ob seit dem letzten erfolgreichen Sicherungszeitpunkt bereits 23 Stunden vergangen sind.
2. Schnappschuss ohne Abhängigkeit zu Journaldateien, SQLite-`integrity_check`, `foreign_key_check`, erwartetes FocusUp-Schema und vorhandene Migrationshistorie prüfen.
3. In eine neue, verschlüsselte Datei mit dem Format `FUBAK001` schreiben: pro Backup zufälliges Salt, HKDF-SHA256, AES-256-GCM mit authentifiziertem Header (Grösse, UTC-Zeit), eindeutiger Nonce pro 1-MiB-Block und 128-Bit-Authentifizierungstag. Die Daten werden stückweise verarbeitet. Kein Passwort-/JWT-/Resend-Schlüssel wird zum Backup-Schlüssel umfunktioniert.
4. Die verschlüsselte Datei vollständig in ein separates privates temporäres Verzeichnis entschlüsseln. Authentizität, Integrität, Fremdschlüssel, Schema, Migrationshistorie und binären SHA-256-Abgleich mit dem erzeugten Snapshot prüfen. Erst danach die geprüfte `.fubak.partial` im Zielverzeichnis atomar zur finalen `.fubak` umbenennen.
5. Nur nach einem erfolgreich erzeugten und verifizierten automatischen Backup werden eindeutig benannte eigene Sicherungsdateien entfernt, die **älter als genau 30 Tage** sind. Keine Löschung anderer Dateien oder des aktiven Datenbankfiles. Bei Fehlern wird die letzte vorhandene Sicherung erhalten und der Hintergrunddienst versucht die Arbeit erneut. Fehlgeschlagene Löschungen werden gemeldet. Bei der manuellen Backup-Erstellung findet keine Retention-Löschung statt.
6. Im normalen Betrieb werden die temporären unverschlüsselten Snapshot- und Restore-Dateien gelöscht. Bei einem abrupten Prozessabbruch kann temporärer Klartext bis zur Wiederherstellung bzw. Vernichtung der Container-Umgebung zurückbleiben; temporärer Speicher muss ebenfalls privat, vom Webroot getrennt und auf einem verschlüsselten Datenträger liegen.

Eine komprimierte oder kopierte Datenbank ist kein verifizierter Restore. Ein geplanter Lauf zählt erst bei erfolgreichem Abschluss. Eine Prüfung der ursprünglichen Backup-Datei ersetzt nicht die fachliche Abnahme eines vollständigen Wiederanlaufs.

## Produktion: Freischalten durch den Betriebsverantwortlichen

1. Bestehendes Datenvolume auf Railway prüfen: laut [Deployment-Dokumentation](../DocumentationPhases/16_deployment_documentation.md) ist `/app/Data` der persistente Mount, `productivity_game.sqlite` die aktive Datei. Exakte Konfiguration, freie Kapazität und Schreibrechte der nicht privilegierten App-Identität überprüfen. **Kein Root-Betrieb, keine Ersetzung vorhandener Betriebsdaten.**
2. Einen neuen zufälligen 256-Bit-Schlüssel im geschützten Secret Store erzeugen (z. B. lokal `openssl rand -base64 32` ohne Shell-Tracing). Den Wert als geschützte Railway-Variable hinterlegen und eine getrennte, zugriffsbeschränkte Kopie im Passwort-/Secret-Manager aufbewahren. Schlüssel und Backups nie gemeinsam an unberechtigte Personen übermitteln, nie in Git, Actions-Artefakte oder Logs aufnehmen.
3. Für das bestehende Backend folgende Variablen ergänzen. Die vorhandene `ConnectionStrings__DefaultConnection` **nicht ohne Prüfung ändern**.

| Variable | Wert |
| --- | --- |
| `Backup__Enabled` | `true` |
| `Backup__Directory` | `/app/Data/backups` |
| `Backup__EncryptionKey` | **32 kryptografisch zufällige Bytes, Base64-codiert** (Secret) |
| `Backup__MinimumFreeBytes` | optional, mindestens `67108864` (64 MiB), Standard 64 MiB |

Ohne `Backup__Enabled=true` läuft kein automatischer Sicherungsdienst. Bei aktivierter, aber fehlender oder ungültiger Konfiguration bricht die Initialisierung ab. Das Zielverzeichnis muss absolut, privat (Unix-Modus 0700), frei von Symlinks und ausserhalb des Webroots sein; die aktiven Datenbankdateien dürfen nicht im Backup-Ziel liegen. Auf Windows müssen die NTFS-Zugriffslisten durch den Betreiber separat geprüft und auf das Dienstkonto eingeschränkt werden. Linux-Dateimodi werden dort nicht simuliert.

Der Dienst schützt Platz auf dem Live-Volume durch eine konservative Freiraumprüfung mit Reserve und einem zweiten Check nach dem Snapshot. Die Prüfung berücksichtigt mindestens die dreifache geschätzte Snapshotgrösse plus Reserve auf beiden verwendeten Dateisystemen. Sie ersetzt keine Überwachung tatsächlicher Provider-Quotas und der Datenbankentwicklung. Der Platzverbrauch kompletter verschlüsselter täglicher Backups ist annähernd die Datenbankgrösse mal 31–33 (zuzüglich Datenbank, WAL und temporärer Daten). Bei knappem Speicher nicht die Reserve verkleinern oder alte geprüfte Backups ungeplant löschen; die Kapazität rechtzeitig planen und die zusätzliche externe Sicherung in Betrieb nehmen. Wenn die Sicherung fehlschlägt, wird keine erfolgreiche Sicherung vorgetäuscht.

4. Neu bereitstellen erst nach kontrolliertem Test. Im Railway-Log muss die Meldung `FocusUp SQLite encrypted backup created and restored successfully` sichtbar sein. Bei `SQLite backup attempt failed` oder `retention cleanup failed` unverzüglich Ursache beheben. Erfolgsmeldungen enthalten Zeitpunkte und Anzahlen, aber keine Nutzerdaten, Dateinamen der Benutzer, Datenbankverbindung oder Schlüssel. Überwachung so einrichten, dass ausbleibende erfolgreiche Sicherungen spätestens nach 24 Stunden alarmieren; eine reine Prozess-Liveness reicht nicht.
5. Den ersten Snapshot aus dem abgeschirmten, autorisierten Betriebszugang auf eine Wegwerfkopie zurückspielen und RPO/RTO messen. Anschliessend externe Kopie wie unten beschrieben einrichten.

## Erstellen, Wiederherstellen und Überprüfen (nur Betriebszugang)

Die Kommandos starten **keinen HTTP-Server, keine Migrationen und keinen Mailversand**. Sie sind keine öffentliche API. Schlüssel nur im geschützten Prozesskontext bereitstellen, nicht als Kommandozeilenargument. Die Pfade unten stehen für kontrollierte, private Arbeitsorte:

```sh
# Manuelles konsistentes Backup vor einer geplanten Migration (bestehende
# Verbindungsvariable und Backup-Variablen des laufenden Dienstes verwenden).
dotnet FocusUp.dll backup-create

# Authentifizierung, Entschlüsselung und SQLite-Integrität auf Wegwerfkopie:
# SNAPSHOT auf den konkreten Dateipfad des ausgewählten Backups setzen.
dotnet FocusUp.dll backup-verify "$SNAPSHOT"

# Verifizierte neue, private SQLite-Kopie ausgeben. Das Elternverzeichnis
# muss absolut und privat sein. Ein neues zufälliges Unterverzeichnis wird
# erstellt, nie ein bestehender Datenbankpfad überschrieben:
dotnet FocusUp.dll backup-restore-copy "$SNAPSHOT" /tmp/focusup-restore-lab
```

Der Restore-Dateiname wird nach erfolgreicher Prüfung ausgegeben. Die Datei ist **Klartext** und darf nur in der privaten Wiederherstellungsumgebung verbleiben. Nach dem Test die Kopie kontrolliert entfernen. Fehler liefern einen von Null verschiedenen Exitcode. Die alte produktive SQLite-Datei bleibt unverändert.

Vor einer Migration muss ein bereits verifizierter Snapshot **vor der Änderung** verfügbar sein; der automatische Dienst beginnt erst nach den Startmigrationen und ist deshalb kein Ersatz für ein Pre-Migration-Backup. Beim ersten Upgrade auf eine Version mit diesen Kommandos zuerst mit einem freigegebenen, bereits vorhandenen konsistenten Backup-Verfahren sichern, da die alte Binärdatei die neuen Kommandos noch nicht unterstützt. Der Betriebsverantwortliche muss Image- und Datenbankschema-Kompatibilität vor dem Update belegen.

## Notfall- und Restore-Drill

- Incident erfassen und Produktionsschreibzugriffe bei einem tatsächlichen Recovery kontrolliert stoppen. Das vorhandene Volume nicht löschen oder überschreiben.
- Exakten zum Snapshot passenden Backup-Schlüssel und kompatible Image-Version beschaffen. Bei Schlüsselrotation alte Schlüssel für die Aufbewahrungsdauer der zugehörigen Sicherungen getrennt und geschützt aufbewahren. Ein verlorener Schlüssel macht die verschlüsselten Backups unbrauchbar.
- `backup-verify`, dann `backup-restore-copy` ausführen. In einer getrennten autorisierten Staging-Instanz ohne öffentliche URL, ohne echte E-Mail-Zustellung und ohne produktive externe Zugangsdaten mit der Kopie testen. Migrationszustand, repräsentative Daten, Authentifizierung, Aufgaben, XP/Badges, Konsistenz und Healthcheck prüfen. Produktive Datensätze nicht für CI oder allgemeine Testartefakte verwenden.
- Wiederherstellung alter Daten kann zuvor gelöschte Konten wiederherstellen. Vor einem produktiven Umschalten Löschvorgänge und Datenschutzpflichten erneut anwenden, alte Sitzungen und Reset-Tokens kontrolliert widerrufen und den aktuellen Secret-/Sicherheitsstand prüfen. Berechtigungen und Freigabe protokollieren.
- Eine Umschaltung auf das geprüfte neue Volume oder eine geprüfte Vorwärtskorrektur erfolgt nur nach separater Freigabe. Ein Container-Image-Rollback allein setzt SQLite-Migrationen nicht zurück.
- Restore-Test vor jedem migrationsrelevanten Release und mindestens monatlich durchführen. Für den RPO die Differenz zwischen angenommener Ausfallzeit und authentifiziertem Snapshot-Zeitpunkt messen. Für den RTO die Zeit von Incident-Feststellung bis zur vollständig abgenommenen Dienstwiederherstellung messen und dokumentieren. Testdatensatzgrösse, Restore-Dauer, Migration, Smoke-Test und Ergebnis protokollieren (ohne Nutzerdaten).

| Nachweis | Stand |
| --- | --- |
| Konsistente Online-Sicherung und isoliertes Restore einschliesslich WAL | automatisierte synthetische xUnit-Tests |
| Authentifizierte Verschlüsselung, fehlerhafte Schlüssel/Dateien, Retention-Grenze, Kapazitätsfehler, erneuter Start | automatisierte synthetische xUnit-Tests |
| Tatsächliche tägliche Sicherung auf Railway, externe Kopie und Betriebsalarm | nicht eingerichtet oder verifiziert |
| RPO ≤ 24 h / RTO ≤ 1 h unter tatsächlichen Betriebsbedingungen | offen; mit Recovery-Drill messen |

## Unabhängige externe Kopie (Betriebsentscheidung offen)

Die verschlüsselten Dateien auf `/app/Data/backups` liegen standardmässig auf **demselben Volume wie SQLite**. Das schützt gegen viele Anwendungs-/Migrationsfehler, nicht verlässlich gegen Verlust des gesamten Volumes, Projektlöschung, Ransomware oder Verlust des Zugangs. 30-Tage-Retention auf demselben Volume ist daher keine unabhängige Sicherung. Vor Freischaltung des produktiven Betriebs zusätzlich einen getrennten, zugriffsbeschränkten und auf Verschlüsselung/Persistenz geprüften Zielort konfigurieren:

| Option | Konkreter Ablauf | Abgrenzung/Kosten |
| --- | --- | --- |
| Railway Volume Backups zusätzlich aktivieren | Backend-Service → Backups → täglichen, wöchentlichen und monatlichen Zeitplan prüfen/aktivieren. Test nur mittels Restore in **neuen** Service (vor Start dort externe Zugangsdaten entfernen). | Laut [Railway-Dokumentation](https://docs.railway.com/volumes/backups) werden Tages-/Wochen-/Monatssicherungen 6/27/89 Tage aufbewahrt; Tageskopien allein erfüllen 30 Tage nicht. Storage wird berechnet. Wiping kann alle Backups eines Volumes löschen; kein unabhängiger Offsite-Ersatz. |
| Unabhängiges privates Object Storage (z. B. Infomaniak Object Storage oder anderer geeigneter S3-kompatibler Dienst) | Autorisierten Betriebsjob auf separatem vertrauenswürdigem Host ausführen: ausschliesslich abgeschlossene `.fubak`-Dateien per geschütztem Railway-Dateizugriff herunterladen, SHA-256 prüfen, mit eigenem minimal berechtigtem Upload-Zugang in privates Ziel kopieren, herunterladbare Kopie stichprobenweise erneut mit `backup-verify` verifizieren. Täglich nach erfolgreichem Snapshot, Lebensdauer mindestens 30 Tage, Versions-/Löschschutz und Alarm bei Übertragungsfehlern einrichten. | Anbieter, Region, Zugriffsrechte, DPA und DSG-Anforderungen vor Freigabe prüfen; Storage-/Transferkosten hängen vom tatsächlichen Volumen ab. Backup-Schlüssel separat halten, nie in der Bucket-Konfiguration. |
| Bereits vorhandenes unabhängiges Backup-Medium | Gleiches Export-/Prüfverfahren auf freigegebenen, verschlüsselten NAS oder gesichertem getrenntem Backup-Server. Zugriffskonto auf das Ziel begrenzen; Medienwechsel / Wiederherstellbarkeit überwachen. | Kein neuer Tarif erforderlich, falls geeignete Infrastruktur schon existiert. Nicht auf denselben Host oder dieselbe Platte kopieren. |

Nach erfolgreichem Export nur die dafür vorgesehenen lokalen temporären Kopien beseitigen. Nie echte Daten oder Backup-Dateien als öffentliche GitHub-Release-Datei, in Git, in Actions-Artefakten oder per ungeschütztem Link verbreiten.

Die Änderungen hier konfigurieren **keinen** externen Dienst, keinen realen Railway-Account, kein kostenpflichtiges Speichervolumen und keinen Netzwerkexport. Die vollständige produktive Backup-/Recovery-Freigabe setzt überprüfte externe Kopien und Alarmierung voraus.

## Referenzen

- [SQLite Online Backup API](https://www.sqlite.org/backup.html)
- [Microsoft.Data.Sqlite Online Backup](https://learn.microsoft.com/de-de/dotnet/standard/data/sqlite/backup)
- [Railway Volume-Backups](https://docs.railway.com/volumes/backups) und [Volume-Grenzen](https://docs.railway.com/volumes/reference)
- [Railway Dateizugriff](https://docs.railway.com/volumes/reference#caveats)
