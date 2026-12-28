# Backend – SQL-Hotspot-Belege

Baseline: 81 S2077 High-Hotspots aus der tatsächlichen SonarQube-Community-Analyse (Quellbaum `e55aeea0683bf88c292e339894035b5bbf1dc894`). Diese Stellen werden durch feste SQL-Anweisungen umgebaut, nicht in Sonar als sicher markiert.

Ursache: `_tableName` war ein veränderbares Feld aus den Repository-Konstruktoren. Die Konstruktoren verwendeten zwar fixe Tabellennamen, aber der Scanner konnte die Herkunft nicht beweisen. Eingabewerte wurden bereits parametrisiert. Die neue Implementierung enthält keine String-Interpolation in den Repository-SQL-Kommandos und der gemeinsam verwendete `Delete(int id)`-Pfad verwendet einen geschlossenen Enum-Switch mit konstanten SQL-Anweisungen und gebundenem `@id`. Neue Tabellen erfordern eine bewusste Codeänderung.

Die Tabelle dokumentiert jeden ursprünglichen Finding separat. «Literal» bedeutet strukturell überprüft, nicht manuell im SonarQube-UI als sicher erklärt. Der anschliessende echte lokale Scan bestätigte 0 verbleibende S2077-Hotspots.

| Datei | Baseline-Zeile | Kandidat-Zeile | Fixe SQL-Operation / Tabelle | Platzhalter |
|---|---:|---:|---|---|
| `BadgeRepository.cs` | 19 | 19 | SELECT `Badge` (Literal) | `@id` |
| `BadgeRepository.cs` | 38 | 38 | SELECT `Badge` (Literal) | – |
| `BadgeRepository.cs` | 54 | 54 | SELECT `Badge` (Literal) | `@ruleType` |
| `BadgeRepository.cs` | 70 | 70 | INSERT / SELECT `Badge` (Literal) | `@created_at` `@description` `@name` `@primary_color` `@rarity` `@rule_type` `@rule_value` `@secondary_color` |
| `BadgeRepository.cs` | 93 | 93 | UPDATE `Badge` (Literal) | `@description` `@id` `@name` `@primary_color` `@rarity` `@rule_type` `@rule_value` `@secondary_color` |
| `BadgeRepository.cs` | 113 | 113 | SELECT `Badge` (Literal) | `@name` |
| `BaseRepository.cs` | 34 | 45–72 | Geschlossener Enum-Switch: 10 feste DELETE-Anweisungen | `@id` |
| `CategoryRepository.cs` | 17 | 17 | SELECT `Category` (Literal) | `@id` |
| `CategoryRepository.cs` | 34 | 34 | SELECT `Category` (Literal) | `@user_id` |
| `CategoryRepository.cs` | 51 | 51 | INSERT / SELECT `Category` (Literal) | `@color` `@name` `@user_id` |
| `CategoryRepository.cs` | 68 | 68 | UPDATE `Category` (Literal) | `@color` `@id` `@name` |
| `CategoryRepository.cs` | 83 | 83 | DELETE `Category` (Literal) | `@id` |
| `CategoryRepository.cs` | 94 | 94 | SELECT `Category` (Literal) | `@id` |
| `CategoryRepository.cs` | 110 | 110 | SELECT `Category` (Literal) | `@name` `@user_id` |
| `PasswordResetTokenRepository.cs` | 21 | 21 | SELECT `PasswordResetToken` (Literal) | `@id` |
| `PasswordResetTokenRepository.cs` | 41 | 41 | INSERT / SELECT `PasswordResetToken` (Literal) | `@created_at` `@expires_at` `@recent` `@token_hash` `@user_id` |
| `PasswordResetTokenRepository.cs` | 70 | 70 | UPDATE `PasswordResetToken` (Literal) | `@now` `@token_hash` |
| `PasswordResetTokenRepository.cs` | 87 | 87 | SELECT `PasswordResetToken` (Literal) | `@token_hash` |
| `PasswordResetTokenRepository.cs` | 101 | 101 | UPDATE `PasswordResetToken` (Literal) | `@now` `@user_id` |
| `TaskLogRepository.cs` | 19 | 19 | SELECT `TaskLog` (Literal) | `@id` |
| `TaskLogRepository.cs` | 37 | 37 | SELECT `TaskLog` (Literal) | `@user_id` |
| `TaskLogRepository.cs` | 55 | 55 | SELECT `TaskLog` (Literal) | `@task_id` |
| `TaskLogRepository.cs` | 73 | 73 | INSERT / SELECT `TaskLog` (Literal) | `@action` `@task_id` `@xp_awarded` |
| `TaskLogRepository.cs` | 91 | 91 | INSERT / SELECT `TaskLog` (Literal) | `@action` `@task_id` `@xp_awarded` |
| `TaskLogRepository.cs` | 109 | 109 | SELECT `TaskLog` (Literal) | `@limit` `@user_id` |
| `TaskRepository.cs` | 23 | 23 | SELECT `Task` (Literal) | `@id` |
| `TaskRepository.cs` | 44 | 44 | SELECT `Task` (Literal) | `@user_id` |
| `TaskRepository.cs` | 62 | 62 | SELECT `Task` (Literal) | `@in_progress` `@open` `@user_id` |
| `TaskRepository.cs` | 81 | 81 | SELECT `Task` (Literal) | `@completed` `@user_id` |
| `TaskRepository.cs` | 99 | 99 | INSERT / SELECT `Task` (Literal) | `@category_id` `@description` `@difficulty` `@due_date` `@duration_min` `@status` `@title` `@user_id` |
| `TaskRepository.cs` | 123 | 123 | UPDATE `Task` (Literal) | `@category_id` `@completed_at` `@description` `@difficulty` `@due_date` `@duration_min` `@id` `@status` `@title` `@updated_at` `@user_id` |
| `TaskRepository.cs` | 150 | 150 | SELECT `Task` (Literal) | `@id` |
| `TaskRepository.cs` | 165 | 165 | UPDATE `Task` (Literal) | `@completed_at` `@id` `@status` `@updated_at` |
| `TaskRepository.cs` | 182 | 182 | UPDATE `Task` (Literal) | `@completed_at` `@id` `@status` `@updated_at` |
| `TaskRepository.cs` | 199 | 199 | SELECT `Task` (Literal) | `@in_progress` `@open` `@user_id` |
| `TaskRepository.cs` | 215 | 215 | SELECT `Task` (Literal) | `@completed` `@user_id` |
| `TaskRepository.cs` | 230 | 230 | SELECT `Task` (Literal) | `@completed` `@from` `@to` `@user_id` |
| `TaskRepository.cs` | 247 | 247 | SELECT `Task` (Literal) | `@completed` `@from` `@to` `@user_id` |
| `UserBadgeRepository.cs` | 17 | 17 | SELECT `UserBadge` (Literal) | `@id` |
| `UserBadgeRepository.cs` | 33 | 33 | SELECT `UserBadge` (Literal) | `@user_id` |
| `UserBadgeRepository.cs` | 50 | 50 | SELECT `UserBadge` (Literal) | `@user_id` |
| `UserBadgeRepository.cs` | 67 | 67 | SELECT `UserBadge` (Literal) | `@badge_id` |
| `UserBadgeRepository.cs` | 84 | 84 | INSERT / SELECT `UserBadge` (Literal) | `@awarded_at` `@badge_id` `@user_id` |
| `UserBadgeRepository.cs` | 102 | 102 | INSERT / SELECT `UserBadge` (Literal) | `@awarded_at` `@badge_id` `@user_id` |
| `UserBadgeRepository.cs` | 120 | 120 | SELECT `UserBadge` (Literal) | `@badge_id` `@user_id` |
| `UserRefreshTokenRepository.cs` | 18 | 18 | INSERT / SELECT `UserRefreshToken` (Literal) | `@expires_at` `@session_id` `@token_hash` `@user_id` |
| `UserRefreshTokenRepository.cs` | 167 | 167 | SELECT `UserRefreshToken` (Literal) | `@id` |
| `UserRefreshTokenRepository.cs` | 184 | 184 | SELECT `UserRefreshToken` (Literal) | `@token_hash` |
| `UserRepository.cs` | 18 | 18 | SELECT `User` (Literal) | `@id` |
| `UserRepository.cs` | 34 | 34 | SELECT `User` (Literal) | `@username` |
| `UserRepository.cs` | 51 | 51 | SELECT `User` (Literal) | `@email` |
| `UserRepository.cs` | 68 | 68 | INSERT / SELECT `User` (Literal) | `@email` `@password_hash` `@username` |
| `UserRepository.cs` | 87 | 87 | INSERT / SELECT `User` (Literal) | `@email` `@password_hash` `@username` |
| `UserRepository.cs` | 105 | 105 | UPDATE `User` (Literal) | `@email` `@id` `@password_hash` `@updated_at` `@username` |
| `UserRepository.cs` | 123 | 123 | SELECT `User` (Literal) | `@username` |
| `UserRepository.cs` | 140 | 140 | SELECT `User` (Literal) | `@email` |
| `UserRepository.cs` | 158 | 158 | UPDATE `User` (Literal) | `@password_hash` `@user_id` |
| `UserStatsRepository.cs` | 17 | 17 | SELECT `UserStats` (Literal) | `@id` |
| `UserStatsRepository.cs` | 33 | 33 | SELECT `UserStats` (Literal) | `@user_id` |
| `UserStatsRepository.cs` | 49 | 49 | SELECT `UserStats` (Literal) | `@user_id` |
| `UserStatsRepository.cs` | 65 | 65 | INSERT / SELECT `UserStats` (Literal) | `@user_id` |
| `UserStatsRepository.cs` | 82 | 82 | INSERT / SELECT `UserStats` (Literal) | `@user_id` |
| `UserStatsRepository.cs` | 98 | 98 | UPDATE `UserStats` (Literal) | `@best_streak` `@id` `@last_active_at` `@streak_count` `@streak_last_date` `@tasks_done` `@tasks_open` `@total_time_min` `@total_xp` `@updated_at` |
| `UserStatsRepository.cs` | 122 | 122 | UPDATE `UserStats` (Literal) | `@best_streak` `@id` `@last_active_at` `@streak_count` `@streak_last_date` `@tasks_done` `@tasks_open` `@total_time_min` `@total_xp` `@updated_at` |
| `UserStatsRepository.cs` | 146 | 146 | SELECT `UserStats` (Literal) | `@user_id` |
| `UserStatsRepository.cs` | 163 | 163 | UPDATE `UserStats` (Literal) | `@total_xp` `@updated_at` `@user_id` |
| `UserStatsRepository.cs` | 179 | 179 | UPDATE `UserStats` (Literal) | `@total_xp` `@updated_at` `@user_id` |
| `UserStatsRepository.cs` | 195 | 195 | UPDATE `UserStats` (Literal) | `@best_streak` `@streak_count` `@streak_last_date` `@updated_at` `@user_id` |
| `UserStatsRepository.cs` | 213 | 213 | UPDATE `UserStats` (Literal) | `@tasks_done` `@tasks_open` `@updated_at` `@user_id` |
| `UserStatsRepository.cs` | 230 | 230 | UPDATE `UserStats` (Literal) | `@last_active_at` `@updated_at` `@user_id` |
| `UserStatsRepository.cs` | 246 | 246 | DELETE `UserStats` (Literal) | `@user_id` |
| `XPEventRepository.cs` | 18 | 18 | SELECT `XpEvent` (Literal) | `@id` |
| `XPEventRepository.cs` | 35 | 35 | SELECT `XpEvent` (Literal) | `@user_id` |
| `XPEventRepository.cs` | 52 | 52 | SELECT `XpEvent` (Literal) | `@task_id` |
| `XPEventRepository.cs` | 69 | 69 | INSERT / SELECT `XpEvent` (Literal) | `@amount` `@reason` `@task_id` `@user_id` |
| `XPEventRepository.cs` | 88 | 88 | INSERT / SELECT `XpEvent` (Literal) | `@amount` `@reason` `@task_id` `@user_id` |
| `XPEventRepository.cs` | 107 | 107 | SELECT `XpEvent` (Literal) | `@user_id` |
| `XPEventRepository.cs` | 121 | 121 | SELECT `XpEvent` (Literal) | `@from` `@to` `@user_id` |
| `XPEventRepository.cs` | 140 | 140 | SELECT `XpEvent` (Literal) | `@from` `@to` `@user_id` |
| `XPEventRepository.cs` | 174 | 174 | SELECT `XpEvent` (Literal) | `@reason` `@task_id` |
| `XPEventRepository.cs` | 192 | 192 | SELECT `XpEvent` (Literal) | `@limit` `@user_id` |

## Regressionen

- `SonarRepositoryRegressionTests.BaseRepositoryDeletesOnlyTheChosenTableRow`: speichert SQL-artige Nutzereingabe als Text, löscht gezielt genau einen Datenbankeintrag und bestätigt Unversehrtheit des anderen Benutzers und seiner Aufgabe.
- `TotalXpForEmptyHistoryReturnsZeroAndExcludesOtherUsers`: SUM ohne Ereignisse ergibt 0; Benutzer bleiben getrennt.
- `StreakWithoutPreviousDateStartsAndUpdatesBestStreak`: erstmalige Aktivität ohne Datum, gleiche Tageswiederholung, Folgetag und Lücke aktualisieren aktuellen/besten Streak korrekt.
- Vollständige Tests: 200 xUnit, 134 Datenbank-Assertions, Formatprüfung und Build ohne Warnungen/Fehler.

## Bewusst offene Punkte

- `Program.cs` interner HTTP-Listener und Docker-internes HTTP sind ohne Nachweis der TLS-Terminierung und privater Netzwerkerreichbarkeit nicht als sicher zu markieren.
- S107: `Task` und `UserStats` werden aus mehreren Datenbankfeldern hydriert; `TaskCompletionService` ist der transaktionale Orchestrator mehrerer fachlicher Repositories und benötigt nach Entfernen des ungenutzten `LevelService` acht Abhängigkeiten. Eine allgemeine Parameter-Hülle allein wäre keine Verbesserung. Eine spätere fachliche Aufteilung muss Atomizität und öffentliche Konstruktorverträge wahren. Die Findings bleiben offen.
- S6667: Provider-Fehler werden bewusst ohne vollständiges Exception-Objekt geloggt, weil Resend-Fehler Adressen und Reset-Links reflektieren können. Keine allgemeine Unterdrückung; bei späterer strukturierter, redigierter Fehlerklassifikation erneut prüfen.
- Frontend- und Docker-Hotspots werden durch separate PRs bearbeitet. Keine pauschalen Safe-Markierungen.

## Ergebnis der erneuten lokalen SonarQube-Analyse

Die erneute Analyse der Backend-Kandidatenänderungen (Frontend noch vor separater Sonar-Frontend-PR) wurde vom SonarQube Compute Engine verarbeitet. Sie ergab im Backend **0 Reliability-Issues, 0 High Maintainability-Issues, 0 S2077 SQL-Hotspots**. 81 Maintainability-Issues bleiben: vier S107 Medium, 52 Low und 25 Info. Die drei verbleibenden Backend-Hotspots (`Dockerfile` recursive COPY und interner HTTP-Listener, `Program.cs` interner HTTP-Listener) sind **TO_REVIEW**.

Gesamtes temporäres Projekt: Security 0, Reliability 21 (D), Maintainability 247 (A), 20 offene Hotspots, 74.2 % Sonar Coverage, 74.4 % Lines, 73.6 % Conditions. Dies ist ausdrücklich nicht der kombinierte Stand aller PRs. Der benutzerdefinierte Quality Gate **ERROR**, weil Reliability D und Hotspot Review 0 % die Gesamtbedingungen verletzen. Die Security- und Maintainability-Rating-Bedingungen waren OK. Die lokalen API-Einstellungen bestätigten die acht Gate-Bedingungen und die 30-Tage-New-Code-Baseline auf `main`; erste Projektanalyse hatte noch keine gemessenen New-Code-Bedingungen. Keine Safe-Markierung und keine Produktionsfreigabe.
