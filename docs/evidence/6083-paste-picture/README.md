# Giving an agent a file (issue 6083)

Seen in a scratch Sindri with the desktop app. A stand-in program takes the agent's place: it opens each pasted path and prints the size.

| Picture | What it shows |
|---|---|
| `rail-started.png` | A card after Start: a picture pasted in the card's terminal, opened by the agent. |
| `rail-resumed.png` | The same card after the agent ended and Resume: the new file opens, and the one from before. |
| `held.png` | A question is on screen, so the path is not typed. The line has Copy and Done. |
| `pasted.png` | After the answer, Copy and paste put the path in the input box. |

The sandbox was off. Drag and drop was not tried, because the UI driver has no drop action.
