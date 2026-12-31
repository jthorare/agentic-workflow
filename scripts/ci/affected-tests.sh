#!/usr/bin/env bash
# scripts/ci/affected-tests.sh — which test projects a change can reach. scripts/main-watch.sh,
# scripts/ci/test-branch.sh and scripts/verify-changed.sh source it. Portable (macOS Bash 3.2 and Linux; needs perl).
# The caller sets TREE, a checkout at the newer commit.

# The test projects that the changes between two commits can reach, one directory a line.
affected() { # base head
  local files
  # a move changes the project it left too
  files=$(git -C "$TREE" diff --no-renames --name-only "$1" "$2") || return 1
  affected_from_files <<< "$files"
}

# The test projects that a newline-delimited list of repo-relative changed files (stdin or file $1) can reach,
# one sorted directory per line. Single-pass memoized Perl graph walk.
affected_from_files() { # [changed-files-path]
  local tree="${TREE%/}"
  local files=""
  if [ $# -ge 1 ] && [ -n "$1" ]; then
    [ -f "$1" ] && [ -r "$1" ] || { echo "affected-tests: cannot read changed-files list: $1" >&2; return 1; }
    [ -s "$1" ] || return 0
    files="$(cat "$1")" || return 1
  else
    files="$(cat)" || return 1
  fi
  [ -n "$files" ] || return 0

  command -v perl >/dev/null 2>&1 || { echo "affected-tests: perl is required" >&2; return 1; }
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
        my @queue = map { ["$full/$_", $d] } @csprojs;
        my %seen_files;
        while (@queue) {
          my ($pf, $pf_dir) = @{ shift @queue };
          next if $seen_files{$pf}++;
          my $text = slurp($pf);
          next unless length($text);

          # Follow literal <Import Project="..."> imports relative to the importing file directory.
          while ($text =~ /<Import Project="([^"\$]*)"/g) {
            my $imp = norm_rel("$pf_dir/$1");
            if (defined($imp) && length($imp) && -f "$tree/$imp") {
              push @queue, ["$tree/$imp", dirname_rel($imp)];
            }
          }

          # Collect <ProjectReference Include="..."> edges relative to the project directory.
          while ($text =~ /<ProjectReference Include="([^"]*)"/g) {
            my $ref = norm_rel("$d/$1");
            if (defined($ref) && length($ref)) {
              my $rd = dirname_rel($ref);
              $ref_set{$rd} = 1 if length($rd) && $rd ne ".";
            }
          }

          # Check non-ProjectReference relative links (including prefix globs) relative to the project directory.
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
}
