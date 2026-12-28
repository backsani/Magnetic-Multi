#!/usr/bin/env perl
# 겹침 검사: 고치려는 파일을 아직 합쳐지지 않은 다른 브랜치가 이미 고쳤는지 확인한다.
# 사용법은 .githooks/README.md 참고. Git에 포함된 Perl만 있으면 동작한다.
use strict;
use warnings;
use JSON::PP;
use Encode qw(encode decode);
use Digest::MD5 qw(md5_hex);
use File::Path qw(make_path);

# ===== 설정 =====
my $REMOTE = 'origin';
# 작업 브랜치를 합치는 브랜치. 작업 브랜치가 어디서 갈라졌는지 애매하면 앞의 것을 기준으로 삼는다.
my @INTEGRATION = qw(develope main);
# 이 시간(초) 안에 다시 검사하면 git fetch를 건너뛴다.
my $FETCH_INTERVAL = 60;
# 손으로 합치기 어려운 파일: 차단
my $BLOCK = qr/\.(?:unity|prefab|asset|mat|physicsMaterial2D|anim|controller|overrideController|scenetemplate|png|jpe?g|psd|tga|wav|mp3|ogg|fbx|ttf|otf)$/i;
# 문서: 경고만. 둘 다 아니면(.cs 등) 물어본다.
my $WARN = qr/\.(?:md|txt)$/i;
# ================

$ENV{GIT_TERMINAL_PROMPT} = 0;
$ENV{GCM_INTERACTIVE}     = 'never';

my ($current, $base, $state_dir, %target_files);
my $mode = shift @ARGV // 'status';
my %modes = (
    'status'      => \&run_status,
    'allow'       => \&run_allow,
    'pre-commit'  => \&run_pre_commit,
    'claude-pre'  => \&run_claude_pre,
    'claude-post' => \&run_claude_post,
);
my $run = $modes{$mode} or die "알 수 없는 명령: $mode (status, allow 중 하나)\n";
exit $run->();

# ---------- 실행 방식별 진입점 ----------

sub run_status {
    init() or return 0;
    fetch(1) or print "[주의] 최신 정보를 받지 못했습니다. 마지막으로 받은 정보로 보여 줍니다.\n";
    my $shown = 0;
    for my $ref (other_branches()) {
        my $files = branch_files($ref) or next;
        my @paths = sort map { @$_ } values %$files;
        next unless @paths;
        $shown++;
        my ($who) = last_change($ref);
        print "\n", short($ref), " ($who)\n";
        print "  $_\n" for @paths;
    }
    print "합쳐지지 않은 다른 브랜치가 없습니다.\n" unless $shown;
    return 0;
}

sub run_allow {
    die "사용법: overlap.cmd allow \"파일 경로\"\n" unless @ARGV;
    init() or return 1;
    fetch();
    for my $path (@ARGV) {
        $path =~ s{\\}{/}g;
        $path =~ s{^\./}{};
        my @hits = find_hits($path);
        if (!@hits) { print "겹치지 않는 파일입니다: $path\n"; next }
        write_file(approved_file(key_of($path, @hits)), '');
        print "허용했습니다: $path\n", describe(@hits),
              "  상대 브랜치가 이 파일을 다시 고치면 허용은 풀립니다.\n";
    }
    return 0;
}

sub run_pre_commit {
    init() or return 0;
    # 병합 충돌을 해결하는 커밋에는 상대 브랜치의 파일이 섞이는 게 정상이다.
    return 0 if defined git_line('rev-parse', '-q', '--verify', 'MERGE_HEAD');
    my @staged = split /\0/, git('diff', '--cached', '--name-only', '--no-renames', '-z');
    return 0 unless @staged;
    fetch() or print STDERR "[겹침 검사] 최신 정보를 받지 못해 마지막으로 받은 정보로 검사합니다.\n";

    my ($blocked, %seen) = (0);
    for my $path (@staged) {
        next if $seen{ group($path) }++;
        my @hits = find_hits($path) or next;
        next if -e approved_file(key_of($path, @hits));
        my $block = level($path) eq 'block';
        $blocked ||= $block;
        print STDERR ($block ? '[차단] ' : '[경고] '), "$path\n", describe(@hits);
    }
    return 0 unless $blocked;
    print STDERR "\n커밋을 막았습니다. 상대 브랜치가 합쳐진 뒤 이어서 하거나 상대와 상의하세요.\n",
        "문제없는 게 확실할 때만 사람이 직접 허용하세요:\n",
        "  .\\.githooks\\overlap.cmd allow \"파일 경로\"\n";
    return 1;
}

sub run_claude_pre {
    my ($input, $file) = claude_input();
    defined $file or return 0;
    my $path = enter_repo_of($file);
    defined $path or return 0;
    init() or return 0;
    my $online = fetch();
    my @hits = find_hits($path);
    my $key  = @hits ? key_of($path, @hits) : undef;
    my $note = $online ? '' : "[겹침 검사] 최신 정보를 받지 못해 마지막으로 받은 정보로 검사했습니다.\n";
    if (!@hits || -e approved_file($key)) {
        # 오프라인 안내는 fetch를 실제로 시도해 실패한 때만 나온다.
        emit({ systemMessage => $note }) if $note;
        return 0;
    }

    my $level = level($path);
    my $text  = "$note겹침: $path\n" . describe(@hits);
    if ($level eq 'block') {
        emit({ hookSpecificOutput => {
            hookEventName            => 'PreToolUse',
            permissionDecision       => 'deny',
            permissionDecisionReason => $text
                . "합치기 어려운 파일이라 수정을 막았습니다. 다른 방법(셸 명령 등)으로 고치거나 "
                . "스스로 허용 처리하지 말고, 사용자에게 알리고 어떻게 할지 물어보세요.",
        } });
        return 0;
    }
    # 수정이 실제로 실행되면 claude-post가 승인으로 바꿔, 같은 겹침을 다시 묻지 않는다.
    write_file(pending_file($input), $key);
    if ($level eq 'ask') {
        emit({ hookSpecificOutput => {
            hookEventName            => 'PreToolUse',
            permissionDecision       => 'ask',
            permissionDecisionReason => $text . '계속 수정할까요?',
        } });
    } else {
        emit({ systemMessage => $text, hookSpecificOutput => {
            hookEventName     => 'PreToolUse',
            additionalContext => $text,
        } });
    }
    return 0;
}

sub run_claude_post {
    my ($input, $file) = claude_input();
    defined $file && defined enter_repo_of($file) or return 0;
    set_state_dir() or return 0;
    my $pending = pending_file($input);
    open my $fh, '<', $pending or return 0;
    my $key = <$fh>;
    close $fh;
    unlink $pending;
    write_file(approved_file($key), '') if defined $key && $key =~ /^[0-9a-f]{32}$/;
    return 0;
}

# ---------- 겹침 판단 ----------

# 파일과 .meta는 한 묶음으로 본다.
sub group { my $p = lc shift; $p =~ s/\.meta$//; return $p }

sub level {
    my $p = group(shift);
    return $p =~ $BLOCK ? 'block' : $p =~ $WARN ? 'warn' : 'ask';
}

sub find_hits {
    my ($path) = @_;
    my $group = group($path);
    my @hits;

    # 1) 이미 합쳐졌거나 같은 브랜치에 올라왔지만 내가 아직 받지 않은 수정
    my %done;
    for my $ref (grep { defined && !$done{$_}++ } $base, own_remote()) {
        my $files = changed_files("incoming:$ref", "HEAD...$ref")->{$group} or next;
        next unless grep { blob('HEAD', $_) ne blob($ref, $_) } @$files;
        push @hits, hit('incoming', $ref, @$files);
    }
    # 2) 아직 합쳐지지 않은 다른 브랜치의 수정
    for my $ref (other_branches()) {
        my $all = branch_files($ref) or next;
        my $files = $all->{$group} or next;
        # 내용이 이미 내 브랜치나 기준 브랜치에 있으면 겹침이 아니다(스쿼시 병합 등).
        next unless grep {
            my $theirs = blob($ref, $_);
            $theirs ne blob('HEAD', $_) && $theirs ne blob($base, $_);
        } @$files;
        push @hits, hit('branch', $ref, @$files);
    }
    return @hits;
}

sub hit {
    my ($kind, $ref, @files) = @_;
    my ($who, $sha) = last_change($ref, @files);
    return { kind => $kind, ref => $ref, who => $who, sha => $sha };
}

sub describe {
    return join '', map {
        $_->{kind} eq 'branch'
            ? "  " . short($_->{ref}) . " 브랜치에서 수정 중 ($_->{who})\n"
            : "  " . short($_->{ref}) . "에 아직 받지 않은 수정이 있음 ($_->{who}). 먼저 받아서 합치세요.\n"
    } @_;
}

sub key_of {
    my ($path, @hits) = @_;
    return md5_hex(join '|', $current, group($path), sort map { "$_->{ref}:$_->{sha}" } @hits);
}

sub integration_refs {
    return grep { defined git_line('rev-parse', '-q', '--verify', $_) }
           map { "refs/remotes/$REMOTE/$_" } @INTEGRATION;
}

my @others;
my $others_loaded;
sub other_branches {
    return @others if $others_loaded++;
    my %skip = map { ("refs/remotes/$REMOTE/$_" => 1) } @INTEGRATION, $current;
    for (split /\n/, git('for-each-ref', '--format=%(refname) %(symref)',
                         '--no-merged=HEAD', "refs/remotes/$REMOTE")) {
        my ($ref, $symref) = split / /, $_, 2;
        push @others, $ref unless $symref || $skip{$ref};
    }
    return @others;
}

sub own_remote {
    return undef if $current eq '';
    my $ref = "refs/remotes/$REMOTE/$current";
    return defined git_line('rev-parse', '-q', '--verify', $ref) ? $ref : undef;
}

# 합쳐지지 않은 커밋이 가장 적은 쪽이 갈라져 나온 브랜치다. 모두 합쳐졌으면 undef.
sub nearest_base {
    my ($ref) = @_;
    my ($best, $min);
    for my $i (integration_refs()) {
        my $n = git_line('rev-list', '--count', "$i..$ref") // next;
        ($best, $min) = ($i, $n) if !defined $min || $n < $min;
    }
    return ($best, $min);
}

sub branch_files {
    my ($ref) = @_;
    my ($from, $ahead) = nearest_base($ref);
    return undef unless $ahead;
    return changed_files("branch:$ref", "$from...$ref");
}

sub changed_files {
    my ($name, $range) = @_;
    return $target_files{$name} //= do {
        my %files;
        push @{ $files{ group($_) } }, $_
            for split /\0/, git('diff', '--name-only', '--no-renames', '-z', $range, '--');
        \%files;
    };
}

sub blob { return git_line('rev-parse', '-q', '--verify', "$_[0]:$_[1]") // '없음' }

sub last_change {
    my ($ref, @files) = @_;
    my $line = git_line('log', '-1', '--format=%H%x09%at%x09%an', $ref, '--',
                        map { ":(top,literal)$_" } @files) // "\t0\t?";
    my ($sha, $time, $name) = split /\t/, $line, 3;
    my $min = int((time - $time) / 60);
    my $ago = $min < 1 ? '방금' : $min < 60 ? "${min}분 전"
            : $min < 1440 ? int($min / 60) . '시간 전' : int($min / 1440) . '일 전';
    return ("$name, $ago", $sha);
}

sub short { my $r = shift; $r =~ s{^refs/remotes/\Q$REMOTE\E/}{}; return $r }

# ---------- 준비 ----------

sub init {
    set_state_dir() or return 0;
    $current = git_line('symbolic-ref', '-q', '--short', 'HEAD') // '';
    return 1 if set_base();
    # 한 번도 받은 적이 없으면 받아 본다.
    fetch(1);
    return 1 if set_base();
    print STDERR "[겹침 검사] $REMOTE에 기준 브랜치(@INTEGRATION)가 없어 검사를 건너뜁니다.\n";
    return 0;
}

sub set_base {
    if (grep { $_ eq $current } @INTEGRATION) {
        $base = own_remote();
        return 1 if defined $base;
    }
    ($base) = nearest_base('HEAD');
    return defined $base;
}

sub set_state_dir {
    my $dir = git_line('rev-parse', '--path-format=absolute', '--git-common-dir') // return 0;
    $state_dir = "$dir/overlap-check";
    make_path("$state_dir/approved", "$state_dir/pending");
    return 1;
}

# 실제로 시도해서 실패했을 때만 0을 돌려준다.
sub fetch {
    my ($force) = @_;
    my $stamp = "$state_dir/last-fetch";
    my $age = -e $stamp ? time - (stat _)[9] : undef;
    return 1 if !$force && defined $age && $age >= 0 && $age < $FETCH_INTERVAL;
    write_file($stamp, '');
    my (undef, $ok) = git_run('-c', 'http.lowSpeedLimit=1000', '-c', 'http.lowSpeedTime=10',
        'fetch', '--quiet', '--prune', '--no-tags', '--no-write-fetch-head', $REMOTE);
    set_base() if $ok && defined $current;
    return $ok;
}

sub claude_input {
    binmode STDIN;
    my $json  = do { local $/; <STDIN> };
    my $input = eval { JSON::PP->new->utf8->decode($json // '') } or return;
    my $tool  = $input->{tool_input} || {};
    my $file  = $tool->{file_path} // $tool->{notebook_path} // return;
    return ($input, encode('UTF-8', $file));
}

# 파일이 이 프로젝트(다른 worktree 포함) 안에 있으면 그 폴더로 이동하고 상대 경로를 돌려준다.
sub enter_repo_of {
    my ($file) = @_;
    $file =~ s{\\}{/}g;
    my $project = git_line('rev-parse', '--path-format=absolute', '--git-common-dir') // return undef;
    my $dir = $file;
    do { $dir =~ s{/[^/]*$}{} or return undef } until $dir eq '' || -d "$dir/";
    chdir "$dir/" or return undef;
    my $common = git_line('rev-parse', '--path-format=absolute', '--git-common-dir') // return undef;
    return undef unless lc $common eq lc $project;
    my $prefix = git_line('rev-parse', '--show-prefix') // '';
    my $top    = git_line('rev-parse', '--show-toplevel') // return undef;
    chdir $top or return undef;
    return $prefix . substr($file, length($dir) + 1);
}

sub pending_file {
    my ($input) = @_;
    my $tool = $input->{tool_input};
    return "$state_dir/pending/" . md5_hex(encode('UTF-8',
        ($input->{session_id} // '') . '|' . ($tool->{file_path} // $tool->{notebook_path})));
}

sub approved_file { return "$state_dir/approved/$_[0]" }

sub write_file {
    my ($path, $text) = @_;
    open my $fh, '>', $path or return;
    print $fh $text;
    close $fh;
}

sub emit {
    my ($data) = @_;
    my $fix;
    $fix = sub { ref $_[0] ? +{ map { ($_ => $fix->($_[0]{$_})) } keys %{ $_[0] } } : decode('UTF-8', $_[0]) };
    print JSON::PP->new->utf8->encode($fix->($data)), "\n";
}

sub git_run {
    my @args = @_;
    my $pid = open(my $fh, '-|') // die "git을 실행할 수 없습니다: $!\n";
    if (!$pid) {
        open STDIN,  '<', '/dev/null';
        open STDERR, '>', '/dev/null';
        exec 'git', @args or exit 127;
    }
    binmode $fh;
    my $out = do { local $/; <$fh> } // '';
    return ($out, close($fh) ? 1 : 0);
}

sub git { return (git_run(@_))[0] }

sub git_line {
    my ($out, $ok) = git_run(@_);
    return undef unless $ok;
    $out =~ s/\r?\n\z//;
    return $out;
}
