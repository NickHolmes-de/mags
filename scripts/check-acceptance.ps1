<#
.SYNOPSIS
Reports which of docs/acceptance.md's checks the app's log evidences, by the step's number, with no line of the log.

.DESCRIPTION
Serves docs/acceptance.md, the frozen list of Phase 2's in-game checks. Reads the app's log,
%LOCALAPPDATA%\Mags\mags.1.log and then mags.log, or -Path, as one log in that order, and
for each check the log can confirm prints its step's number, whether it is evidenced, and when not, the first line of
the app's that was looked for and not found. A check is evidenced when each of its sequences is found: the lines of a
sequence in that order, with others between them. A check that names a Last pattern is read only in the last line
that matches it, as the counts of the last run of the game. The output holds no line of the log, no time and nothing of the PC,
so that it can be pasted into a session with Claude, which may not read the app's folder (DEV-8). Changes nothing.

.EXAMPLE
pwsh scripts/check-acceptance.ps1
Reports the checks evidenced by the app's log and the previous run's.

.EXAMPLE
pwsh scripts/check-acceptance.ps1 -Path made-up.log
Reports the checks evidenced by one made-up log.

.NOTES
Exits 0 when every check is evidenced, 1 when one is not, and 2 when no log can be read.
#>
param(
    # The logs to read, as one log in the order given. By default the app's previous log and its current one.
    [string[]] $Path
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $Path) {
    $folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Mags'
    $Path = @('mags.1.log', 'mags.log') | ForEach-Object { Join-Path $folder $_ }
}

$found = @($Path | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
if ($found.Count -eq 0) {
    Write-Host 'check-acceptance FAILED: no log to read' -ForegroundColor Red
    exit 2
}

$lines = [Collections.Generic.List[string]]::new()
foreach ($file in $found) {
    $lines.AddRange([string[]] [IO.File]::ReadAllLines($file))
}

# Each check: its step in docs/acceptance.md, its title there, and its sequences of the app's log lines, as regular
# expressions. The lines are the code's (docs/voice.md "The App's Log"); a change to one changes its pattern here.
$recognised = 'Recognised \d+ ms after the release, matched (\d+) ms after: parts'
$checks = @(
    @{ Step = 11; Title = 'The model loads'; Sequences = @(, @('The speech model loaded in \d+ ms', 'Voice is ready')) }
    @{ Step = 12; Title = 'Two presses'; Sequences = @(
            @('A private press, with the mute key sent', 'A clip of \d+ ms, its first sample \d+ ms after the press'),
            @('A shared press', 'A clip of \d+ ms, its first sample \d+ ms after the press'))
    }
    @{ Step = 14; Title = 'Fixed phrases'; Sequences = @(, @('parts [2-9], commands \w+(, \w+)+')) }
    @{ Step = 15; Title = 'The release to the command'; Sequences = @(, @($recognised)); Median = $true }
    @{ Step = 16; Title = 'Nothing said, and a near miss'; Sequences = @(@('no speech, dropped'), @('matched nothing, handed on')) }
    @{ Step = 17; Title = 'A command acts'; Sequences = @(, @('The command \w+ was sent')) }
    @{ Step = 18; Title = 'Not focused'; Sequences = @(, @('was not sent: the game lacked the focus', 'The line no_focus was shown')) }
    @{ Step = 19; Title = 'Eject'; Sequences = @(
            @('A confirmation of eject was asked', 'The confirmation of eject was given', 'The command eject was sent'),
            @('The confirmation of eject timed out', 'The line cancelled was shown'),
            @('The confirmation of eject was cancelled'))
    }
    @{ Step = 20; Title = "The confirmation's time from the question's end"; Sequences = @(, @('A confirmation of eject was asked', 'The line confirm_eject was shown', 'The confirmation of eject timed out', 'The line cancelled was shown')) }
    @{ Step = 21; Title = 'Four at once'; Sequences = @(, @('Only the first 3 of [4-9] commands are carried out', 'The line only_first_three was shown')) }
    @{ Step = 22; Title = 'A press stops speech'; Sequences = @(, @('What was shown was stopped by a press')) }
    @{ Step = 23; Title = "The LLM's command"; Sequences = @(, @('The LLM chose the actions deploy_landing_gear', 'The command deploy_landing_gear was sent')) }
    @{ Step = 24; Title = "The LLM's destructive command"; Sequences = @(, @('The LLM chose the actions eject', 'A confirmation of eject was asked')) }
    @{ Step = 25; Title = 'A question and a command'; Sequences = @(, @('The action \w*lights\w* was not carried out, since the exchange called a query', 'The line command_on_its_own was shown')) }
    @{ Step = 26; Title = 'Will I make it'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 28; Title = 'Fuel for the trip'; Sequences = @(, @('The line hydrogen_(not_enough|tight) was shown')) }
    @{ Step = 30; Title = 'Hydrogen at this burn'; Sequences = @(, @('The line hydrogen_ten_minutes was shown')) }
    @{ Step = 32; Title = 'Mute callouts'; Sequences = @(
            @('The callouts were muted', 'The line callouts_muted was shown'),
            @("The callouts' mute ended", 'The line callouts_on was shown'))
    }
    @{ Step = 33; Title = "The run's debrief"; Sequences = @(, @("A run's debrief was given in the", 'Showed [12] sentences of Debrief text')) }
    @{ Step = 34; Title = 'A callout in a debrief'; Sequences = @(, @('debrief was given in the', 'The line (hydrogen|quantum)_\w+ was shown', 'Showed \d+ sentences of Debrief text')) }
    @{ Step = 35; Title = "The session's debrief"; Sequences = @(, @("A session's debrief was given in the", 'Showed [1-4] sentences of Debrief text')) }
    @{ Step = 36; Title = 'The mute key bound'; Sequences = @(, @('A private press opened no microphone, since the mute key is bound in the game')) }
    @{ Step = 37; Title = "The callouts' item"; Sequences = @(, @('The callouts were switched off', 'Mags \S+ started', 'The callouts are off')) }
    @{ Step = 40; Title = 'Where a place is'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 41; Title = 'The nearest repair'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 42; Title = 'How long at this burn'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 43; Title = 'Where am I'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 44; Title = 'How am I doing'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 45; Title = "How's my ship"; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in', 'The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 46; Title = 'A racing heart noted'; Sequences = @(, @('An exchange started', 'The first request carries a state note', 'The exchange ended: answered in')) }
    @{ Step = 48; Title = 'A respawn'; Sequences = @(, @('Game\.log shows a death', 'Game\.log shows a respawn, so the ship''s signals are unknown')) }
    @{ Step = 50; Title = 'No game'; Sequences = @(, @("No command was carried out, since the game isn't running", 'The line no_game was shown')) }
    @{ Step = 52; Title = 'This month'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in [1-3] sentences')) }
    @{ Step = 53; Title = 'The last run'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in [1-3] sentences')) }
    @{ Step = 54; Title = 'What the log keeps'; Sequences = @(, @('An exchange started', 'A request to \S+ took \d+ ms, \d+ tokens in, \d+ read from the cache and \d+ written to it, \d+ out', 'The tool \w+ was called')) }
    @{ Step = 55; Title = 'Debriefs asked for'; Sequences = @(@("A run's debrief was given in the"), @("A session's debrief was given in the")) }
    @{ Step = 56; Title = 'Offline'; Sequences = @(
            @('The exchange ended: (timed out|a request failed)', 'The line no_answer was shown'),
            @("debrief was given in the fallback's words"))
    }
    @{ Step = 57; Title = 'No key'; Sequences = @(
            @('Answers are off, since no Anthropic key is set'),
            @('No exchange was started, since no Anthropic key is set', 'The line no_key was shown'))
    }
    @{ Step = 62; Title = 'The distance between two places'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 63; Title = 'The nearest to a named place'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 64; Title = 'The last visit'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 65; Title = "A place's description"; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 66; Title = 'The nearest of a kind'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 67; Title = 'The nearest with several services'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 68; Title = 'What is on or around a body'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 69; Title = 'Where the player paid'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 70; Title = 'Where the player earned most'; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 71; Title = "Today's route"; Sequences = @(, @('The tool query was called', 'The exchange ended: answered in')) }
    @{ Step = 72; Title = 'A place to narrow by'; Sequences = @(
            @('The tool query was called', 'The exchange ended: answered in'),
            @('The tool query was called', 'The exchange ended: answered in'),
            @('The tool query was called', 'The exchange ended: answered in'))
    }
    @{ Step = 73; Title = 'A question cancelled'; Sequences = @(, @('The exchange in flight was ended, since the player moved on', 'The exchange ended: the player moved on', 'The line cancelled was shown')) }
    @{ Step = 74; Title = 'An answer cut short says nothing more'; Sequences = @(, @('The tool query was called', 'What was shown was stopped by a press, and dropped: Answer text', "An answer's text was dropped, since its exchange had ended", 'The line cancelled was shown')) }
    # Read only in the last run of the game the log counts, which Part 4 makes the one in another language.
    @{ Step = 79; Title = 'Zones in another language'; Last = 'Game\.log gave \d+ lines'; Sequences = @(, @('with ([2-9]|\d{2,}) zone crossings among the events')) }
)

# The first pattern of the sequence not found in order in $In, or $null when all are.
function Find-Missing([string[]] $Sequence, [string[]] $In) {
    $at = 0
    foreach ($pattern in $Sequence) {
        while ($at -lt $In.Count -and $In[$at] -notmatch $pattern) {
            $at++
        }

        if ($at -ge $In.Count) {
            return $pattern
        }

        $at++
    }

    return $null
}

$missed = 0
foreach ($check in $checks) {
    # A check with Last reads only the last line that matches it; every other, the whole log.
    $in = [string[]] $lines
    if ($check.ContainsKey('Last')) {
        $in = @($lines | Where-Object { $_ -match $check.Last } | Select-Object -Last 1)
    }

    $missing = @($check.Sequences | ForEach-Object { Find-Missing $_ $in } | Where-Object { $_ })
    $label = '{0,3}  {1}' -f $check.Step, $check.Title
    if ($missing.Count -gt 0) {
        $missed++
        Write-Host ('{0}: not evidenced, no line like "{1}"' -f $label, $missing[0]) -ForegroundColor Red
        continue
    }

    $detail = ''
    if ($check.ContainsKey('Median')) {
        $times = @($lines | ForEach-Object { if ($_ -match $recognised) { [int] $Matches[1] } } | Sort-Object)
        $detail = ', median {0} ms over {1}' -f $times[[int][Math]::Floor(($times.Count - 1) / 2)], $times.Count
    }

    Write-Host ('{0}: evidenced{1}' -f $label, $detail) -ForegroundColor Green
}

if ($missed -gt 0) {
    Write-Host ('check-acceptance: {0} of {1} checks not evidenced' -f $missed, $checks.Count) -ForegroundColor Red
    exit 1
}

Write-Host ('check-acceptance ok: {0} checks evidenced' -f $checks.Count) -ForegroundColor Green
exit 0
