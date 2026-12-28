-- FocusUp database tests for SQLite 3.16+.
-- Source: develop / a857ee13d89fc2a19d2a9e029411d31b0c8754e0
-- Prerequisite: create.sql and schema migrations 001, 002, 004, 005 applied.
-- Migration 003 contains optional badge seed data.
-- insert.sql is optional. Use an idle test database or a copy.
--
-- Run from Project/Database with the SQLite CLI, stopping on SQL errors:
--   sqlite3 -bail focusup-test.db ".read test.sql"
--
-- Each check prints PASS or FAIL. A failed check raises a SQL error.
-- All fixtures, deletions and sqlite_sequence changes are rolled back.
-- Close the connection after an interrupted run to discard its transaction.
-- Run outside any existing transaction so PRAGMA foreign_keys can take effect.
-- Domain rules (XP formulas, badge unlocking, authorization) belong to backend tests.

PRAGMA foreign_keys = ON;
PRAGMA ignore_check_constraints = OFF;

SAVEPOINT focusup_database_tests;
CREATE TEMP TABLE __focusup_guard(
    ok INTEGER NOT NULL CHECK(ok = 1)
);
-- Fail before touching application data if FK enforcement is unavailable.
INSERT INTO __focusup_guard SELECT foreign_keys FROM pragma_foreign_keys;

CREATE TEMP TABLE __focusup_results(
    number INTEGER PRIMARY KEY,
    name TEXT NOT NULL,
    passed INTEGER NOT NULL
);
CREATE TEMP TABLE __focusup_run(value TEXT NOT NULL);
INSERT INTO __focusup_run VALUES ('dbtest_' || lower(hex(randomblob(12))));
CREATE TEMP TABLE __focusup_ids(name TEXT PRIMARY KEY, id INTEGER NOT NULL);

-- Schema and initial integrity

INSERT INTO __focusup_results(name, passed)
SELECT 'User table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='User')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Category table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='Category')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='Task')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'TaskLog table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='TaskLog')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'XPEvent table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='XPEvent')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserStats table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='UserStats')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='Badge')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='UserBadge')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserRefreshToken table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='UserRefreshToken')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken table exists', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='PasswordResetToken')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Initial foreign key integrity', COALESCE((NOT EXISTS(SELECT 1 FROM pragma_foreign_key_check)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'SQLite quick_check', COALESCE((NOT EXISTS(SELECT 1 FROM pragma_quick_check WHERE quick_check <> 'ok')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge migration column svg', COALESCE((EXISTS(SELECT 1 FROM pragma_table_info('Badge') WHERE name='svg')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge migration column primary_color', COALESCE((EXISTS(SELECT 1 FROM pragma_table_info('Badge') WHERE name='primary_color')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge migration column secondary_color', COALESCE((EXISTS(SELECT 1 FROM pragma_table_info('Badge') WHERE name='secondary_color')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge migration column rarity', COALESCE((EXISTS(SELECT 1 FROM pragma_table_info('Badge') WHERE name='rarity')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge migration column isVisible', COALESCE((EXISTS(SELECT 1 FROM pragma_table_info('Badge') WHERE name='isVisible')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_user_email', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_user_email')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_category_user_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_category_user_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_user_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_user_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_category_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_category_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_status', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_status')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_due_date', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_due_date')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_created_at', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_created_at')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_completed_at', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_completed_at')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_task_user_status', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_task_user_status')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_tasklog_task_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_tasklog_task_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_tasklog_created_at', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_tasklog_created_at')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_xpevent_user_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_xpevent_user_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_xpevent_task_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_xpevent_task_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_xpevent_created_at', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_xpevent_created_at')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_userbadge_user_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_userbadge_user_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_userbadge_badge_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_userbadge_badge_id')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Index idx_passwordresettoken_user_id', COALESCE((EXISTS(SELECT 1 FROM sqlite_master WHERE type='index' AND name='idx_passwordresettoken_user_id')), 0);

-- Fixtures without fixed IDs

INSERT INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run), (SELECT value FROM __focusup_run)||'@example.test','test-placeholder');

INSERT INTO __focusup_ids VALUES ('user', last_insert_rowid());

INSERT INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run)||'_other', (SELECT value FROM __focusup_run)||'_other@example.test','test-placeholder');

INSERT INTO __focusup_ids VALUES ('other', last_insert_rowid());

INSERT INTO Category(user_id,name) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Test category');

INSERT INTO __focusup_ids VALUES ('category', last_insert_rowid());

INSERT INTO Task(user_id,category_id,title,difficulty,duration_min,status) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='category'),'Test task','Easy',30,'Open');

INSERT INTO __focusup_ids VALUES ('task', last_insert_rowid());

INSERT INTO Badge(name,rule_type,rule_value) VALUES((SELECT value FROM __focusup_run),'tasks_completed',1);

INSERT INTO __focusup_ids VALUES ('badge', last_insert_rowid());

INSERT INTO UserStats(user_id) VALUES ((SELECT id FROM __focusup_ids WHERE name='user'));

INSERT INTO TaskLog(task_id,action) VALUES((SELECT id FROM __focusup_ids WHERE name='task'),'TaskCompleted');

INSERT INTO __focusup_ids VALUES ('log', last_insert_rowid());

INSERT INTO XPEvent(user_id,task_id,reason,amount) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='task'),'TaskCompleted',20);

INSERT INTO __focusup_ids VALUES ('xp', last_insert_rowid());

INSERT INTO UserBadge(user_id,badge_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='badge'));

INSERT INTO __focusup_ids VALUES ('award', last_insert_rowid());

INSERT INTO UserRefreshToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT value FROM __focusup_run),'2099-01-01 12:00:00');

INSERT INTO __focusup_ids VALUES ('refresh', last_insert_rowid());

INSERT INTO UserRefreshToken(user_id,token_hash,expires_at)
VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT value FROM __focusup_run)||'_second_session','2099-01-01 12:00:00');

INSERT INTO __focusup_ids VALUES ('second_refresh', last_insert_rowid());

INSERT INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT value FROM __focusup_run),'2099-01-01 12:00:00');

INSERT INTO __focusup_ids VALUES ('reset', last_insert_rowid());

-- Defaults and persisted values

INSERT INTO __focusup_results(name, passed)
SELECT 'User timestamps default', COALESCE((EXISTS(SELECT 1 FROM User WHERE id=(SELECT id FROM __focusup_ids WHERE name='user') AND created_at IS NOT NULL AND updated_at IS NOT NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Category default color', COALESCE(((SELECT color FROM Category WHERE id=(SELECT id FROM __focusup_ids WHERE name='category'))='#FFFFFF'), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task values round trip', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND user_id=(SELECT id FROM __focusup_ids WHERE name='user') AND category_id=(SELECT id FROM __focusup_ids WHERE name='category') AND title='Test task' AND difficulty='Easy' AND duration_min=30 AND status='Open')), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task default timestamps', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND created_at IS NOT NULL AND updated_at IS NOT NULL AND completed_at IS NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserStats zero defaults', COALESCE((EXISTS(SELECT 1 FROM UserStats WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user') AND total_xp=0 AND tasks_done=0 AND tasks_open=0 AND total_time_min=0 AND streak_count=0 AND best_streak=0 AND streak_last_date IS NULL AND last_active_at IS NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge defaults from migrations', COALESCE((EXISTS(SELECT 1 FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge') AND rarity='Common' AND primary_color='#FFFFFF' AND secondary_color='#000000' AND isVisible=1 AND svg IS NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'TaskLog XP default', COALESCE((EXISTS(SELECT 1 FROM TaskLog WHERE id=(SELECT id FROM __focusup_ids WHERE name='log') AND xp_awarded=0 AND created_at IS NOT NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'XP event values round trip', COALESCE((EXISTS(SELECT 1 FROM XPEvent WHERE id=(SELECT id FROM __focusup_ids WHERE name='xp') AND amount=20 AND user_id=(SELECT id FROM __focusup_ids WHERE name='user') AND created_at IS NOT NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge timestamp default', COALESCE(((SELECT awarded_at FROM UserBadge WHERE id=(SELECT id FROM __focusup_ids WHERE name='award')) IS NOT NULL), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Refresh token initially active fields', COALESCE((EXISTS(SELECT 1 FROM UserRefreshToken WHERE id=(SELECT id FROM __focusup_ids WHERE name='refresh') AND created_at IS NOT NULL AND revoked_at IS NULL)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Independent refresh sessions receive distinct random family IDs', COALESCE((
    SELECT COUNT(DISTINCT session_id)=2
        AND MIN(length(session_id))=32 AND MAX(length(session_id))=32
    FROM UserRefreshToken
    WHERE id IN (SELECT id FROM __focusup_ids WHERE name IN ('refresh','second_refresh'))
), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Refresh family and token-hash indexes exist', COALESCE((
    SELECT COUNT(*)=2 FROM pragma_index_list('UserRefreshToken')
    WHERE name IN ('idx_refresh_token_hash','idx_refresh_session_user')
), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Legacy refresh inserts retain foreign key integrity', COALESCE((NOT EXISTS(SELECT 1 FROM pragma_foreign_key_check('UserRefreshToken'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Reset token initially unused', COALESCE((EXISTS(SELECT 1 FROM PasswordResetToken WHERE id=(SELECT id FROM __focusup_ids WHERE name='reset') AND created_at IS NOT NULL AND used_at IS NULL)), 0);

-- NOT NULL and UNIQUE constraints

INSERT OR IGNORE INTO User(username,email,password_hash) VALUES(NULL,(SELECT value FROM __focusup_run)||'_null@example.test','placeholder');

INSERT INTO __focusup_results(name, passed)
SELECT 'User.username rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run),NULL,'placeholder');

INSERT INTO __focusup_results(name, passed)
SELECT 'User.email rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run),(SELECT value FROM __focusup_run)||'_null@example.test',NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'User.password_hash rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Category(user_id,name) VALUES(NULL,'Required');

INSERT INTO __focusup_results(name, passed)
SELECT 'Category.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Category(user_id,name) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'Category.name rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Task(user_id,title,status) VALUES(NULL,'Required','Open');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Task(user_id,title,status) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),NULL,'Open');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task.title rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Task(user_id,title,status) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Required',NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task.status rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO TaskLog(task_id) VALUES(NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'TaskLog.task_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO XPEvent(user_id,amount) VALUES(NULL,1);

INSERT INTO __focusup_results(name, passed)
SELECT 'XPEvent.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO XPEvent(user_id,amount) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'XPEvent.amount rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserStats(user_id) VALUES(NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserStats.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES(NULL,'streak',3,'#FFFFFF','#000000','Common',1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.name rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required',NULL,3,'#FFFFFF','#000000','Common',1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.rule_type rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required','streak',NULL,'#FFFFFF','#000000','Common',1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.rule_value rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required','streak',3,NULL,'#000000','Common',1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.primary_color rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required','streak',3,'#FFFFFF',NULL,'Common',1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.secondary_color rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required','streak',3,'#FFFFFF','#000000',NULL,1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.rarity rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,primary_color,secondary_color,rarity,isVisible) VALUES((SELECT value FROM __focusup_run)||'_required','streak',3,'#FFFFFF','#000000','Common',NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge.isVisible rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserBadge(user_id,badge_id) VALUES(NULL,(SELECT id FROM __focusup_ids WHERE name='badge'));

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserBadge(user_id,badge_id) VALUES((SELECT id FROM __focusup_ids WHERE name='other'),NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge.badge_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserRefreshToken(user_id,token_hash,expires_at) VALUES(NULL,(SELECT value FROM __focusup_run),'2099-01-01');

INSERT INTO __focusup_results(name, passed)
SELECT 'UserRefreshToken.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserRefreshToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),NULL,'2099-01-01');

INSERT INTO __focusup_results(name, passed)
SELECT 'UserRefreshToken.token_hash rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserRefreshToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT value FROM __focusup_run),NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'UserRefreshToken.expires_at rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES(NULL,(SELECT value FROM __focusup_run)||'_required','2099-01-01');

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken.user_id rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),NULL,'2099-01-01');

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken.token_hash rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT value FROM __focusup_run)||'_required',NULL);

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken.expires_at rejects NULL', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run),(SELECT value FROM __focusup_run)||'_unique@example.test','placeholder');

INSERT INTO __focusup_results(name, passed)
SELECT 'User rejects duplicate username', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO User(username,email,password_hash) VALUES((SELECT value FROM __focusup_run)||'_unique',(SELECT value FROM __focusup_run)||'@example.test','placeholder');

INSERT INTO __focusup_results(name, passed)
SELECT 'User rejects duplicate email', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserStats(user_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'));

INSERT INTO __focusup_results(name, passed)
SELECT 'UserStats rejects second row for same user', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value) VALUES((SELECT value FROM __focusup_run),'streak',3);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge rejects duplicate name', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO UserBadge(user_id,badge_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='badge'));

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge rejects repeated award', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES((SELECT id FROM __focusup_ids WHERE name='other'),(SELECT value FROM __focusup_run),'2099-01-01');

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken rejects duplicate token hash', COALESCE((changes()=0), 0);

-- CHECK constraints and allowed boundaries

UPDATE Task SET difficulty='Easy' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows difficulty Easy', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND difficulty IS 'Easy')), 0);

UPDATE Task SET difficulty='Medium' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows difficulty Medium', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND difficulty IS 'Medium')), 0);

UPDATE Task SET difficulty='Hard' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows difficulty Hard', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND difficulty IS 'Hard')), 0);

UPDATE Task SET difficulty=NULL WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows difficulty None', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND difficulty IS NULL)), 0);

INSERT OR IGNORE INTO Task(user_id,title,status,difficulty) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Invalid','Open','Impossible');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task rejects unknown difficulty', COALESCE((changes()=0), 0);

UPDATE Task SET status='Open' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows status Open', COALESCE(((SELECT status FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task'))='Open'), 0);

UPDATE Task SET status='InProgress' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows status InProgress', COALESCE(((SELECT status FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task'))='InProgress'), 0);

UPDATE Task SET status='Completed' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows status Completed', COALESCE(((SELECT status FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task'))='Completed'), 0);

UPDATE Task SET status='Archived' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows status Archived', COALESCE(((SELECT status FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task'))='Archived'), 0);

INSERT OR IGNORE INTO Task(user_id,title,status) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Invalid','Pending');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task rejects unknown status', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Task(user_id,title,status,duration_min) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Invalid','Open',-1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task rejects negative duration', COALESCE((changes()=0), 0);

UPDATE Task SET duration_min=0 WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows duration 0', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND duration_min IS 0)), 0);

UPDATE Task SET duration_min=NULL WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task allows duration NULL', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND duration_min IS NULL)), 0);

UPDATE Badge SET rarity='Common' WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows rarity Common', COALESCE(((SELECT rarity FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))='Common'), 0);

UPDATE Badge SET rarity='Rare' WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows rarity Rare', COALESCE(((SELECT rarity FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))='Rare'), 0);

UPDATE Badge SET rarity='Epic' WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows rarity Epic', COALESCE(((SELECT rarity FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))='Epic'), 0);

UPDATE Badge SET rarity='Legendary' WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows rarity Legendary', COALESCE(((SELECT rarity FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))='Legendary'), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,rarity) VALUES((SELECT value FROM __focusup_run)||'_bad','streak',3,'Unknown');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge rejects unknown rarity', COALESCE((changes()=0), 0);

UPDATE Badge SET isVisible=0 WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows visibility 0', COALESCE(((SELECT isVisible FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))=0), 0);

UPDATE Badge SET isVisible=1 WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge allows visibility 1', COALESCE(((SELECT isVisible FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge'))=1), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,isVisible) VALUES((SELECT value FROM __focusup_run)||'_bad','streak',3,-1);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge rejects visibility -1', COALESCE((changes()=0), 0);

INSERT OR IGNORE INTO Badge(name,rule_type,rule_value,isVisible) VALUES((SELECT value FROM __focusup_run)||'_bad','streak',3,2);

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge rejects visibility 2', COALESCE((changes()=0), 0);

-- Foreign key rejection probes

-- Defer FK checks for one deliberately invalid insert per savepoint.
-- foreign_key_check must report that exact new row. The insert is then rolled back.
-- A CHECK failure in the guard aborts the fail-fast runner.

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO Category(user_id,name) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),'Invalid FK');
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='Category' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'Category.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO Task(user_id,title,status) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),'Invalid FK','Open');
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='Task' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'Task.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO Task(user_id,title,status,category_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Invalid FK','Open',(SELECT COALESCE(MIN(id),0)-1 FROM Category));
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='Task' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'Task.category_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO TaskLog(task_id) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM Task));
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='TaskLog' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'TaskLog.task_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO XPEvent(user_id,amount) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),1);
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='XPEvent' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'XPEvent.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO XPEvent(user_id,task_id,amount) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT COALESCE(MIN(id),0)-1 FROM Task),1);
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='XPEvent' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'XPEvent.task_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO UserStats(user_id) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User));
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='UserStats' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'UserStats.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO UserBadge(user_id,badge_id) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),(SELECT id FROM __focusup_ids WHERE name='badge'));
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='UserBadge' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO UserBadge(user_id,badge_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT COALESCE(MIN(id),0)-1 FROM Badge));
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='UserBadge' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'UserBadge.badge_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO UserRefreshToken(user_id,token_hash,expires_at) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),(SELECT value FROM __focusup_run),'2099-01-01');
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='UserRefreshToken' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'UserRefreshToken.user_id rejects missing parent', COALESCE((1), 0);

SAVEPOINT focusup_invalid_fk;
PRAGMA defer_foreign_keys = ON;
INSERT INTO PasswordResetToken(user_id,token_hash,expires_at) VALUES((SELECT COALESCE(MIN(id),0)-1 FROM User),(SELECT value FROM __focusup_run)||'_fk','2099-01-01');
INSERT INTO __focusup_guard
SELECT CASE WHEN EXISTS(
    SELECT 1 FROM pragma_foreign_key_check
    WHERE "table"='PasswordResetToken' AND rowid=last_insert_rowid()
) THEN 1 ELSE 0 END;
ROLLBACK TO focusup_invalid_fk;
RELEASE focusup_invalid_fk;
PRAGMA defer_foreign_keys = OFF;

INSERT INTO __focusup_results(name, passed)
SELECT 'PasswordResetToken.user_id rejects missing parent', COALESCE((1), 0);

-- Update and delete relationships

UPDATE Task SET title='Updated', status='Completed', completed_at='2026-12-22 12:00:00' WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task updates persisted', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND title='Updated' AND status='Completed' AND completed_at='2026-12-22 12:00:00')), 0);

UPDATE UserStats SET total_xp=20,tasks_done=1,total_time_min=30 WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user');

INSERT INTO __focusup_results(name, passed)
SELECT 'Statistics values can be updated', COALESCE((EXISTS(SELECT 1 FROM UserStats WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user') AND total_xp=20 AND tasks_done=1 AND total_time_min=30)), 0);

UPDATE UserRefreshToken SET revoked_at='2026-12-22 12:00:00' WHERE id=(SELECT id FROM __focusup_ids WHERE name='refresh');

INSERT INTO __focusup_results(name, passed)
SELECT 'Refresh token revocation persisted', COALESCE(((SELECT revoked_at FROM UserRefreshToken WHERE id=(SELECT id FROM __focusup_ids WHERE name='refresh'))='2026-12-22 12:00:00'), 0);

UPDATE PasswordResetToken SET used_at='2026-12-22 12:00:00' WHERE id=(SELECT id FROM __focusup_ids WHERE name='reset');

INSERT INTO __focusup_results(name, passed)
SELECT 'Password reset consumption persisted', COALESCE(((SELECT used_at FROM PasswordResetToken WHERE id=(SELECT id FROM __focusup_ids WHERE name='reset'))='2026-12-22 12:00:00'), 0);

DELETE FROM Category WHERE id=(SELECT id FROM __focusup_ids WHERE name='category');

INSERT INTO __focusup_results(name, passed)
SELECT 'Category deletion keeps task and clears its category', COALESCE((EXISTS(SELECT 1 FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task') AND category_id IS NULL)), 0);

DELETE FROM Task WHERE id=(SELECT id FROM __focusup_ids WHERE name='task');

INSERT INTO __focusup_results(name, passed)
SELECT 'Task deletion cascades to logs', COALESCE((NOT EXISTS(SELECT 1 FROM TaskLog WHERE id=(SELECT id FROM __focusup_ids WHERE name='log'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Task deletion preserves XP with NULL task', COALESCE((EXISTS(SELECT 1 FROM XPEvent WHERE id=(SELECT id FROM __focusup_ids WHERE name='xp') AND task_id IS NULL AND amount=20)), 0);

DELETE FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge');

INSERT INTO __focusup_results(name, passed)
SELECT 'Badge deletion cascades to awards', COALESCE((NOT EXISTS(SELECT 1 FROM UserBadge WHERE id=(SELECT id FROM __focusup_ids WHERE name='award'))), 0);

INSERT INTO Category(user_id,name) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),'Cascade category');

INSERT INTO __focusup_ids VALUES ('category2', last_insert_rowid());

INSERT INTO Task(user_id,category_id,title,status) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='category2'),'Cascade task','Open');

INSERT INTO __focusup_ids VALUES ('task2', last_insert_rowid());

INSERT INTO Badge(name,rule_type,rule_value) VALUES((SELECT value FROM __focusup_run)||'_cascade','streak',3);

INSERT INTO __focusup_ids VALUES ('badge2', last_insert_rowid());

INSERT INTO TaskLog(task_id) VALUES((SELECT id FROM __focusup_ids WHERE name='task2'));

INSERT INTO __focusup_ids VALUES ('log2', last_insert_rowid());

INSERT INTO XPEvent(user_id,task_id,amount) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='task2'),5);

INSERT INTO __focusup_ids VALUES ('xp2', last_insert_rowid());

INSERT INTO XPEvent(user_id,task_id,amount) VALUES((SELECT id FROM __focusup_ids WHERE name='other'),(SELECT id FROM __focusup_ids WHERE name='task2'),7);

INSERT INTO __focusup_ids VALUES ('otherxp', last_insert_rowid());

INSERT INTO UserBadge(user_id,badge_id) VALUES((SELECT id FROM __focusup_ids WHERE name='user'),(SELECT id FROM __focusup_ids WHERE name='badge2'));

INSERT INTO __focusup_ids VALUES ('award2', last_insert_rowid());

DELETE FROM User WHERE id=(SELECT id FROM __focusup_ids WHERE name='user');

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to Category', COALESCE((NOT EXISTS(SELECT 1 FROM Category WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to Task', COALESCE((NOT EXISTS(SELECT 1 FROM Task WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to XPEvent', COALESCE((NOT EXISTS(SELECT 1 FROM XPEvent WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to UserStats', COALESCE((NOT EXISTS(SELECT 1 FROM UserStats WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to UserBadge', COALESCE((NOT EXISTS(SELECT 1 FROM UserBadge WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to UserRefreshToken', COALESCE((NOT EXISTS(SELECT 1 FROM UserRefreshToken WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades to PasswordResetToken', COALESCE((NOT EXISTS(SELECT 1 FROM PasswordResetToken WHERE user_id=(SELECT id FROM __focusup_ids WHERE name='user'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'User deletion cascades through task to log', COALESCE((NOT EXISTS(SELECT 1 FROM TaskLog WHERE id=(SELECT id FROM __focusup_ids WHERE name='log2'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Other user survives', COALESCE((EXISTS(SELECT 1 FROM User WHERE id=(SELECT id FROM __focusup_ids WHERE name='other'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Independent badge survives user deletion', COALESCE((EXISTS(SELECT 1 FROM Badge WHERE id=(SELECT id FROM __focusup_ids WHERE name='badge2'))), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Other user''s XP survives related task deletion', COALESCE((EXISTS(SELECT 1 FROM XPEvent WHERE id=(SELECT id FROM __focusup_ids WHERE name='otherxp') AND user_id=(SELECT id FROM __focusup_ids WHERE name='other') AND task_id IS NULL AND amount=7)), 0);

INSERT INTO __focusup_results(name, passed)
SELECT 'Final foreign key integrity', COALESCE((NOT EXISTS(SELECT 1 FROM pragma_foreign_key_check)), 0);

-- Results and rollback

SELECT number, name, CASE passed WHEN 1 THEN 'PASS' ELSE 'FAIL' END AS result
FROM __focusup_results ORDER BY number;

SELECT COUNT(*) AS total,
       SUM(passed = 1) AS passed,
       SUM(passed <> 1) AS failed
FROM __focusup_results;

-- Fails with a SQL CHECK error if any test failed (nonzero exit with sqlite3 -bail).
INSERT INTO __focusup_guard
SELECT CASE WHEN COUNT(*) > 0 AND MIN(passed) = 1 AND MAX(passed) = 1 THEN 1 ELSE 0 END
FROM __focusup_results;

ROLLBACK TO focusup_database_tests;
RELEASE focusup_database_tests;
