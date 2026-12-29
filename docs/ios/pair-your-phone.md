# Pair your phone

The Sindri app on your iPhone reaches your computer over ssh. The phone makes the pair code itself, so you never type one. The host, user and names below are samples.

| On this page | Sample |
|---|---|
| The computer's name on the phone | `Studio Mac` |
| Host | `studio-mac.local` |
| User (your login name on the computer) | `alex` |
| Port (ssh) | `22` |

## Install from TestFlight

Your build must be in TestFlight first, and you must be on its tester list ([testflight.md](testflight.md)). The app needs iOS 17 or newer.

1. Install **TestFlight** from the App Store on the iPhone.
2. Open the invitation that Apple sent you.
3. Tap **Install** next to **Sindri** in TestFlight.

## Prepare the computer

1. Install Sindri, if the computer has none: run these three commands.

   ```bash
   git clone https://github.com/jthorare/agentic-workflow.git ~/repos/agentic-workflow
   cd ~/repos/agentic-workflow
   ./setup.sh
   ```

2. Open the Sindri app on the computer: run `sindri` in a terminal. That starts Sindri and opens remote access.
3. Turn on ssh. On a Mac: **System Settings › General › Sharing › Remote Login**. On Linux: start `sshd`.
4. Check remote access: run `sindri remote status`. It must say that the port is open. If it is off, run `sindri remote on`.
5. Note your login name: run `whoami`.
6. Note the host name. On a Mac, the Remote Login page shows it.

You don't need `sindri remote pair`. The phone runs it over ssh.

The phone must be able to reach the computer: the same network, or your VPN.

## Add the computer on the phone

1. Open **Sindri** on the iPhone. The app locks itself by default, so unlock it if it asks.
2. Tap **Add computer**.
3. Type `Studio Mac` in **Name**.
4. Type `studio-mac.local` in **Host**. If you paste `alex@studio-mac.local`, the phone fills **User** too.
5. Type `alex` in **User**.
6. Leave **Port** at `22`.
7. Type the login password in **The computer's password**. The phone uses it once, to add its own key to the computer.
8. Tap **Add computer**.
9. Tap **Allow** if iOS asks about your local network.
10. Read the **Fingerprint** screen.
11. On the computer, run the command that the screen shows, such as `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub`.
12. Compare the two fingerprints.
13. Tap **It matches: trust this computer**. If they differ, tap **Doesn't match: stop**.

The phone then shows these steps under **Connecting…**: `Reaching studio-mac.local`, `Signing in as alex`, `Checking Sindri`, `Opening the connection` and `Pairing this phone`.

### If the computer takes no password

1. Fill in **Name**, **Host**, **User** and **Port**.
2. Tap **This computer refuses passwords: use a key**.
3. Tap **Copy line**.
4. Send the line to yourself, so that you can paste it on the computer.
5. On the computer, run `mkdir -p -m 700 ~/.ssh`.
6. Run this command, with your line between the quotes:

   ```bash
   printf '\n%s\n' 'PASTE THE LINE HERE' >> ~/.ssh/authorized_keys
   ```

7. Run `chmod 600 ~/.ssh/authorized_keys`.
8. Tap **Connect** on the phone, then check the fingerprint as above.

## Check that it worked

1. The phone leaves **Connecting…** and shows the computer's pages, with `Studio Mac` at the top.
2. Tap `Studio Mac`. The **Computers** screen shows `alex@studio-mac.local · connected`.
3. On the computer, Sindri writes a notice with the phone's name and the command that removes it. A Mac also shows a banner when `terminal-notifier` is installed.
4. `sindri remote status` lists the phone under its paired devices.

Next: [Use your phone](use-your-phone.md).

## What the form says

| The phone says | Do this |
|---|---|
| Give the computer a name. | Fill in **Name**. |
| The name is too long. 100 characters is the most. | Type a shorter name. |
| Type the host name or address only, such as studio-mac.local. | Remove spaces, a path or other extras from **Host**. |
| Type the login name you use on the computer. | Put the result of `whoami` in **User**. |
| The port is a number from 1 to 65535. | Type `22`, unless your ssh uses another port. |
| Type the computer's password. | Type it, or use a key. |
| The line couldn't be copied. Select it and copy it by hand. | Select the key line and copy it yourself. |

## What the Lock screen says

| The phone says | Do this |
|---|---|
| This phone has no passcode, so Sindri can't lock. Set a passcode in the phone's Settings first. | Set an iPhone passcode, then turn the lock on again. |

## What the phone says when it can't connect

`<computer>` is the name you gave it. `<user>` is the login name.

| The phone says | Do this |
|---|---|
| **That password didn't work.** `<computer>` didn't accept the password for `<user>`. Check the user name too. | Tap **Enter it again**. |
| **`<computer>` only takes keys.** It doesn't accept passwords over ssh. Add this phone's key by hand instead. | Tap **Use a key**. |
| **`<computer>` no longer knows this phone.** The phone's key was removed from the computer. | Tap **Enter password**. If the computer refuses passwords, tap **This computer refuses passwords: use a key** on that form. |
| **`<computer>` has this phone's key but refuses it.** | Allow key sign-in in `sshd` for `<user>`. Run `chmod go-w ~ ~/.ssh ~/.ssh/authorized_keys` on the computer. Tap **Try again**. |
| **`<computer>` refused the connection.** Remote Login is probably off. | Turn on Remote Login (Mac) or start `sshd` (Linux). Tap **Try again**. |
| **Can't reach `<computer>`.** It is asleep, off, or on another network. | Wake it or open its lid. Away from home, connect your VPN. Tap **Try again**. |
| ...If it is awake, iPhone may be keeping Sindri off your network. | Tap **Open Settings**, or go to **Settings › Privacy & Security › Local Network** and turn on Sindri. |
| **This phone has no network.** | Connect to Wi-Fi or mobile data. |
| **Sindri isn't installed on `<computer>`.** | Tap **Copy install steps**, run them on the computer, then tap **Try again**. |
| **Sindri isn't running on `<computer>`.** | Tap **Start Sindri**, or open the Sindri app on the computer. |
| **`<computer>` is still starting.** | Wait, then tap **Try again**. |
| **Remote access is off on `<computer>`.** | Turn it on in Sindri's **Settings** on the computer, or run `sindri remote on`. |
| **`<computer>`'s remote port is closed.** Sindri runs there, but the phone can't get in. | Run `sindri remote status` on the computer. It says why and what to do. Then tap **Try again**. |
| **`<computer>`'s fingerprint changed.** | Tap **Compare fingerprints**. Trust the new one only if you know why it changed, such as a reinstall. |
| **This isn't the `<computer>` this phone knows.** Another Sindri install answers under this name. | If you reinstalled Sindri, tap **It's a new install: use it**, then tap **Use this install** on the next screen. Otherwise tap **Don't connect**. If the screen says that the computer got your password, change it. |
| **This phone's access ended.** | Tap **Pair again**. |
| **ssh doesn't trust `<computer>`'s key.** | Connect once in a terminal, check the fingerprint there, then tap **Try again**. A phone is not expected to show this. |
| **Can't read the saved identity of `<computer>`.** | Tap **Check the fingerprint and pair again**. |
| **Can't reach Sindri's data. Try again.** | Tap **Try again**. The phone stays paired. |
| **ssh on `<computer>` doesn't allow tunnels.** | Try again in a minute. If it stays, set `AllowTcpForwarding yes` in `/etc/ssh/sshd_config` on the computer and restart ssh. |
| **This phone couldn't read its key.** | Unlock the phone and tap **Try again**. |

### "The connection to `<computer>` stopped"

This title covers every other failure. The line under it says which one.

| The line under it | Do this |
|---|---|
| `<computer>` gave no reason. Try again. | Tap **Try again**. |
| It met an error that this phone can't explain. Run 'sindri doctor' on the computer. An `SND-` code may stand after "error". | Run `sindri doctor` on the computer. The phone hides a reason that holds an address. |
| Nothing answered the pair call. Check that the computer is awake, then try again. | Wake the computer. Tap **Try again**. |
| The computer didn't take the pair code. Try again for a new one. | Tap **Try again**. A new code comes. |
| The computer's remote port closed while pairing. Run 'sindri remote status' on the computer, then try again. | Run `sindri remote status` on the computer. Then tap **Try again**. |
| The computer got too many wrong pair codes. Wait a minute, then try again. | Wait a minute. Tap **Try again**. |
| Sindri on the computer can't read its own data. Try again. If it stays, run 'sindri doctor' on the computer. | Tap **Try again**. If it stays, run `sindri doctor` on the computer. |
| The computer refused to pair (HTTP ...). Update Sindri on both sides, then try again. | Update Sindri on the computer and the app in TestFlight. Tap **Try again**. |
| the computer named no install id or no usable remote port (update Sindri on the computer) | Update Sindri: `git pull`, then `./setup.sh`. |
| 'sindri remote status --json' (or 'remote pair') answered in a shape this app can't read | Update Sindri on the computer, or the app in TestFlight. |
| 'sindri remote status --json' (or 'remote pair') said: ... | Read the `SND-` code and text in that line, and run `sindri doctor`. |
| the login shell on the computer couldn't run 'sindri remote status --json' (or 'remote pair') | Set your login shell to `sh`, `bash` or `zsh`. |
| the computer showed no host key, pairing gave no credential, or the computer's Sindri gave an answer this app doesn't take | Tap **Try again**. If it stays, update Sindri and the app. |

## Remove a computer

1. Tap **Edit** on the **Computers** screen.
2. Tap the computer.
3. Tap **Remove computer**.
4. Keep **Also remove this phone's key from the computer** on.
5. Tap **Remove computer**.

If the phone can't remove its key, the computer stays in the list and the screen says why. Fix that and tap **Remove computer** again. **Remove from this phone only** leaves the key. The screen then says which line to delete from `~/.ssh/authorized_keys`.

| The screen says | Do this |
|---|---|
| This phone couldn't make sure that its key is gone from `<computer>` ... | Do what the sentence after it says. |
| ... shows another fingerprint than the one this phone trusted, or This phone hasn't trusted its fingerprint yet | Connect to the computer first and compare the fingerprint. |
| It didn't answer. | Wake the computer, check the network, then try again. |
| It refused the connection. | Turn on Remote Login (Mac) or start `sshd` (Linux). |
| It doesn't take this phone's key any more | Delete the line on the computer by hand. |
| This phone couldn't use its key | Unlock the phone and try again. |
| It was stopped before the computer answered, It didn't say that the key is gone, or The computer gave no reason | Try again. |
| `<computer>` didn't say that it forgot this phone's address for notifications ... | Try again. Or tap **Remove from this phone only**, then run `sindri remote revoke <device>` on the computer. |
| This phone couldn't delete what it saved for `<computer>` ... | Try again. |
| This phone's key may still be on ... | Delete the key line on each computer that the screen names. |

Removing the computer on the phone does not end the pairing on the computer. To end it, run `sindri remote revoke <device>` there. See [remote.md](../sindri/remote.md#revoke).

Nobody has checked this page on a real iPhone yet.
