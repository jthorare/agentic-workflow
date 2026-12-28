-- Notifications on the phone (mac card M9). A held change: the number is the next free one and the lead gives the final one at the merge.
-- Where Apple reaches a paired device: its address (a device token) and which of Apple's two services made it. Both set, or both null: no notifications.
-- Columns, not a table: a device has one address. A revoke empties both in its own statement. The token is never printed or logged.
ALTER TABLE paired_devices ADD COLUMN push_token TEXT;
ALTER TABLE paired_devices ADD COLUMN push_environment TEXT
    CHECK ((push_environment IS NULL) = (push_token IS NULL) AND (push_environment IS NULL OR push_environment IN ('sandbox', 'production')));
