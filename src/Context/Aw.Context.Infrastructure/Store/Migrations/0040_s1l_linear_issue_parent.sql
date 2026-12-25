-- A board read asks for the sub-issues of its cards' issues (#6090); without this the read scans every issue.
CREATE INDEX linear_issue_by_parent ON linear_issue (parent_id);
