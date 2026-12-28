-- Issue 5852: the intent stamp moves for what the layer reads, not for the link and extraction bookkeeping (linked_map, extracted_version,
-- extraction_state). A relink onto a new map updates that on every record, and the move made every view be built again.
DROP TRIGGER intent_record_stamp_au;
CREATE TRIGGER intent_record_stamp_au AFTER UPDATE OF key, source, version, title, aliases, created_at, fetched_at ON intent_record BEGIN UPDATE stamp_intent SET seq = seq + 1 WHERE id = 1; END;
