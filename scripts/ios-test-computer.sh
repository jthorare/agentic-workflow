#!/usr/bin/env bash
# scripts/ios-test-computer.sh — a test computer for the phone app in the simulator, on this Mac: a separate Sindri with its
# own home, ports and tmux folder, and its own ssh server on 127.0.0.1. Stand-in agents only. How to use it: docs/ios/mac-box.md.
#
#   scripts/ios-test-computer.sh start    start it (a second start says it already runs)
#   scripts/ios-test-computer.sh status   what runs and how to reach it: exit 0 all of it runs, 1 not
#   scripts/ios-test-computer.sh stop     end what start started and remove its folder
#
# The stand-ins do nothing with a line unless it is one of these, typed in their terminal or sent from the phone:
#   busy <seconds>   (1 to 3600) the turn stays open that long and then ends, so a text sent meanwhile waits and is delivered then
#   limit            (the line 'limit', claude only) the turn ends on a usage limit, as Claude Code reports it: an API error entry in the transcript,
#                    and the StopFailure hook in place of Stop. The next line starts a turn again.
# A claude that Sindri launched also runs the start and turn hooks of its launch's --settings file, when that file is in the folder.
#
# All of it is in one folder: IOS_TEST_DIR (default ~/.agentic-workflow/teams/mac/test-computer). Ports: IOS_TEST_PORT 7520,
# IOS_TEST_REMOTE_PORT 7521, IOS_TEST_SSH_PORT 7522. The build: IOS_TEST_SINDRI (default this checkout's debug build).
# It never uses the owner's Sindri home or ports, ~/.ssh, Remote Login or sudo. Every process gets an environment built from
# nothing (env -i): no token, key or ssh agent of the owner, and no model program on its PATH.
# It is not a sandbox: whoever holds a key in the folder's authorized_keys has a shell as this user. sshd starts the forced
# command through this user's login shell, so zsh reads the real ~/.zshenv before the clean environment begins.
# Exit: 0 ok, 1 it could not start or stop, or (status) does not run, 2 refused or bad arguments.
# Test hooks (scripts/tests/ios-test-computer.test.sh): IOS_TEST_SSHD, IOS_TEST_SSH. macOS bash 3.2.
set -uo pipefail
umask 077

ROOT="$(cd "$(dirname "$0")/.." && pwd -P)"
SINDRI="${IOS_TEST_SINDRI:-$ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri}"
SSHD="${IOS_TEST_SSHD:-/usr/sbin/sshd}"
SSH="${IOS_TEST_SSH:-/usr/bin/ssh}"
PORT="${IOS_TEST_PORT:-7520}"
REMOTE_PORT="${IOS_TEST_REMOTE_PORT:-7521}"
SSH_PORT="${IOS_TEST_SSH_PORT:-7522}"
# The owner's and the teams' ports.
TAKEN="7410 7411 7480 7481 7482 7491 7492"
MARK=".ios-test-computer"
STANDINS="claude codex cursor-agent agy gemini ollama"

say() { echo "ios-test-computer: $*"; }
refuse() { echo "ios-test-computer: $*" >&2; exit 2; }

# The folder as the disk has it: links and relative parts resolved, also when its last parts don't exist yet.
canon() {
  local path="$1" rest="" hops=0 target
  case "$path" in /*) ;; *) path="$PWD/$path" ;; esac
  case "/$path/" in */../*) return 1 ;; esac
  while [ ! -d "$path" ]; do
    if [ -L "$path" ]; then
      hops=$((hops + 1)); [ "$hops" -le 16 ] || return 1
      target="$(readlink "$path")"
      case "$target" in /*) path="$target" ;; *) path="$(dirname "$path")/$target" ;; esac
      case "/$path/" in */../*) return 1 ;; esac
      continue
    fi
    [ ! -e "$path" ] || return 1
    rest="/$(basename "$path")$rest"
    path="$(dirname "$path")"
  done
  path="$(cd -P "$path" && pwd -P)" || return 1
  echo "${path%/}$rest"
}

# 0 when $1 is $2, lies in it or holds it. -ef compares the folders themselves, so another spelling is the same folder.
overlaps() {
  local a b low_a low_b
  low_a="$(tr '[:upper:]' '[:lower:]' <<< "$1")" low_b="$(tr '[:upper:]' '[:lower:]' <<< "$2")"
  case "$low_a/" in "$low_b"/*) return 0 ;; esac
  case "$low_b/" in "$low_a"/*) return 0 ;; esac
  a="$1"; while [ "$a" != / ]; do [ "$a" -ef "$2" ] && return 0; a="$(dirname "$a")"; done
  b="$2"; while [ "$b" != / ]; do [ "$b" -ef "$1" ] && return 0; b="$(dirname "$b")"; done
  return 1
}

# Sets DIR, or refuses.
folder() {
  local asked="${IOS_TEST_DIR:-$HOME/.agentic-workflow/teams/mac/test-computer}" home owner real
  DIR="$(canon "$asked")" || refuse "can't use the folder $asked (no '..', no file, no link that goes nowhere)"
  case "$DIR" in *[[:space:]\'\"\\\$\`]*) refuse "the folder path may not hold a space or a quote: $DIR" ;; esac
  # shellcheck disable=SC2046 # one word
  real="$(eval echo "~$(id -un)")"
  for home in "${AW_SINDRI_HOME:-}" "${AW_STATE_DIR:+$AW_STATE_DIR/sindri-app}" "$HOME/.agentic-workflow/sindri-app" "$real/.agentic-workflow/sindri-app" "$HOME/.ssh" "$real/.ssh"; do
    [ -n "$home" ] || continue
    owner="$(canon "$home")" || owner="$home"
    ! overlaps "$DIR" "$owner" || refuse "refused: $asked is, holds or lies in the owner's $home"
  done
  if [ -e "$DIR" ] && [ -n "$(ls -A "$DIR")" ]; then
    [ "$(cat "$DIR/$MARK" 2> /dev/null)" = "$DIR" ] || refuse "refused: $DIR has files this script did not make"
  fi
}

# In UTC: a change of time zone between start and stop must not make a process a stranger.
started_at() { TZ=UTC LC_ALL=C ps -o lstart= -p "$1" 2> /dev/null | sed 's/ *$//'; }
record() { local at; at="$(started_at "$1")"; [ -z "$at" ] || echo "$1|$at|$2" >> "$DIR/pids"; }
# 0 when the recorded process is still the one that was started: same pid and same start time.
ours() { [ -n "$1" ] && [ -n "$2" ] && [ "$(started_at "$1")" = "$2" ]; }
# The pid of a live process of this role.
running() {
  local pid at role
  [ -f "$DIR/pids" ] || return 1
  while IFS='|' read -r pid at role; do
    [ "$role" = "$1" ] && ours "$pid" "$at" && { echo "$pid"; return 0; }
  done < "$DIR/pids"
  return 1
}
# Every process below this one.
below() { local c; for c in $(ps -axo pid=,ppid= | awk -v p="$1" '$2 == p { print $1 }'); do echo "$c"; below "$c"; done; }

# Ends the test computer's processes and nothing else. 1 when one of them is still alive.
end_all() {
  local pid at role all="" sock alive
  [ ! -x "$DIR/bin/sindri" ] || [ ! -f "$DIR/s/control.json" ] || "$DIR/bin/sindri" stop > "$DIR/log/stop.log" 2>&1 || true
  # tmux servers are known by their socket, and only sockets inside the folder are asked.
  if command -v tmux > /dev/null; then
    while IFS= read -r sock; do tmux -S "$sock" kill-server 2> /dev/null || true; done < <(find "$DIR" -type s 2> /dev/null)
  fi
  if [ -f "$DIR/pids" ]; then
    while IFS='|' read -r pid at role; do
      ours "$pid" "$at" || continue
      for alive in "$pid" $(below "$pid"); do all="$all$alive|$(started_at "$alive")"$'\n'; done
    done < "$DIR/pids"
  fi
  for sig in TERM KILL; do
    alive=0
    while IFS='|' read -r pid at; do ours "$pid" "$at" && { kill -"$sig" "$pid" 2> /dev/null; alive=1; }; done <<< "$all"
    [ "$alive" = 1 ] || return 0
    sleep 2
  done
  while IFS='|' read -r pid at; do ! ours "$pid" "$at" || { say "process $pid did not end" >&2; return 1; }; done <<< "$all"
}

# The processes that still name the folder or work in it, without this shell and the ones above it.
naming() {
  local skip=" " p=$$ all pid
  while [ "${p:-0}" -gt 1 ]; do skip="$skip$p "; p="$(ps -o ppid= -p "$p" | tr -d ' ')"; done
  # "axeww" shows the environment too; lsof finds a program whose only tie is its working folder.
  all="$( { ps axeww -o pid=,command= | F="$1/" awk 'index($0, ENVIRON["F"]) { print $1 }'
    p="$(command -v lsof || echo /usr/sbin/lsof)"
    [ ! -x "$p" ] || "$p" -a -u "$(id -u)" -d cwd -Fpn 2> /dev/null |
      F="$1" awk '/^p/ { pid = substr($0, 2) } /^n/ { d = substr($0, 2); if (d == ENVIRON["F"] || index(d, ENVIRON["F"] "/") == 1) print pid }'
  } | sort -un)"
  for pid in $all; do
    case "$skip" in *" $pid "*) continue ;; esac
    # What only served this look is gone by now.
    kill -0 "$pid" 2> /dev/null && echo "$pid"
  done
}

# Deletes the folder. The mark goes last, so that a delete that fails can be run again.
remove_folder() {
  local folder="$DIR"
  find "${folder:?}" -mindepth 1 -maxdepth 1 ! -name "$MARK" -exec rm -rf {} + && rm -f "${folder:?}/$MARK" && rmdir "${folder:?}"
}

# A write, a chmod or a copy goes through a link to what it points at. So before anything is written, every link in the folders
# this script writes to is removed: the link itself, never its target. find doesn't go into a folder that is a link.
drop_links() {
  local folder="$DIR" sub
  for sub in "" /bin /user /user/.ssh /user/work /ssh /log /tmp /s /s/tmux /state /state/cache /state/cache/bin; do
    [ ! -e "${folder:?}$sub" ] && [ ! -L "${folder:?}$sub" ] || find "${folder:?}$sub" -maxdepth 1 -type l -exec rm -f {} +
  done
}

# The fixed environment of every process of the test computer, as NAME=value lines.
environment() {
  local dotnet="" d
  for d in "${DOTNET_ROOT:-}" "$HOME/.dotnet" /usr/local/share/dotnet /usr/share/dotnet; do
    ! ls -d "$d"/shared/Microsoft.NETCore.App/10.* > /dev/null 2>&1 || { dotnet="$d"; break; }
  done
  cat <<ENV
HOME=$DIR/user
PATH=$DIR/bin:/usr/bin:/bin:/usr/sbin:/sbin
SHELL=/bin/bash
TERM=xterm-256color
LANG=en_US.UTF-8
TMPDIR=$DIR/tmp
USER=$(id -un)
LOGNAME=$(id -un)
DOTNET_ROOT=$dotnet
DOTNET_CLI_TELEMETRY_OPTOUT=1
AW_SINDRI_HOME=$DIR/s
AW_SINDRI_PORT=$PORT
AW_SINDRI_REMOTE_PORT=$REMOTE_PORT
AW_STATE_DIR=$DIR/state
AW_SINDRI_APP_NO_MCP=1
AW_TOOLKIT=$ROOT
TMUX_TMPDIR=$DIR/s/tmux
GIT_CONFIG_GLOBAL=$DIR/user/.gitconfig
GIT_CONFIG_NOSYSTEM=1
GIT_SSH_COMMAND=/usr/bin/false
GIT_TERMINAL_PROMPT=0
ENV
}
# The replacement comes from a variable: written in place, bash 3.2 keeps its backslashes and the quoting breaks.
quoted() { local v q="'\\''"; while IFS= read -r v; do printf " '%s'" "${v//\'/$q}"; done; }
# script <file> <what follows the environment>
script() { { echo '#!/bin/sh'; printf 'exec /usr/bin/env -i%s %s\n' "$(environment | quoted)" "$2"; } > "$1" && chmod 700 "$1"; }

hook_provider() { case "$1" in codex) echo codex ;; cursor-agent) echo cursor ;; agy) echo antigravity ;; *) echo claude ;; esac; }

# Folders, stand-ins, the ssh server's keys and config. Everything is written again on each start.
prepare() {
  local p f
  mkdir -p "$DIR/bin" "$DIR/user/.ssh" "$DIR/user/work" "$DIR/s/tmux" "$DIR/state/cache/bin" "$DIR/tmp" "$DIR/log" "$DIR/ssh" || return 1
  chmod 700 "$DIR/s/tmux" "$DIR/user/.ssh"
  # A login shell of macOS puts /etc/paths first (path_helper), and Homebrew's folder can hold a model program. The files
  # in its HOME run after that and set PATH again.
  for f in .bash_profile .profile .zprofile .zshrc; do
    echo "export PATH='$DIR/bin:/usr/bin:/bin:/usr/sbin:/sbin'" > "$DIR/user/$f"
  done
  printf '[user]\n\tname = Test\n\temail = test@example.com\n[credential]\n\thelper =\n' > "$DIR/user/.gitconfig"
  # Programs that would reach the owner: the keychain, the browser, notifications, other computers, GitHub, the Mac's sleep.
  # rex: Sindri looks for it on PATH first, so this one is found before the system folders it also searches.
  for p in security open osascript ssh gh caffeinate terminal-notifier rex; do
    printf '#!/bin/sh\necho "%s: not on the test computer" >&2\nexit 1\n' "$p" > "$DIR/bin/$p"
  done
  # Writes one message and its answer into a transcript, as lines that Sindri reads from Claude Code. The texts are data only.
  cat > "$DIR/bin/stand-in-transcript" <<'PERL'
#!/usr/bin/perl
# stand-in-transcript <file> <working folder> <your message> <answer> [limit]
# An empty message or answer writes no entry for it. With 'limit' the answer is the error entry Claude Code writes at a usage limit.
use strict; use warnings;
use Encode qw(decode); use JSON::PP; use POSIX qw(strftime);
my ($file, @texts) = @ARGV;
my ($cwd, $you, $answer) = map { decode('UTF-8', $_) } @texts;
my $json = JSON::PP->new->utf8->canonical;
my $at = strftime('%Y-%m-%dT%H:%M:%SZ', gmtime);
open my $out, '>>', $file or die "$file: $!\n";
my @limit = ($texts[3] // '') eq 'limit' ? (error => 'rate_limit', isApiErrorMessage => JSON::PP::true) : ();
for (['user', $you, $you], ['assistant', $answer, [{ type => 'text', text => $answer }], @limit]) {
  my ($role, $text, $content, %more) = @$_;
  next if $text eq '';
  print $out $json->encode({ type => $role, timestamp => $at, cwd => $cwd, message => { role => $role, content => $content }, %more }), "\n";
}
close $out or die "$file: $!\n";
PERL
  # Runs the hook commands of a launch's settings file for one event, with the payload Claude Code gives them on stdin.
  cat > "$DIR/bin/stand-in-hook" <<'PERL'
#!/usr/bin/perl
# stand-in-hook <settings file> <event> <session id> <working folder> <transcript> <your line> [resume]
# A group whose matcher is 'resume' runs only with the last argument, as Claude Code runs it only for a resumed session.
use strict; use warnings;
use Encode qw(decode); use JSON::PP;
my ($settings, $event, @texts) = @ARGV;
my $resumed = ($texts[4] // '') eq 'resume';
my ($id, $cwd, $transcript, $line) = map { decode('UTF-8', $_) } @texts;
open my $in, '<', $settings or die "$settings: $!\n";
my $config = JSON::PP->new->utf8->decode(do { local $/; <$in> });
my %payload = (session_id => $id, hook_event_name => $event, cwd => $cwd, transcript_path => $transcript);
$payload{prompt} = $line if $event eq 'UserPromptSubmit';
$payload{error} = 'rate_limit' if $event eq 'StopFailure';
# Without spaces: Sindri's StopFailure hook looks for the bare field.
my $payload = JSON::PP->new->utf8->canonical->encode(\%payload);
for my $group (@{ $config->{hooks}{$event} || [] }) {
  next if ($group->{matcher} // '') eq 'resume' && !$resumed;
  for my $hook (@{ $group->{hooks} || [] }) {
    open my $run, '|-', '/bin/sh', '-c', "exec >/dev/null 2>&1\n$hook->{command}" or die "sh: $!\n";
    print $run $payload;
    close $run;
  }
}
PERL
  local home state
  home="$(quoted <<< "$DIR/user")" state="$(quoted <<< "$DIR/state/fleet")"
  for p in $STANDINS; do
    cat > "$DIR/bin/$p" <<STUB
#!/bin/bash
# A stand-in: it calls no model. It repeats what is typed to it; claude also writes it into a transcript.
case "\${1:-}" in --version | -v) echo "0.0.0 (stand-in)"; exit 0 ;; esac
# In a terminal it takes the agent's process name and reports through the toolkit's hook, so the phone's Wall lists it.
if [ -t 0 ]; then
  [ "\${AW_STAND_IN:-}" = 1 ] || AW_STAND_IN=1 exec -a $p /bin/bash "\$0" "\$@"
  # The test folder by name, never the caller's HOME: started by hand, it writes nothing into that person's files.
  home=${home# }
  id="stand-in-\$\$" transcript="\$home/stand-in-\$\$.jsonl" settings="" line="" resumed=""
  if [ $p = claude ]; then
    # The Mate names its conversation. Sindri finds the transcript by that name under .claude/projects.
    flag=""
    for arg in "\$@"; do
      case "\$flag" in --session-id | --resume) case "\$arg" in "" | *[!A-Za-z0-9-]*) ;; *) id="\$arg" ;; esac ;; esac
      [ "\$flag" != --settings ] || settings="\$arg"
      [ "\$arg" != --resume ] || resumed=resume
      flag="\$arg"
    done
    mkdir -p "\$home/.claude/projects/stand-in"
    transcript="\$home/.claude/projects/stand-in/\$id.jsonl"
  fi
  : >> "\$transcript"
  # The turn hooks of a launch, only from a settings file inside the test folder.
  case "\$settings" in */../*) settings="" ;; $(quoted <<< "$DIR" | sed 's/^ //')/*) ;; *) settings="" ;; esac
  launch() {
    [ -z "\$settings" ] || [ ! -f "\$settings" ] ||
      HOME="\$home" AW_SINDRI_HOME=$(quoted <<< "$DIR/s" | sed 's/^ //') $(quoted <<< "$DIR/bin/stand-in-hook") "\$settings" "\$1" "\$id" "\$PWD" "\$transcript" "\$line" "\$resumed"
  }
  report() {
    printf '{"session_id":"%s","hook_event_name":"%s","cwd":"%s","transcript_path":"%s"}' "\$id" "\$1" "\$PWD" "\$transcript" |
      HOME="\$home" AW_FLEET_DIR=${state# } AW_HOOK_PROVIDER=$(hook_provider "$p") bash $(quoted <<< "$ROOT/config/hooks/fleet-state.sh") > /dev/null 2>&1
  }
  # It answers nothing on its own, so it stops at once and waits for a line. Without a stop, the Mate reads "Working..." for ever.
  report SessionStart; launch SessionStart; report UserPromptSubmit; report Stop; launch Stop
else
  report() { :; }
  launch() { :; }
fi
echo "stand-in $p: type a line"
# For claude in a terminal, read -e takes key by key: else macOS cuts a line at 1024 bytes. It needs the locale for more than ASCII.
edit=""
[ $p != claude ] || [ ! -t 0 ] || { edit=-e; export LC_ALL=en_US.UTF-8; }
while IFS= read -r \$edit line; do
  you="\$line" answer="I got your message. I am a stand-in, so I do nothing with it." busy=""
  # The two behaviors a tester picks, both off until the line that asks for one.
  case "\$line" in "busy "*) busy="\${line#busy }"
    case "\$busy" in *[!0-9]* | 0* | ?????*) busy="" ;; *) [ "\$busy" -le 3600 ] || busy="" ;; esac ;;
  esac
  [ -z "\$line" ] || { report UserPromptSubmit; launch UserPromptSubmit; }
  if [ -t 0 ] && [ -n "\$busy" ]; then
    # The message is in the transcript while the turn runs, as with a real agent.
    [ $p != claude ] || { $(quoted <<< "$DIR/bin/stand-in-transcript") "\$transcript" "\$PWD" "\$line" ""; you=""; }
    echo "stand-in $p is busy for \$busy seconds"
    sleep "\$busy"
  fi
  if [ $p = claude ] && [ -t 0 ] && [ "\$line" = limit ]; then
    $(quoted <<< "$DIR/bin/stand-in-transcript") "\$transcript" "\$PWD" "\$line" "You have hit your usage limit (a stand-in's)." limit
    # StopFailure runs in place of Stop, and the toolkit's state hook isn't called for it.
    launch StopFailure
  else
    [ $p != claude ] || [ ! -t 0 ] || [ -z "\$line" ] ||
      $(quoted <<< "$DIR/bin/stand-in-transcript") "\$transcript" "\$PWD" "\$you" "\$answer"
    [ -z "\$line" ] || { report Stop; launch Stop; }
  fi
  # A pane that only shows what is typed, for scripts/phone-key-times.sh. Ctrl+D ends it.
  [ "\$line" != cat ] || /bin/cat
  echo "stand-in $p got: \$line"
done
STUB
  done
  # A small script and not a link: nothing done to the folder can then reach the owner's program.
  for p in tmux jq; do
    f="$(command -v "$p")" || continue
    printf '#!/bin/sh\nexec%s "$@"\n' "$(quoted <<< "$f")" > "$DIR/bin/$p"
  done
  find "$DIR/bin" -type f -exec chmod 700 {} +
  script "$DIR/bin/sindri" "$(quoted <<< "$SINDRI") \"\$@\""
  # What sshd runs for every command of a connection. $SSH_ORIGINAL_COMMAND is what the client asked for.
  script "$DIR/ssh/command" 'SSH_CONNECTION="$SSH_CONNECTION" /bin/sh -c "$SSH_ORIGINAL_COMMAND"'
  [ -f "$DIR/ssh/host_key" ] || ssh-keygen -q -t ed25519 -N '' -C test-computer -f "$DIR/ssh/host_key" || return 1
  [ -f "$DIR/user/.ssh/authorized_keys" ] || : > "$DIR/user/.ssh/authorized_keys"
  cat > "$DIR/ssh/sshd_config" <<CONF
Port $SSH_PORT
ListenAddress 127.0.0.1
HostKey $DIR/ssh/host_key
PidFile none
AuthorizedKeysFile $DIR/user/.ssh/authorized_keys
AuthenticationMethods publickey
PasswordAuthentication no
KbdInteractiveAuthentication no
UsePAM no
StrictModes no
AllowTcpForwarding local
PermitOpen 127.0.0.1:$REMOTE_PORT
AllowStreamLocalForwarding no
AllowAgentForwarding no
X11Forwarding no
PermitTunnel no
PermitTTY no
PermitUserRC no
PermitUserEnvironment no
ForceCommand $DIR/ssh/command
LogLevel VERBOSE
CONF
  # Only the pinned Temporal program comes from the real state folder.
  for f in "${AW_STATE_DIR:-$HOME/.agentic-workflow}"/cache/bin/temporal-*; do
    [ ! -d "$f" ] || [ -e "$DIR/state/cache/bin/$(basename "$f")" ] || ln -s "$f" "$DIR/state/cache/bin/"
  done
  # The Wall shows the sessions of this home's tmux folder only.
  printf '{"schema":1,"sessions":{"scope":"own"}}\n' > "$DIR/state/launcher.json"
}

# wait_for <seconds> <command...>
wait_for() { local n=$(($1 * 5)); shift; while [ "$n" -gt 0 ]; do "$@" && return 0; sleep 0.2; n=$((n - 1)); done; return 1; }
answers() { (exec 3<> "/dev/tcp/127.0.0.1/$1") 2> /dev/null; }
listening() { grep -Eq '"listening": *true' <<< "$("$DIR/bin/sindri" remote status --json 2> /dev/null)"; }
# Starts a program in its own session, so that it outlives this shell, and records it.
background() { # <role> <log> <command...>
  local role="$1" log="$2"; shift 2
  /usr/bin/perl -e 'use POSIX "setsid"; setsid(); exec @ARGV or die "$!"' "$@" < /dev/null >> "$log" 2>&1 &
  record "$!" "$role"
}

# Fails the start: what it started is ended, the folder stays for its logs.
fail() { say "$*" >&2; end_all && : > "$DIR/pids"; say "logs are in $DIR/log; 'stop' removes the folder" >&2; exit 1; }

check_ssh() {
  local lsof sshd="$1" wide
  # Loopback only: ask the system what the server really listens on.
  lsof="$(command -v lsof || echo /usr/sbin/lsof)"
  if [ -x "$lsof" ]; then
    wide="$("$lsof" -nP -a -p "$sshd" -iTCP -sTCP:LISTEN 2> /dev/null | awk 'NR > 1 { print $9 }' | grep -vx "127.0.0.1:$SSH_PORT")"
    [ -z "$wide" ] || fail "the ssh server listens beyond loopback ($wide); stopped"
  fi
  # A real login with a key made for this check, taken out again after it.
  [ -f "$DIR/ssh/check_key" ] || ssh-keygen -q -t ed25519 -N '' -C check -f "$DIR/ssh/check_key" || fail "ssh-keygen failed"
  cp "$DIR/user/.ssh/authorized_keys" "$DIR/ssh/authorized_keys.kept"
  cat "$DIR/ssh/check_key.pub" >> "$DIR/user/.ssh/authorized_keys"
  "$SSH" -F /dev/null -p "$SSH_PORT" -i "$DIR/ssh/check_key" -o IdentitiesOnly=yes -o IdentityAgent=none -o BatchMode=yes \
    -o ConnectTimeout=10 -o GlobalKnownHostsFile=/dev/null -o UserKnownHostsFile="$DIR/ssh/known_hosts" -o StrictHostKeyChecking=accept-new \
    "$(id -un)@127.0.0.1" "sindri remote status --json" > "$DIR/log/ssh-check.log" 2>&1
  local rc=$?
  cp "$DIR/ssh/authorized_keys.kept" "$DIR/user/.ssh/authorized_keys"
  [ "$rc" = 0 ] && grep -Eq '"listening": *true' "$DIR/log/ssh-check.log" ||
    fail "macOS refused the ssh server's login or its command (see $DIR/log/sshd.log and ssh-check.log). Remote Login stays off."
}

# One terminal with a stand-in in it, so the Wall has something to read and type into.
stand_in_terminal() {
  command -v tmux > /dev/null || return 0
  local socket="$DIR/s/tmux/tmux-$(id -u)/stand-in"
  if [ "${#socket}" -gt 103 ]; then say "no stand-in terminal: the tmux socket path is over 103 characters"; return 0; fi
  # shellcheck disable=SC2046 # one assignment a line, and no line holds a space outside its quotes
  eval "/usr/bin/env -i$(environment | quoted) '$DIR/bin/tmux' -f /dev/null -L stand-in new-session -d -s stand-in -x 60 -y 30 -c '$DIR/user/work' '$DIR/bin/claude'" \
    >> "$DIR/log/tmux.log" 2>&1 || say "no stand-in terminal (see $DIR/log/tmux.log)"
}

start() {
  local p
  if running serve > /dev/null && running sshd > /dev/null; then say "already running"; status; return; fi
  [ -z "$(running serve || running sshd)" ] || { say "it runs only in part: run 'stop' first" >&2; return 1; }
  for p in "$PORT" "$REMOTE_PORT" "$SSH_PORT"; do
    case " $TAKEN " in *" $p "*) refuse "port $p belongs to the owner's or a team's Sindri" ;; esac
    ! answers "$p" || refuse "port $p is in use"
  done
  [ -x "$SINDRI" ] || refuse "no build at $SINDRI: run  heavy --light dotnet build src/Sindri/Aw.Sindri.Host  in $ROOT"
  # One start at a time. Until the lock is held only the folder and its mark are written, and the mark not through a link.
  local mark="$DIR/$MARK"
  [ ! -L "$mark" ] || rm -f "${mark:?}"
  mkdir -p "$DIR" && chmod 700 "$DIR" && echo "$DIR" > "$DIR/$MARK" && mkdir "$DIR/starting" 2> /dev/null || refuse "another start runs (or remove $DIR/starting)"
  trap 'rmdir "$DIR/starting" 2> /dev/null' EXIT
  drop_links
  prepare || { say "could not make $DIR" >&2; return 1; }
  : > "$DIR/pids"
  [ -f "$DIR/s/profile/profile.yaml" ] || "$DIR/bin/sindri" profile init > "$DIR/log/profile.log" 2>&1 || fail "profile init failed"
  # The test computer lets the Mac sleep as usual.
  "$DIR/bin/sindri" profile set remote.stayAwake false >> "$DIR/log/profile.log" 2>&1 || fail "profile set failed"
  background serve "$DIR/log/serve.log" "$DIR/bin/sindri" serve
  wait_for 90 listening || fail "the test Sindri's remote port never opened (see $DIR/log/serve.log)"
  p="$(sed -n 's/.*"temporal" *: *{[^}]*"pid" *: *\([0-9]*\).*/\1/p' "$DIR/s/control.json" 2> /dev/null)"
  [ -z "$p" ] || record "$p" temporal
  # shellcheck disable=SC2086 # the words of the env line
  background sshd "$DIR/log/sshd.log" /usr/bin/env -i HOME="$DIR/user" PATH=/usr/bin:/bin "$SSHD" -D -f "$DIR/ssh/sshd_config" -E "$DIR/log/sshd.log"
  sleep 1
  p="$(running sshd)" && wait_for 10 answers "$SSH_PORT" || fail "macOS refused the ssh server (see $DIR/log/sshd.log). Remote Login stays off."
  check_ssh "$p"
  stand_in_terminal
  say "started"
  status
}

status() {
  local rc=0 p
  for p in serve sshd; do
    if running "$p" > /dev/null; then say "$p runs (pid $(running "$p"))"; else say "$p does not run"; rc=1; fi
  done
  [ "$rc" = 0 ] || return 1
  listening || { say "the remote port is closed"; return 1; }
  cat <<INFO
In the phone app, add a computer:  host 127.0.0.1  port $SSH_PORT  user $(id -un)
Then add the app's key line to:    $DIR/user/.ssh/authorized_keys
Sindri commands on it:             $DIR/bin/sindri <command>   (port $PORT, remote port $REMOTE_PORT)
INFO
}

stop() {
  [ -f "$DIR/$MARK" ] || { say "nothing to stop"; return 0; }
  drop_links
  mkdir -p "$DIR/log"
  end_all || { say "the folder stays: $DIR" >&2; return 1; }
  local left
  left="$(naming "$DIR")"
  if [ -n "$left" ]; then
    say "not stopped: these still use the folder, and start did not record them:" >&2
    # shellcheck disable=SC2086 # one pid a word
    for p in $left; do ps -o pid=,command= -p "$p" | cut -c1-200 >&2; done
    say "end them yourself, then run 'stop' again. The folder stays: $DIR" >&2
    return 1
  fi
  remove_folder || { say "could not delete all of $DIR: fix what is named above, then run 'stop' again" >&2; return 1; }
  say "stopped, and removed $DIR"
}

case "${1:-}" in
  start | status | stop) [ $# = 1 ] || refuse "one argument: start, status or stop"; folder; "$1" ;;
  -h | --help) sed -n '2,/^set /p' "$0" | sed '$d; s/^# \{0,1\}//' ;;
  *) refuse "usage: scripts/ios-test-computer.sh start|status|stop" ;;
esac
