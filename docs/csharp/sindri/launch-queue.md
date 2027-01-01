# Sindri launch queue

How the launcher sets up many agents that are asked for at once. The launcher itself: `docs/csharp/sindri-launcher.md`.

The launcher sets up 2 starts at a time (`LaunchTimings.AtOnce`). Each start checks out the whole repo, so eight at once made each one pass its limit.

- The other requests wait in order in `LaunchWork`. `LaunchWork.TakeDue` takes the oldest one out when a place is free.
- A start's 120 s deadline counts from the moment it leaves the queue. One launch may take 90 s of it.
- A request that waits 5 minutes (`LaunchRules.QueueLimit`) fails with `SND-LAUNCH-007`.
- An attach makes no checkout, so it does not wait.
- A workflow step's launch does not go through this queue.
- When a card's first start runs out of time, `CardColumnStarts.Again` asks for a new one with the same message. After 3 starts the card says "the agent didn't start", and the message waits for a press of Start.
