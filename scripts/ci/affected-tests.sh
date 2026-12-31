#!/usr/bin/env bash
# scripts/ci/affected-tests.sh — which test projects a change can reach. scripts/main-watch.sh,
# scripts/ci/test-branch.sh and scripts/verify-changed.sh source it. Portable (macOS Bash 3.2 and Linux).
# The caller sets TREE, a checkout at the newer commit.

# Fold `.` and `x/..` segments and convert `\` to `/`. Returns 1 for absolute paths or climbing above root.
affected_tests_norm_rel() { # raw relative path
  local raw="${1//\\//}" seg n
  case "$raw" in
    /*) return 1 ;;
  esac
  local segs=() out=()
  IFS=/ read -r -a segs <<< "$raw"
  for seg in "${segs[@]+"${segs[@]}"}"; do
    case "$seg" in
      ''|.) ;;
      ..)
        n=${#out[@]}
        [ "$n" -gt 0 ] || return 1
        unset "out[$((n - 1))]"
        out=("${out[@]+"${out[@]}"}") ;;
      *) out+=("$seg") ;;
    esac
  done
  local joined=""
  for seg in "${out[@]+"${out[@]}"}"; do
    joined="${joined:+$joined/}$seg"
  done
  printf '%s' "$joined"
}

# Match one MSBuild Include pattern (relative to project dir) against a newline-delimited changed-file list.
# Supports wildcard filename prefixes (e.g. `../A.Tests/Golden/item-*.json` matching `tests/A.Tests/Golden/item-1.json`).
affected_tests_include_matches() { # project dir, include value, newline-delimited changed files
  local pdir="$1" inc="$2" files_nl="$3" prefix has_wild=0 prefix_glob=0 norm
  prefix="${inc%%[*%]*}"
  if [ "$prefix" != "$inc" ]; then
    has_wild=1
    case "$prefix" in
      */|*\\) ;;
      *) prefix_glob=1 ;;
    esac
  fi
  norm="$(affected_tests_norm_rel "$pdir/$prefix")" || return 1
  [ -n "$norm" ] || return 1
  if [ "$has_wild" -eq 1 ] && [ "$prefix_glob" -eq 1 ]; then
    case $'\n'"$files_nl"$'\n' in
      *$'\n'"$norm"*) return 0 ;;
    esac
  else
    case $'\n'"$files_nl"$'\n' in
      *$'\n'"$norm"$'\n'* | *$'\n'"$norm"/*) return 0 ;;
    esac
  fi
  return 1
}

# The test projects that the changes between two commits can reach, one directory a line.
affected() { # base head
  local files
  # a move changes the project it left too
  files=$(git -C "$TREE" diff --no-renames --name-only "$1" "$2")
  affected_from_files <<< "$files"
}

# The test projects that a newline-delimited list of repo-relative changed files (stdin or file $1) can reach,
# one sorted directory per line. Uses a single-pass memoized Perl graph walk when perl is available, with a
# portable pure-bash fallback.
affected_from_files() { # [changed-files-path]
  local tree="${TREE%/}"
  local files=""
  if [ $# -ge 1 ] && [ -n "$1" ]; then
    [ -s "$1" ] || return 0
    files="$(cat "$1")"
  else
    files="$(cat)"
  fi
  [ -n "$files" ] || return 0

  if command -v perl >/dev/null 2>&1; then
    printf '%s\n' "$files" | perl -e '
      use strict;
      use warnings;
      my ($tree) = @ARGV;
      my @changed_files = grep { length($_) > 0 } map { s/\r?\n\z//r } <STDIN>;
      exit 0 unless @changed_files;

      sub norm_rel {
        my ($raw) = @_;
        $raw =~ s{\\}{/}g;
        return undef if $raw =~ m{^/};
        my @out;
        for my $seg (split m{/}, $raw) {
          next if $seg eq "" || $seg eq ".";
          if ($seg eq "..") {
            return undef unless @out;
            pop @out;
          } else {
            push @out, $seg;
          }
        }
        return join("/", @out);
      }

      sub dirname_rel {
        my ($p) = @_;
        return "." if $p !~ m{/};
        $p =~ s{/[^/]*$}{};
        return $p eq "" ? "." : $p;
      }

      sub dir_has_csproj {
        my ($d) = @_;
        my $full = ($d eq "." || $d eq "") ? $tree : "$tree/$d";
        opendir(my $dh, $full) or return 0;
        my $found = 0;
        while (my $e = readdir($dh)) {
          if ($e =~ /\.csproj$/ && -f "$full/$e") { $found = 1; last; }
        }
        closedir($dh);
        return $found;
      }

      my $all = 0;
      my %changed_dirs;
      for my $file (@changed_files) {
        if ($file =~ /^(?:Directory\.|global\.json$|nuget\.config$|\.editorconfig$|BannedSymbols|tests\/fixtures\/|tests\/.*\.props$|src\/.*\.props$|src\/Aw\.Analyzers\/)/ || $file =~ /\.slnx$/) {
          $all = 1;
          last;
        }
        if ($file =~ m{^(?:src|tests)/}) {
          my $d = dirname_rel($file);
          while ($d ne "." && !dir_has_csproj($d)) {
            $d = dirname_rel($d);
          }
          if ($d eq ".") {
            $all = 1;
            last;
          }
          $changed_dirs{$d} = 1;
        }
      }

      my $tests_root = "$tree/tests";
      opendir(my $tdh, $tests_root) or exit 0;
      my @test_dirs;
      while (my $e = readdir($tdh)) {
        next unless $e =~ /\.Tests$/;
        my $rel = "tests/$e";
        next unless -d "$tree/$rel" && dir_has_csproj($rel);
        push @test_dirs, $rel;
      }
      closedir($tdh);
      @test_dirs = sort @test_dirs;
      exit 0 unless @test_dirs;

      if ($all) {
        print "$_\n" for @test_dirs;
        exit 0;
      }

      my (%dir_refs, %dir_self_hit, %file_cache);
      sub slurp {
        my ($path) = @_;
        return $file_cache{$path} if exists $file_cache{$path};
        open(my $fh, "<", $path) or return ($file_cache{$path} = "");
        local $/;
        my $c = <$fh>;
        close($fh);
        $file_cache{$path} = defined($c) ? $c : "";
        return $file_cache{$path};
      }

      sub load_dir {
        my ($d) = @_;
        return if exists $dir_refs{$d};
        my $hit = $changed_dirs{$d} ? 1 : 0;
        my %ref_set;
        my $full = ($d eq "." || $d eq "") ? $tree : "$tree/$d";
        if (opendir(my $dh, $full)) {
          my @csprojs = sort grep { /\.csproj$/ && -f "$full/$_" } readdir($dh);
          closedir($dh);
          my @queue = map { "$full/$_" } @csprojs;
          my %seen_files;
          while (@queue) {
            my $pf = shift @queue;
            next if $seen_files{$pf}++;
            my $text = slurp($pf);
            next unless length($text);

            # Follow literal <Import Project="..."> imports.
            while ($text =~ /<Import Project="([^"\$]*)"/g) {
              my $imp = norm_rel("$d/$1");
              if (defined($imp) && length($imp) && -f "$tree/$imp") {
                push @queue, "$tree/$imp";
              }
            }

            # Collect <ProjectReference Include="..."> edges.
            while ($text =~ /<ProjectReference Include="([^"]*)"/g) {
              my $ref = norm_rel("$d/$1");
              if (defined($ref) && length($ref)) {
                my $rd = dirname_rel($ref);
                $ref_set{$rd} = 1 if length($rd) && $rd ne ".";
              }
            }

            # Check non-ProjectReference relative links (including prefix globs).
            if (!$hit) {
              for my $line (split(/\r?\n/, $text)) {
                next if index($line, "<ProjectReference") >= 0;
                while ($line =~ / Include="(\.\.[^"]*)"/g) {
                  my $inc = $1;
                  my $prefix = $inc;
                  my $has_wild = ($prefix =~ s/[*%].*$//) ? 1 : 0;
                  my $prefix_glob = ($has_wild && $prefix !~ m{[\\/]$}) ? 1 : 0;
                  my $norm = norm_rel("$d/$prefix");
                  next unless defined($norm) && length($norm);
                  for my $cf (@changed_files) {
                    if ($prefix_glob) {
                      if (index($cf, $norm) == 0) { $hit = 1; last; }
                    } else {
                      if ($cf eq $norm || index($cf, "$norm/") == 0) { $hit = 1; last; }
                    }
                  }
                  last if $hit;
                }
                last if $hit;
              }
            }
          }
        }
        $dir_self_hit{$d} = $hit;
        $dir_refs{$d} = [sort keys %ref_set];
      }

      for my $t (@test_dirs) {
        my @q = ($t);
        my %seen;
        my $reached = 0;
        while (@q) {
          my $d = shift @q;
          next if $seen{$d}++;
          load_dir($d);
          if ($dir_self_hit{$d}) { $reached = 1; last; }
          for my $rd (@{$dir_refs{$d}}) {
            push @q, $rd unless $seen{$rd};
          }
        }
        print "$t\n" if $reached;
      }
    ' "$tree"
    return $?
  fi

  # Portable pure-bash fallback when perl is unavailable.
  local file all="" changed=" " d t
  while IFS= read -r file; do
    [ -n "$file" ] || continue
    case "$file" in
      # every project gets the analyzers without naming them
      Directory.* | global.json | nuget.config | .editorconfig | BannedSymbols* | *.slnx | tests/fixtures/* | tests/*.props | src/*.props | src/Aw.Analyzers/*) all=1 ;;
      src/* | tests/*)
        d=$(dirname "$file")
        while [ "$d" != . ] && ! compgen -G "$tree/$d/*.csproj" > /dev/null; do d=$(dirname "$d"); done
        if [ "$d" = . ]; then all=1; else changed="$changed$d "; fi ;;
    esac
  done <<< "$files"
  for t in "$tree"/tests/*.Tests; do
    [ -d "$t" ] || continue
    compgen -G "$t/*.csproj" > /dev/null || continue
    t=${t#"$tree"/}
    if [ -n "$all" ] || reaches "$t" "$changed" "$files"; then echo "$t"; fi
  done | LC_ALL=C sort -u
}

# The project file and the files it imports by a path.
project_files() { # project dir
  local tree="${TREE%/}" proj imp norm_imp
  for proj in "$tree/$1"/*.csproj; do
    [ -f "$proj" ] || continue
    echo "$proj"
    while IFS= read -r imp; do
      [ -n "$imp" ] || continue
      norm_imp="$(affected_tests_norm_rel "$1/$imp")" || continue
      [ -f "$tree/$norm_imp" ] && echo "$tree/$norm_imp"
    done < <(sed -n 's/.*<Import Project="\([^"$]*\)".*/\1/p' "$proj")
  done
}

# Whether a changed file is one that a project takes from outside its folder: a linked source, golden or config file.
links_changed() { # project dir, project file, changed files
  local inc
  while IFS= read -r inc; do
    [ -n "$inc" ] || continue
    if affected_tests_include_matches "$1" "$inc" "$3"; then return 0; fi
  done < <(grep -v '<ProjectReference' "$2" | sed -n 's/.* Include="\(\.\.[^"]*\)".*/\1/p')
  return 1
}

reaches() { # project dir, " changed dirs ", changed files: it, one it references or a file one of them links, changed
  local queue=("$1") seen=" " d proj ref norm_ref ref_dir
  while [ ${#queue[@]} -gt 0 ]; do
    d=${queue[0]}
    if [ ${#queue[@]} -gt 1 ]; then queue=("${queue[@]:1}"); else queue=(); fi
    case "$seen" in *" $d "*) continue ;; esac
    seen="$seen$d "
    case "$2" in *" $d "*) return 0 ;; esac
    while IFS= read -r proj; do
      [ -f "$proj" ] || continue
      ! links_changed "$d" "$proj" "$3" || return 0
      while IFS= read -r ref; do
        [ -n "$ref" ] || continue
        norm_ref="$(affected_tests_norm_rel "$d/$ref")" || continue
        ref_dir="$(dirname "$norm_ref")"
        [ -n "$ref_dir" ] && [ "$ref_dir" != "." ] && queue+=("$ref_dir")
      done < <(sed -n 's/.*<ProjectReference Include="\([^"]*\)".*/\1/p' "$proj")
    done < <(project_files "$d")
  done
  return 1
}
