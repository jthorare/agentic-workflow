## Shell commands

- Run a command directly. Never wrap it in `bash -c` or `sh -c`.
- Put unrelated commands that change state in separate calls, never chained with `;` or `&&`: one failure hides what ran.
- A pipe, or `cd dir && command`, is fine.
- Use your own file and search tools before `cat`, `grep`, `find` or `sed`.
- When a command is denied or fails, read the message and change the command. Don't resend it in another wrapper.
