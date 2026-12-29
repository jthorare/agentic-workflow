# From nothing to the phone app in a simulator

Do this on your Mac, once. You need no Apple account, and it installs no background job. It works once the phone project is in main.

1. Install Xcode from the App Store. Open it once and let it install its iOS parts.
2. Get the code: `git clone https://github.com/jthorare/agentic-workflow.git && cd agentic-workflow`
3. Get .NET: `curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh && bash /tmp/dotnet-install.sh --jsonfile global.json`
4. Put it on your PATH: `echo 'export PATH="$HOME/.dotnet:$PATH"' >> ~/.zshrc && source ~/.zshrc`
5. Add the iOS tools for .NET: `dotnet workload install ios --version 10.0.403`. The version is the one in `global.json`. Without it, .NET installs the newest tools, and those refuse an older Xcode.
6. Check: `bash scripts/ios-sim.sh --check`. Do what it prints, then run it again until it says `ready`.
7. Start the app: `bash scripts/ios-sim.sh`. The first build takes several minutes. It ends with a list of things to try.

To pair a real iPhone with your Mac, follow [pair-your-phone.md](pair-your-phone.md).

For the Mac box and the TestFlight release, follow [setup.md](setup.md).

## A separate account for the Mac box (recommended)

The Mac box runs code from pull requests. In your own account, that code is one macOS user away from your signing key, your keychain and your files. A second account keeps them apart. The steps are in [setup.md](setup.md), part B.

## Before the first TestFlight upload

1. Do the one-time setup in `docs/ios/testflight.md`.
2. Answer Apple's export compliance question: set `ITSAppUsesNonExemptEncryption=true` or `false` in `~/.aw-ios-release/release.conf`. The release refuses to publish while it is empty.
