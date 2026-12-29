# Pair your phone

The Sindri app on your iPhone reaches your computer over ssh. The phone asks the computer for its pair code, so you never type one. The names on this page are samples.

| Field on the phone | Sample |
|---|---|
| Name | `Studio Mac` |
| Host | `studio-mac.local` |
| User (your login name on the computer) | `alex` |
| Port (ssh) | `22` |

## Prepare the computer

These steps are for a Mac. The last part of step 1 and of step 4 covers Linux.

1. Turn on **System Settings › General › Sharing › Remote Login**. Under **Allow access for**, include your own user. On Linux, start `sshd`.
2. If the computer has no Sindri, run these three commands.

   ```bash
   git clone https://github.com/jthorare/agentic-workflow.git ~/repos/agentic-workflow
   cd ~/repos/agentic-workflow
   ./setup.sh
   ```

3. Open the Sindri app: run `sindri` in a terminal. That starts Sindri and opens remote access.
4. Run `sindri remote status`. The first line must be this one (the port can differ). Do this on Linux too.

   ```text
   remote access: on, listening on 127.0.0.1:7411
   ```

5. Run `whoami` to see your login name.
6. Note the computer's host name. The Remote Login page shows it. It works at home; see **Away from home** below.

With no paired device, the status ends with `no paired devices (pair one: sindri remote pair)`. You don't need that command: the phone runs it over ssh.

Other first lines, and what they mean:

| `sindri remote status` prints | Do this |
|---|---|
| `remote access: off, someone ran 'sindri remote off' here (turn it on: sindri remote on)` | Run `sindri remote on`. |
| `remote access: unknown, Sindri is not running here (start it: sindri --headless)` | Open the Sindri app, or run `sindri --headless`. |
| `remote access: on, but 127.0.0.1:7411 is closed:` and a reason | Do what the reason says. |

The app has the same switch under **Settings**, **Remote access**: **Turn on** and **Turn off**.

The phone must be able to reach the computer: the same network, or your VPN.

### Away from home

A VPN usually does not carry `.local` names. Use the computer's VPN name or address as the host. To change it later, open **Computers**, tap **Edit**, tap the computer, change **Host** and tap **Save**. The phone keeps the fingerprint you trusted.

## Install the app

Your build must be in TestFlight first, and you must be on its tester list ([testflight.md](testflight.md)). The app needs iOS 17 or newer.

1. Install **TestFlight** from the App Store on the iPhone.
2. Open the invitation that Apple sent you.
3. Install **Sindri** in TestFlight.

## Add the computer on the phone

1. Open **Sindri**. If it says **Sindri is locked**, tap **Unlock with Face ID**. The button names your phone's own check.
2. Under **Add your computer**, tap **Add computer**.
3. Type `Studio Mac` in **Name**.
4. Type `studio-mac.local` in **Host**. If you paste `alex@studio-mac.local`, the phone fills **User** too.
5. Type `alex` in **User**.
6. Leave **Port** at `22`.
7. Type your login password in **The computer's password**. The phone uses it once, to add its own key to the computer.
8. Tap **Add computer**.
9. If iOS asks for access to your local network, allow it.
10. The **Fingerprint** screen says `First time connecting to studio-mac.local. Make sure this is your computer: its fingerprint must match.`
11. On the computer, run the command under **To see it on the computer, run**. For example: `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub`.
12. Compare the two fingerprints. The phone shows its one in groups of eight.
13. Tap **It matches: trust this computer** only if every character after `SHA256:` is the same. Ignore the phone's spaces. If not, tap **Doesn't match: stop** and check **Host**.

Under **Connecting…**, the phone ticks these steps: `Reaching studio-mac.local`, `Signing in as alex`, `Checking Sindri`, `Opening the connection` and `Pairing this phone`.

### If the computer takes no password

1. Fill in **Name**, **Host**, **User** and **Port**.
2. Tap **This computer refuses passwords: use a key**.
3. The **Sign in with a key** screen says `Add this line to ~/.ssh/authorized_keys on Studio Mac, then tap Connect.` Tap **Copy line**.
4. Send the line to the computer.
5. On the computer, run `mkdir -p -m 700 ~/.ssh`.
6. Run this command, with your line between the quotes.

   ```bash
   printf '\n%s\n' 'PASTE THE LINE HERE' >> ~/.ssh/authorized_keys
   ```

7. Run `chmod 600 ~/.ssh/authorized_keys`.
8. Tap **Connect** on the phone. Then check the fingerprint as above.

## Check that it worked

1. The phone shows the computer's tabs, with `Studio Mac` at the top.
2. Tap `Studio Mac`. Under **Computers**, its row says `alex@studio-mac.local · connected`.
3. On the computer, `sindri remote status` lists the phone with its id, its name and when it paired. So does **Paired devices** in the app's settings.
4. Sindri also adds a notice to `notifications.jsonl` in its folder (`~/.agentic-workflow/sindri-app` unless you changed it). The notice starts `A device was paired with Sindri:` and ends with the command that removes the phone. A Mac shows a banner only with `terminal-notifier` installed, and Linux uses `notify-send`.

A paired phone can do much on your computer, such as type into a terminal and start agents. Read [What a paired device may do](../sindri/remote.md#what-a-paired-device-may-do).

## What you see when something is wrong

`<computer>` is the name you gave it, `<user>` the login name and `<host>` the host.

### On the form and the Lock screen

| What you see | What it means | What to do |
|---|---|---|
| `Give the computer a name.` | **Name** is empty. | Fill it in. |
| `The name is too long. 100 characters is the most.` | **Name** is too long. | Type a shorter one. |
| `Type the host name or address only, such as studio-mac.local.` | **Host** holds something else too. | Remove spaces, paths and other extras. |
| `Type the login name you use on the computer.` | **User** is empty or not a login name. | Type what `whoami` prints. |
| `The port is a number from 1 to 65535.` | **Port** is not a port. | Type `22`, unless your ssh uses another one. |
| `Type the computer's password.` | The password field is empty. | Type it, or use a key. |
| `The line couldn't be copied. Select it and copy it by hand.` | **Copy line** failed. | Select the line and copy it. |
| `This phone has no passcode, so Sindri can't lock. Set a passcode in the phone's Settings first.` | The lock needs a passcode. | Set an iPhone passcode. |
| `The check didn't pass, so nothing changed.` | You did not pass the Face ID or passcode check. | Try the change again. |

### When it can't connect

The first column gives the screen's title. **Try again**, and each other button, is on that screen.

| What you see | What it means | What to do |
|---|---|---|
| `That password didn't work` | The computer didn't accept the password for `<user>`. | Check the user name, then tap **Enter it again**. |
| `<computer> only takes keys` | ssh there accepts no password. | Tap **Use a key**. |
| `<computer> no longer knows this phone` | The phone's key is gone from the computer. | Tap **Enter password**. |
| `<computer> has this phone's key but refuses it` | ssh ignores the key. | Allow key sign-in for `<user>`, make `~/.ssh` writable by you only, then tap **Try again**. |
| `<computer> refused the connection` | Remote Login is probably off. | Turn it on, or start `sshd`. Tap **Try again**. |
| `Can't reach <computer>` | It is asleep, off, or on another network. | Wake it or open its lid. Tap **Try again**. |
| `Away from home? <host> only answers on your home network. Connect your VPN first.` | The host is a home-network name. | Connect your VPN, and see **Away from home** above. |
| `If it is awake, iPhone may be keeping Sindri off your network. ...` | iOS may block the local network. | Tap **Open Settings** and turn on **Local Network** for Sindri. |
| `This phone has no network` | The phone is offline. | Connect to Wi-Fi or mobile data. |
| `Sindri isn't installed on <computer>` | The phone signed in but found no `sindri`. | Tap **Copy install steps**, run them on the computer, then tap **Try again**. |
| `Sindri isn't running on <computer>` | Sindri is stopped. | Tap **Start Sindri**, or open the Sindri app on the computer. |
| `<computer> is still starting` | Sindri is opening its port. | Wait, then tap **Try again**. |
| `<computer> is still starting. This phone tries again by itself.` | The same, while the phone connects. | Wait. |
| `Remote access is off on <computer>` | Someone turned remote access off. | On the computer: **Settings**, **Remote access**, **Turn on**. |
| `<computer>'s fingerprint changed` | The host key is new, for example after a reinstall. | Tap **Compare fingerprints**. Run the command shown on the computer itself. Trust the new one only if it matches and you know why it changed. |
| `This isn't the <computer> this phone knows` | Another Sindri install answers under this name. | If you reinstalled Sindri, tap **It's a new install: use it**, then **Use this install**. Otherwise tap **Don't connect**. |
| `... change the password you typed.` (same screen) | That computer may have your password and the phone's key. | If it isn't yours, change the password. Tap **Remove this phone's key**. |
| `This phone's access ended` | The computer no longer accepts the phone. | Tap **Pair again**. |
| `Can't read the saved identity of <computer>` | The phone can't compare fingerprints. | Tap **Check the fingerprint and pair again**. |
| `Can't reach Sindri's data. Try again.` | Sindri can't read its own data. The phone stays paired. | Tap **Try again**. |
| `ssh on <computer> doesn't allow tunnels` | The computer refused the tunnel. | Try again in a minute. If it stays, set `AllowTcpForwarding yes` in `/etc/ssh/sshd_config` and restart ssh. |
| `This phone couldn't read its key` | The phone could not use its key. | Unlock the phone and tap **Try again**. |

### `The connection to <computer> stopped`

This title covers the other failures. The line under it says which one. Tap **Try again** after the fix.

| What you see | What it means | What to do |
|---|---|---|
| `<computer> gave no reason. Try again.` | No cause is known. | Tap **Try again**. |
| `It met an error that this phone can't explain. Run 'sindri doctor' on the computer.` | The cause holds an address, so the phone hides it. A closed port can end here. | Run `sindri remote status` and `sindri doctor`. |
| `remote access is on, but its port isn't listening` ... | Sindri runs, but its remote port is closed. | Run `sindri remote status`. It says why. |
| `nothing answered the pair call` | The computer didn't answer through the tunnel. | Wake the computer. |
| `the computer answered the pair call with` and a number | Sindri refused to pair. With `429`, the code was wrong after too many wrong codes, for example because a newer code replaced it. | Wait a minute, then try again. If it stays, run `sindri remote status` and `sindri doctor`. |
| `the computer named no install id or no usable remote port (update Sindri on the computer)` | Sindri there is too old. | Update Sindri: `git pull`, then `./setup.sh`. |
| `'sindri remote status --json' answered in a shape this app can't read` ... | The app and Sindri don't match. The line can name `remote pair` instead. | Update Sindri and the app. |
| `'sindri remote status --json' said:` ... | Sindri refused and gave an `SND-` code. The line can name `remote pair`. | Read the code, and run `sindri doctor`. |
| `the login shell on the computer couldn't run` ... | The login shell can't run the command. | Use `sh`, `bash` or `zsh` as your login shell. |
| `adding the key failed:` ... | The computer didn't take the phone's key. | Read the rest of the line, and check `~/.ssh`. |
| `the computer showed no host key`, `pairing gave no credential` or `the computer's Sindri gave an answer this app doesn't take` | The connect didn't finish. | Tap **Try again**. If it stays, update Sindri and the app. |

## Remove the phone

Do all three parts. Removing the computer on the phone does not end the pairing. Revoking does not end ssh access.

Lost the phone? Don't start here. Follow [A lost or stolen laptop or phone](../sindri/remote.md#a-lost-or-stolen-laptop-or-phone): revoke, delete the key line, restart the computer, then check again.

### On the phone

1. Tap the computer's name. Under **Computers**, tap **Edit**.
2. Tap the computer, then **Remove computer**.
3. The screen asks `Remove Studio Mac?`. Keep **Also remove this phone's key from the computer** on.
4. Tap **Remove computer**.

That deletes the phone's line in `~/.ssh/authorized_keys`. If the phone can't, the computer stays in the list and the screen says why. **Remove from this phone only** leaves the key.

| What you see | What it means | What to do |
|---|---|---|
| `This phone couldn't make sure that its key is gone from <computer>` ... | The key may still be there. | Do what the rest of the screen says. |
| `... shows another fingerprint than the one this phone trusted` ... or `This phone hasn't trusted <computer>'s fingerprint yet` ... | The phone did not sign in. | Connect first and compare the fingerprint. |
| `It didn't answer.` ... | The computer is out of reach. | Wake it, then try again. |
| `It refused the connection.` ... | ssh is off. | Turn on Remote Login or start `sshd`. |
| `It doesn't take this phone's key any more` ... | The phone can't sign in. | Delete the line by hand. |
| `This phone couldn't use its key` ... | The phone is locked or its key failed. | Unlock the phone and try again. |
| `It didn't say that the key is gone.` or `The computer gave no reason.` | The result is unknown. | Try again. |
| `This phone couldn't delete what it saved for <computer>` ... | The phone's own store failed. | Try again. |
| `This phone's key may still be on` ... or `More than one Sindri install answered as <computer>` ... | The key may be on another computer. | Delete the key line on each one that the screen names. |

### On the computer: end the pairing

1. Run `sindri remote status` and find the id of the phone.
2. Run `sindri remote revoke <device>` with that id. It prints that the device is `revoked` and how many connections ended.

Or use **Settings**, **Remote access** in the app: tap **Remove** beside the phone, then **Remove device**.

### On the computer: take the key off

If the phone did not delete its key, delete its line in `~/.ssh/authorized_keys`. The line ends in `sindri-phone:` and an id. This is not the id from `sindri remote status`. The app never saves the password, so changing it is only a precaution.

See [Revoke](../sindri/remote.md#revoke) and [A lost or stolen laptop or phone](../sindri/remote.md#a-lost-or-stolen-laptop-or-phone).

## Keep the computer awake

A computer that sleeps can't answer the phone. While remote access is on, Sindri keeps it from idle sleep only on power. So plug it in, and leave a laptop's lid open: closing the lid puts it to sleep. See [Stay awake while it is on](../sindri/remote.md#stay-awake-while-it-is-on).

## What a paired phone may not do

Sindri refuses these from a phone. Do them on the computer.

- Turn remote access on or off, make a pair code, or remove a paired device.
- Change the profile, connect an account, or run setup.
- Stop or restart Sindri.
- Work with workflows. The phone can still answer a workflow's question.
- Open the todos or the **Messages** page.

The full list is in [What a paired device may do](../sindri/remote.md#what-a-paired-device-may-do).

## Five things to try on the first day

1. **Answer a question.** Tap **Needs You**, then tap an answer button. To use your own words, type in **Your answer** and tap **Send answer**. A yes to a risky item asks for Face ID or your passcode. With nothing waiting, the page says **Nothing needs you**.
2. **Open a card.** Tap **Boards**, tap a board, tap a column, then tap the card. With no board, make one on the computer first.
3. **Type in a terminal.** Tap **Wall**, tap a session's name, then tap **Type**. **View only** means that you type into that session on the computer.
4. **Start an agent.** Tap **Wall**, then **+**. With no sessions, tap **Start an agent**. Choose a repo and an agent, type in **What should it do?** and tap **Start**. The agent runs without permission prompts.
5. **Chat with it.** Tap **Wall**, then the speech bubble next to the name of a Claude or Codex session. Type in **Message the agent** and tap **Send**.

[Use your phone](use-your-phone.md) says what else the app does.
