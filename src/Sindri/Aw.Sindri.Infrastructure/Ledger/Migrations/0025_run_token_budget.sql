-- The token budget a run started with (#4550): the walk writes it once when it loads the run's spec, so the run page shows the cap the walk used even after
-- the profile's default changed. NULL is a run that never recorded one (before this column, or still loading); 0 is a run that started with no cap.
ALTER TABLE workflow_run ADD COLUMN token_budget INTEGER;
