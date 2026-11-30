-- The not-owner mark of a dismissed message (`inbox-dismiss --not-owner`, #4608): 1 = its sender is not the owner of the pull request
-- the ready names, so merge-check drops that ready. 0 on every earlier row: a plain dismissal says nothing about who owns.
ALTER TABLE messages ADD COLUMN not_owner INTEGER NOT NULL DEFAULT 0;
