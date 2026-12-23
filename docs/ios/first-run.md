# From nothing to the phone app in a simulator

Do this on your Mac, once. You need no Apple account, and it installs no background job. It works once the phone project is in main.

1. Install Xcode from the App Store. Open it once and let it install its iOS parts.
2. Get the code: `git clone https://github.com/jthorare/agentic-workflow.git && cd agentic-workflow`
3. Get .NET: `curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh && bash /tmp/dotnet-install.sh --jsonfile global.json`
4. Put it on your PATH: `echo 'export PATH="$HOME/.dotnet:$PATH"' >> ~/.zshrc && source ~/.zshrc`
5. Add the iOS tools for .NET: `dotnet workload install ios --version 10.0.403`. The version is the one in `global.json`. Without it, .NET installs the newest tools, and those refuse an older Xcode.
6. Check: `bash scripts/ios-sim.sh --check`. Do what it prints, then run it again until it says `ready`.
7. Start the app: `bash scripts/ios-sim.sh`. The first build takes several minutes. It ends with a list of things to try.

Don't set up the Mac box, its Claude session or the TestFlight release yet. They wait for their security review.

## A separate account for the Mac box (recommended)

The Mac box runs code from pull requests. In your own account, that code is one macOS user away from your signing key, your keychain and your files. A second account keeps them apart. Do these steps by hand, once, before you set up the box:

1. System Settings > Users & Groups > Add User. Make a **Standard** account, for example `aw-macbox`. Give it its own password, and don't sign in to your Apple account or iCloud in it.
2. Check that your own home folder is closed to others: in your account, run `chmod 700 ~`.
3. Sign in to the new account (switch users, don't log out of yours).
4. Do steps 2 to 6 above in it.
5. Make a GitHub token for the box only. Use a fine-grained token for this one repo, with read access to code and pull requests and write access to issues. Run `gh auth login` in the new account with that token, not your own login.
6. Set up the box as `docs/ios/mac-box.md` says.

Keep the signing key and the TestFlight release in your own account. The box needs its account to stay signed in.

## Before the first TestFlight upload

1. Do the one-time setup in `docs/ios/testflight.md`.
2. Answer Apple's export compliance question: set `ITSAppUsesNonExemptEncryption=true` or `false` in `~/.aw-ios-release/release.conf`. The release refuses to publish while it is empty.
