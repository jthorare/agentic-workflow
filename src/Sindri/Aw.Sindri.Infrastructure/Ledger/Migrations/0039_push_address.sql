-- A paired device may register one APNs address. A revoke or remote off clears it.
-- Where Apple reaches a paired device: its address (a device token) and which of Apple's two services made it. Both set, or both null: no notifications.
-- Columns, not a table: a device has one address. A revoke empties them in its own statement. The token is never printed or logged.
-- 'push_given_at' says when the device gave it: Apple's "this address is gone" doesn't touch one given after that.
ALTER TABLE paired_devices ADD COLUMN push_token TEXT;
ALTER TABLE paired_devices ADD COLUMN push_environment TEXT
    CHECK ((push_environment IS NULL) = (push_token IS NULL) AND (push_environment IS NULL OR push_environment IN ('sandbox', 'production')));
ALTER TABLE paired_devices ADD COLUMN push_given_at TEXT CHECK ((push_given_at IS NULL) = (push_token IS NULL));
ALTER TABLE paired_devices ADD COLUMN push_needs_you INTEGER NOT NULL DEFAULT 1 CHECK (push_needs_you IN (0, 1));
ALTER TABLE paired_devices ADD COLUMN push_pr_ready INTEGER NOT NULL DEFAULT 1 CHECK (push_pr_ready IN (0, 1));
ALTER TABLE paired_devices ADD COLUMN push_mate_update INTEGER NOT NULL DEFAULT 1 CHECK (push_mate_update IN (0, 1));
-- Preserve the reason for a missing address for doctor, without retaining the token.
ALTER TABLE paired_devices ADD COLUMN push_expired INTEGER NOT NULL DEFAULT 0
    CHECK (push_expired IN (0, 1) AND (push_expired = 0 OR push_token IS NULL));
