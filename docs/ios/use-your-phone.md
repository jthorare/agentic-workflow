# Use your phone

What you can do in the Sindri app on the iPhone after you [pair it](pair-your-phone.md). Names on this page are samples.

The app has seven tabs: **Boards**, **Projects**, **Reviews**, **Needs You**, **Mate**, **Wall** and **Usage**. On the closed phone, **Wall** and **Usage** are under the three dots at the top. The computer's name is at the top. Tap the name to see **Computers**.

The app is light or dark, as the iPhone is. It follows the iPhone's text size. VoiceOver names each button's card or session, and reads new errors. A finger that stops a rolling list presses nothing.

## Answer what needs you

1. Tap **Needs You**. The number on the tab counts what waits.
2. Read the card.
3. Tap an answer button. Its words come from the question.
4. To answer in your own words, tap **Write an answer**. Type in **Your answer** and tap **Send answer**.

A yes to a risky item asks for Touch ID or your passcode first. So does every answer to a workflow's question.

When nothing waits, the page says **Nothing needs you**. While the link is down and no card shows, the page says **Last read** and the time.

Some cards have no answer button. Such a card says why, and where to go: the agent's terminal or Sindri on the computer.

## Read a board and a card

1. Tap **Boards**.
2. Tap a board, then tap a column.
3. Tap a card.

A card can show what the agent asks, what the agent said (**Show all** opens the rest) and earlier replies. It can show its priority, due date, labels and subtask count, and **Hands-off**. You can't change these on the phone.

When something waits for your answer, the question and its answer buttons stand at the top of the card. Tap an answer there. The card shows **Answer in Needs You** instead when the phone can't show the answers yet.

A pull request that is ready has **Merge…** at the top of its card. Tap it, read what goes in, then tap the merge button and confirm with Touch ID.

**Open chat** opens the chat of the card's Claude or Codex agent. For another agent, the button says **Open terminal**. **Open issue** and **Open pull request** open the web page.

To move a card, tap **Move to…** and tap a column.

**PRs left behind** appears beside the columns when there are such pull requests.

## Follow your projects

1. Tap **Projects**. The number on the tab counts the projects with a PR that waits on you.
2. Tap **Needs Me**, **My Work** or **All**. In **All**, **Finished** and **Hidden** open with a tap.
3. Tap a project.

Type in **Search** to narrow the list. Tap **Sort** to change the order and the groups.

On a project's page you can:

- start an agent in its repo, ask the Mate about it, or make a board from it
- tap a PR to go to it in **Reviews**
- edit the notes. When the project changed on the computer meanwhile, the page shows the newer notes first. Your text stays
- hide a project that you lead in Linear, or remove any other project from the page

**Add project** takes one from Linear or one you write by hand. Adding and removing ask for Touch ID or your passcode.

## Triage Linear issues

1. Tap **Projects**, then **Triage**.
2. On an issue, tap **Send to board**, **Accept** or **Snooze**. **Decline…** asks once more.

When a tap fails, tap the same button again. Sindri does it only once.

**Turn on auto-triage** lets Sindri start on new bugs by itself. It asks for Touch ID or your passcode.

## Review a pull request

1. Tap **Reviews**. The number on the tab counts the pull requests that wait on you.
2. Tap **Waiting on you** or **Yours**. Tap a repo to see only that one.
3. Tap a pull request. It has three parts:
   - **Guide** says what to read first. Tap a file to see it in the diff
   - **Panels** has the checks, the design doc, the test plan, CI, evidence, risks and comments
   - **Diff** has the changed lines. Swipe a block sideways, or tap **Wrap**
4. Tap the box beside a file when you have read it. The mark stays on this phone until new commits come.
5. Tap **Review**. Choose **Approve**, **Request changes** or **Comment**, then send it.

To write on one line, tap the line. **Comment on GitHub** posts it there. **Send as fix task** gives it to an agent.

**Merge…** needs a board card that holds the pull request. A review, a comment on GitHub, a merge and your GitHub login ask for Touch ID or your passcode.

When new commits come while you write, nothing is sent and your text stays. Look at the commits, then tap **Review** again.

## Reply to a card's agent

1. Open the card.
2. Tap **Reply to the agent** and type.
3. Tap **Send**.

A line under the box says where the text goes. With no agent running, Sindri can wake the card's agent or start one with your text. A reply that waits says since when. To stop it, tap **Take back**.

If the last reply's fate is not known, tap **Release**, then **Yes, release**. Look at the agent's terminal first.

## Watch and type in a terminal

1. Tap **Wall**. It shows your running sessions. A line over a waiting session says what it waits for, such as **Approve Bash? · shop**.
2. Tap a session's name at the top, or swipe left or right.
3. Tap **Type** to bring up the keyboard.
4. Use **Esc**, **Tab**, **Ctrl**, the arrows and **Paste** above the keyboard.
5. Tap **Hide keyboard** when you are done.

A paste of more than one line asks you first. Tap **Paste** to send it.

The terminal takes the phone's size while you watch it. Tap **Fit to phone** to turn that off: it then keeps the computer's size, and you pan it.
Swipe down to read older lines. A session you leave on the Wall stays connected for 30 seconds, so switching back shows it at once.

## Start an agent

1. Tap **Wall**.
2. Tap the **+** button. With no sessions, tap **Start an agent**.
3. Choose a repo and an agent.
4. Type the task in **What should it do?**.
5. Turn on **Own worktree** if the agent must work in its own copy of the repo.
6. Read the line that starts **Starts on**. The agent runs without permission prompts.
7. Tap **Start**.

## Chat with an agent

From the wall:

1. Tap **Wall**.
2. Tap the speech bubble next to the name of a Claude or Codex session.
3. Type in **Message the agent** and tap **Send**.

With the Mate:

1. Tap **Mate**.
2. If the Mate is not running, tap **Start the Mate**, then **Start**.
3. Type in **Message Mate** and tap **Send**.

**Terminal** shows the terminal, and **Chat** goes back. Hold a message, then tap **Copy**, to copy it. A link to a pull request has its own button, such as **Open pull request 12**.

If older messages can't be read, tap the note about it to try again.

**Restart** replaces the Mate's session. What it is doing stops.

## See usage

Tap **Usage**. The agents that are out of usage come first. Tap one to open it, or the **Wall** if Sindri lists no session of it. Under them, or beside them on the open phone, are the limits of Claude and Codex and the time they reset. A bar turns orange from 75% and red from 90%. These are the team's agents and the sessions that Sindri started. A stopped session says since when. Times use your time zone and your 12 or 24 hour clock.

## Notifications

The app can tell you when a question waits, a pull request is ready or a card asks the Mate. It is off at first.

1. Tap the computer's name, then **Computers** opens.
2. Tap **Notifications**.
3. Turn on the switch of a computer.
4. Tap **Allow** if iOS asks.

The switches **Needs You**, **PR ready** and **Mate** hold for every computer. A computer that isn't connected hears of a change at its next connect.

A notification names the card or the pull request. Sindri takes out passwords and keys first. A question that you answer within 20 seconds sends nothing. Tap a notification to open its page on the computer it came from. Reviews has no page on the phone yet, so a pull request's notification names it and you review it on the computer.

**Who can read it.** iOS shows a notification's text on the locked phone unless you change that. The page warns you while it does. Tap **Open Settings**, then **Notifications** and **Show Previews**, and choose **When Unlocked**. The Lock Screen then says **Work waiting in Sindri**.

**Answer without opening the app.** Hold the notification and tap **Reply**. The iPhone asks for you first.

- Only a question that Sindri marks as low risk has **Reply**. Every other question opens the app.
- **Reply to Mate** is there while the app's lock is off. With the lock on, turn on **Reply to Mate without opening Sindri** first.
- If the computer didn't confirm your reply within 22 seconds, a notice says **Your reply may not have arrived**. Tap it: your text is back in the box. Check the question before you send it again.

The installed build needs Apple's permission for notifications. Without it a switch that you turn on says **Apple gave this phone no address for notifications.** The computer also needs an Apple key: run `sindri doctor` there.

| The row or the page says | Do this |
|---|---|
| **Sends notifications to this phone** | Nothing. |
| **Turned on at the next connect** or **Turned off at the next connect** | Connect to that computer. |
| **Has no Apple key yet. Run 'sindri doctor' on it for the steps.** | Run `sindri doctor` on the computer. |
| **Its Sindri is too old for notifications. Update Sindri on it.** | Update Sindri on the computer. |
| **iPhone blocks notifications for Sindri** | Tap **Open Settings** and allow them. |

## Widgets

A widget shows what waits for you without opening the app. Add one like any other widget: hold an empty place on the Home Screen, tap **Edit**, then **Add Widget** and choose Sindri.

| Size | Shows | Tap |
|---|---|---|
| Small | How many questions wait and how many reviews | The number opens **Needs You** |
| Medium | The number and the first question or two | A row opens its page. The speech bubble opens the Mate |
| Large | **Needs You**, **Reviews** or **Boards**, up to five rows | The three numbers switch the list. **Mate**, **Reviews** and **Refresh** open the app |
| Lock Screen | The number, with or without the first question | Opens the app |

- Tap the computer's name for the next computer. **All computers** counts them together. Every widget shows the same choice.
- **Read 10:20** means the rows are more than 15 minutes old. **Offline** means the last try didn't reach the computer. The rows are then from the time it shows.
- A widget changes when you use the app, when you leave it and, with **Notifications** on, when something changes on the computer. iOS can hold such a change back. **Refresh** reads every computer now.
- A locked phone shows the numbers and hides the titles. To show them, allow it in iPhone **Settings**, at the passcode page's **Allow Access When Locked**.
- A computer that you remove leaves the widgets at once.

## Lock with Face ID

The lock is on from the start. It asks when the app opens, and after 5 minutes in the background.

1. Tap the computer's name, then **Computers** opens.
2. Tap **Lock**.
3. Turn **Lock Sindri** on or off.
4. Choose **Every time**, **After 1 minute**, **After 5 minutes** or **After 15 minutes**.

When the app is locked, tap **Unlock with Face ID**. Tap **Use passcode** if Face ID does not work.

## The closed and the open Duo

| Page | Closed | Open |
|---|---|---|
| **Boards**, **Projects**, **Reviews** and **Needs You** | A list, then one item | The list and one item side by side |
| **Wall** | One session | Two sessions side by side |
| **Mate** and a session | The chat or the terminal | The chat and the terminal side by side |

On **Mate**, tap **Terminal** first. **Hide terminal** closes it again.

## It says …

| It says | Do this |
|---|---|
| **Not connected.** | Tap **Try again**. |
| `Lost the connection: asleep or off` | Do what the reason says. Then tap **Try again**. |
| **No network on this phone** | Connect to Wi-Fi or mobile data. |
| `Reconnecting to Studio Mac…` | Wait. |
| `Reconnecting to Studio Mac: no answer yet`, or another reason | Tap **Try again**. |
| **The list moved just as you tapped, so your answer wasn't sent. Tap again.** | Tap the answer again. |
| **The question changed. Check your answer.** | Read the question again. Change your text, then tap **Send answer**. |
| **This one was answered or changed meanwhile, so your answer wasn't sent.** | Read what waits now. |
| **This phone has no passcode, so it can't confirm a yes. Answer on the computer.** | Answer on the computer, or set a passcode on the iPhone. |
| **The check didn't pass, so nothing changed.** | Try the Face ID check again. |
| **No board yet. Make one in Sindri on the computer.** | Make a board on the computer. |
| **This card left the column. Pick another from the list.** | Pick another card. |
| **The agent asks a question now. Answer it in Needs You.** | Tap **Needs You**. |
| **Another reply is on its way to the agent.** | Wait, then send. |
| **Sindri can't tell whether the last reply reached the agent. Look at the agent's terminal before you send another one.** | Look at the terminal. Then tap **Release**, then **Yes, release**. |
| **The computer didn't answer, so your reply may have arrived. Your text is still here. Sending the same text again never delivers it twice.** | Tap **Send** again. |
| **Not sent yet. Another agent works on this card now. Tap Send again to send your text to it.** | Tap **Send** again if the new agent may have the text. |
| **View only. Type into this one on the computer.** | Type on the computer. |
| **This session ended.** | Tap **Try again**. If it stays, start a new agent. |
| **The computer has too many terminals open. Close one there.** | Close a terminal on the computer. Then tap **Try again**. |
| **Remote access is off on the computer.** | Turn it on in Sindri on the computer. Then tap **Try again**. |
| **This phone's access ended. Pair it again on the computer.** | Pair the phone again. |
| **The chat comes when the agent has started** | Wait. |
| **This session has no chat. Use its terminal.** | Use the terminal below the sentence. |
| **Read only here. Type in its terminal.** | Type in the terminal. |
| **The agent is asking. Answer in the terminal.** | Closed: tap **Open terminal**. Open: answer in the terminal beside the chat. |
| **May have arrived. Look in the terminal.** | Read the terminal before you send again. |
| **May not have arrived. Look in the terminal.** | Read the Mate's terminal before you send again. |
| **Commands that start with / or ! only work in the terminal.** | Type the command in the terminal. |
| **Couldn't load older messages. Try again** | Tap it. |
| **Can't reach Studio Mac. Tap it to try again.** | Tap the computer in the list. |
| **A notification is waiting. Send or clear your answer on** another computer**, then tap its name.** | Send or clear the text. Then tap the computer's name: the notification opens. |
| **A notification is waiting. Finish this page and Sindri opens it.** | Finish the page or go back. |
| **That notification is from a computer this phone isn't paired with.** | Add the computer again if you still use it. |
| **Not sure it started.** | Look on the computer. Then tap **Check again**. |
| **It may still be starting.** | Wait. Then tap **Check again**. |
| **The computer couldn't start it. Check tmux and the repo there, then try again.** | Check both on the computer. |
| **Sindri on the computer doesn't let this phone start agents.** | Update Sindri on the computer. |
| **Sindri can't see which lanes are stopped on this computer** | Read the line under it. Just after Sindri starts, wait. If it says that Sindri doesn't send this, update Sindri. If the read failed, run `aw-meta status` on the computer. |

## What the phone can't do

- Make a board or a card.
- Change Sindri's settings. You can change only the lock, notifications and the list of computers.
- Type into a session that says **View only**.
- Send a message that starts with `/`, `!` or `?` from a chat.
- Scroll a program that fills the whole terminal screen.
- Answer the cards that say **Open Sindri on the computer to act on this.**

Nobody has checked this page on a real iPhone yet.
