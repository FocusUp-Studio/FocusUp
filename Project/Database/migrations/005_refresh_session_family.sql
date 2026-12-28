-- Add a stable session family to each refresh token. Every legacy token was
-- independently issued; give it a unique family instead of linking accounts.
ALTER TABLE UserRefreshToken ADD COLUMN session_id TEXT NOT NULL DEFAULT '';

UPDATE UserRefreshToken
SET session_id = lower(hex(randomblob(16)))
WHERE session_id = '';

-- Maintain compatibility with older application binaries writing legacy rows.
CREATE TRIGGER refresh_token_assign_session
AFTER INSERT ON UserRefreshToken
WHEN NEW.session_id = ''
BEGIN
    UPDATE UserRefreshToken
    SET session_id = lower(hex(randomblob(16)))
    WHERE id = NEW.id;
END;

CREATE INDEX idx_refresh_token_hash ON UserRefreshToken(token_hash);
CREATE INDEX idx_refresh_session_user ON UserRefreshToken(session_id, user_id);
